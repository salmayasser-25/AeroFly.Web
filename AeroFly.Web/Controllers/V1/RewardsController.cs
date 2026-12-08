using System.Security.Claims;
using AeroFly.Web.Application.Common;
using AeroFly.Web.Application.DTOs.PaymentsAndPromos;
using AeroFly.Web.Domain.Entities;
using AeroFly.Web.Domain.Enums;
using AeroFly.Web.Infrastructure.Data;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AeroFly.Web.Controllers.V1;

[ApiController]
[Route("api/v1/rewards")]
[Authorize(Policy = "VerifiedUser")]
[Produces("application/json")]
public sealed class RewardsController : ControllerBase
{
    private const decimal PointsPerUsd = 100m;

    private readonly ApplicationDbContext _db;
    private readonly ICurrencyService _currencyService;
    private readonly IAuditService _audit;

    public RewardsController(
        ApplicationDbContext db,
        ICurrencyService currencyService,
        IAuditService audit)
    {
        _db = db;
        _currencyService = currencyService;
        _audit = audit;
    }

    [HttpGet]
    [ProducesResponseType(typeof(RewardAccountDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMyRewards(CancellationToken ct)
    {
        var userId = GetCurrentUserId();

        var account = await _db.RewardAccounts
            .AsNoTracking()
            .Include(r => r.Transactions)
            .FirstOrDefaultAsync(r => r.UserId == userId, ct);

        if (account == null)
        {
            return Ok(new RewardAccountDto(0, 0m, Array.Empty<PointsTransactionDto>()));
        }

        var equivalentUsd = decimal.Round(account.PointsBalance / PointsPerUsd, 2, MidpointRounding.AwayFromZero);

        var txDtos = account.Transactions
            .OrderByDescending(t => t.DateUtc)
            .Take(50)
            .Select(t => new PointsTransactionDto(
                t.TransId,
                t.Points,
                t.Type.ToString(),
                t.DateUtc,
                t.Description ?? string.Empty))
            .ToList();

        return Ok(new RewardAccountDto(account.PointsBalance, equivalentUsd, txDtos));
    }

    [HttpPost("redeem")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RedeemPointsOnBooking(
        [FromBody] RedeemPointsRequest request,
        [FromServices] IValidator<RedeemPointsRequest> validator,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var userId = GetCurrentUserId();
        var nowUtc = DateTime.UtcNow;

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var booking = await _db.Bookings
            .Include(b => b.Payment)
            .FirstOrDefaultAsync(b => b.BookingId == request.BookingId, ct)
            ?? throw new NotFoundException("Booking not found.");

        if (booking.UserId != userId)
            throw new ForbiddenException("You do not have permission to modify this booking.");

        if (booking.Status != BookingStatus.Pending)
            throw new ConflictException("Reward points can only be applied to Pending bookings.");

        if (booking.Payment?.PayStatus == PaymentStatus.Completed)
            throw new ConflictException("Booking has already been paid.");

        if (booking.Payment != null && !string.IsNullOrWhiteSpace(booking.Payment.StripePaymentIntentId))
            throw new ConflictException("Cannot redeem points after a payment intent has been initialized.");

        var reward = await _db.RewardAccounts
            .FirstOrDefaultAsync(r => r.UserId == userId, ct)
            ?? throw new NotFoundException("Reward account not found.");

        if (reward.PointsBalance < request.PointsToUse)
            throw new ValidationFailedException("Insufficient reward points balance.");

        var rate = booking.ExchangeRateSnapshot > 0 ? booking.ExchangeRateSnapshot : 1.0m;
        var currentPayableUsd = decimal.Round(booking.TotalPrice / rate, 2, MidpointRounding.AwayFromZero);
        var discountUsd = decimal.Round(request.PointsToUse / PointsPerUsd, 2, MidpointRounding.AwayFromZero);

        if (discountUsd > Math.Max(0m, currentPayableUsd - 1.00m))
            throw new ValidationFailedException("Points redemption exceeds maximum allowed discount ($1.00 USD minimum card charge required).");

        var (convertedDiscount, _) = await _currencyService.ConvertFromUsdAsync(discountUsd, booking.Currency, ct);

        reward.PointsBalance -= request.PointsToUse;
        booking.PointsUsed += request.PointsToUse;
        booking.PointsDiscountAmount += convertedDiscount;
        booking.TotalPrice = Math.Max(0m, booking.TotalPrice - convertedDiscount);
        booking.DiscountApplied = true;

        _db.PointsTransactions.Add(new PointsTransaction
        {
            AccountId = reward.AccountId,
            Points = -request.PointsToUse,
            Type = PointsTransactionType.Redeemed,
            DateUtc = nowUtc,
            BookingId = booking.BookingId,
            Description = $"Applied {request.PointsToUse} reward points to booking {booking.PNR}"
        });

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await _audit.LogAsync(
            userId, User.FindFirstValue(ClaimTypes.Email), "REWARD_POINTS_REDEEMED",
            nameof(Booking), booking.BookingId.ToString(),
            new { pointsUsed = request.PointsToUse, newTotal = booking.TotalPrice, currency = booking.Currency },
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.FirstOrDefault(),
            ct);

        return Ok(new
        {
            bookingId = booking.BookingId,
            pnr = booking.PNR,
            pointsUsedTotal = booking.PointsUsed,
            pointsDiscountAmount = booking.PointsDiscountAmount,
            updatedTotalPrice = booking.TotalPrice,
            currency = booking.Currency,
            remainingPointsBalance = reward.PointsBalance
        });
    }

    private int GetCurrentUserId()
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(claim, out var userId) || userId <= 0)
            throw new ForbiddenException("Invalid authenticated user context.");
        return userId;
    }

    private ActionResult ValidationProblem(FluentValidation.Results.ValidationResult validation)
    {
        foreach (var error in validation.Errors)
        {
            ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
        }

        return ValidationProblem(new ValidationProblemDetails(ModelState)
        {
            Status = StatusCodes.Status422UnprocessableEntity,
            Title = "One or more validation errors occurred."
        });
    }
}
