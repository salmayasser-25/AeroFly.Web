using System.Security.Claims;
using AeroFly.Web.Application.Common;
using AeroFly.Web.Application.DTOs.PaymentsAndPromos;
using AeroFly.Web.Domain.Enums;
using AeroFly.Web.Infrastructure.Data;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace AeroFly.Web.Controllers.V1;

[ApiController]
[Route("api/v1/payments")]
[Authorize(Policy = "VerifiedUser")]
[Produces("application/json")]
public sealed class PaymentsController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IStripePaymentService _stripePaymentService;

    public PaymentsController(
        ApplicationDbContext db,
        IStripePaymentService stripePaymentService)
    {
        _db = db;
        _stripePaymentService = stripePaymentService;
    }

    [HttpPost("intent")]
    [EnableRateLimiting("payment")]
    [ProducesResponseType(typeof(PaymentIntentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateIntent(
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        [FromBody] CreatePaymentIntentRequest request,
        [FromServices] IValidator<CreatePaymentIntentRequest> validator,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new ValidationFailedException("The 'Idempotency-Key' request header is required.");

        var currentUserId = GetCurrentUserId();

        var result = await _stripePaymentService.CreateOrGetPaymentIntentAsync(
            request.BookingId,
            currentUserId,
            idempotencyKey,
            ct);

        return Ok(result);
    }

    [HttpGet("booking/{bookingId:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByBookingId(int bookingId, CancellationToken ct)
    {
        if (bookingId <= 0)
            throw new ValidationFailedException("Booking ID must be a positive integer.");

        var booking = await _db.Bookings
            .AsNoTracking()
            .Include(b => b.Payment)
            .FirstOrDefaultAsync(b => b.BookingId == bookingId, ct)
            ?? throw new NotFoundException("Booking not found.");

        var currentUserId = GetCurrentUserId();
        var isStaff = User.IsInRole(nameof(UserRole.Admin)) ||
                      User.IsInRole(nameof(UserRole.SuperAdmin)) ||
                      User.IsInRole(nameof(UserRole.Agent));

        if (booking.UserId != currentUserId && !isStaff)
            throw new ForbiddenException("You do not have permission to view payment details for this booking.");

        if (booking.Payment == null)
            throw new NotFoundException("No payment record exists for this booking yet.");

        return Ok(new
        {
            paymentId = booking.Payment.PayId,
            bookingId = booking.BookingId,
            pnr = booking.PNR,
            amount = booking.Payment.Amount,
            currency = booking.Payment.Currency,
            status = booking.Payment.PayStatus.ToString(),
            method = booking.Payment.PayMethod.ToString(),
            transactionRef = booking.Payment.TransactionRef,
            paidAtUtc = booking.Payment.PayDateUtc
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
