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
[Route("api/v1/refunds")]
[Authorize(Policy = "VerifiedUser")]
[Produces("application/json")]
public sealed class RefundsController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IStripePaymentService _stripePaymentService;

    public RefundsController(
        ApplicationDbContext db,
        IStripePaymentService stripePaymentService)
    {
        _db = db;
        _stripePaymentService = stripePaymentService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<RefundDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMyRefunds(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 10;
        if (pageSize > 50) pageSize = 50;

        var userId = GetCurrentUserId();

        var query = _db.Refunds
            .AsNoTracking()
            .Include(r => r.Booking)
            .Where(r => r.Booking.UserId == userId);

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(r => r.RequestedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new RefundDto(
                r.RefundId,
                r.BookingId,
                $"AF{r.BookingId:D6}",
                r.Amount,
                r.Currency,
                r.Reason,
                r.Status.ToString(),
                r.StripeRefundId,
                r.RequestedAtUtc,
                r.ProcessedAtUtc))
            .ToListAsync(ct);

        return Ok(new PagedResult<RefundDto>(items, page, pageSize, totalCount));
    }

    [HttpGet("{refundId:int}")]
    [ProducesResponseType(typeof(RefundDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int refundId, CancellationToken ct)
    {
        if (refundId <= 0)
            throw new ValidationFailedException("Refund ID must be positive.");

        var refund = await _db.Refunds
            .AsNoTracking()
            .Include(r => r.Booking)
            .FirstOrDefaultAsync(r => r.RefundId == refundId, ct)
            ?? throw new NotFoundException("Refund record not found.");

        if (refund.Booking.UserId != GetCurrentUserId() && !IsAdminOrAgent())
            throw new ForbiddenException("You do not have permission to view this refund.");

        return Ok(new RefundDto(
            refund.RefundId,
            refund.BookingId,
            refund.Booking.PNR,
            refund.Amount,
            refund.Currency,
            refund.Reason,
            refund.Status.ToString(),
            refund.StripeRefundId,
            refund.RequestedAtUtc,
            refund.ProcessedAtUtc));
    }

    [HttpPost("booking/{bookingId:int}")]
    [EnableRateLimiting("payment")]
    [ProducesResponseType(typeof(RefundDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RequestRefund(
        int bookingId,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        [FromBody] RefundRequest request,
        [FromServices] IValidator<RefundRequest> validator,
        CancellationToken ct)
    {
        if (bookingId <= 0)
            throw new ValidationFailedException("Booking ID must be positive.");

        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new ValidationFailedException("The 'Idempotency-Key' request header is required.");

        var userId = GetCurrentUserId();
        var isStaff = IsAdminOrAgent();

        var result = await _stripePaymentService.ProcessRefundAsync(
            bookingId,
            userId,
            isStaff,
            request.Reason,
            idempotencyKey,
            ct);

        var persisted = await _db.Refunds
            .AsNoTracking()
            .Include(r => r.Booking)
            .OrderByDescending(r => r.RefundId)
            .FirstAsync(r => r.BookingId == bookingId && r.StripeRefundId == result.StripeRefundId, ct);

        return Ok(new RefundDto(
            persisted.RefundId,
            persisted.BookingId,
            persisted.Booking.PNR,
            persisted.Amount,
            persisted.Currency,
            persisted.Reason,
            persisted.Status.ToString(),
            persisted.StripeRefundId,
            persisted.RequestedAtUtc,
            persisted.ProcessedAtUtc));
    }

    private int GetCurrentUserId()
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(claim, out var userId) || userId <= 0)
            throw new ForbiddenException("Invalid authenticated user context.");
        return userId;
    }

    private bool IsAdminOrAgent()
    {
        return User.IsInRole(nameof(UserRole.Admin)) ||
               User.IsInRole(nameof(UserRole.SuperAdmin)) ||
               User.IsInRole(nameof(UserRole.Agent));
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
