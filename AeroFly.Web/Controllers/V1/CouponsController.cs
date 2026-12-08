using System.Security.Claims;
using AeroFly.Web.Application.Common;
using AeroFly.Web.Application.DTOs.PaymentsAndPromos;
using AeroFly.Web.Domain.Enums;
using AeroFly.Web.Infrastructure.Data;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AeroFly.Web.Controllers.V1;

[ApiController]
[Route("api/v1/coupons")]
[Authorize(Policy = "VerifiedUser")]
[Produces("application/json")]
public sealed class CouponsController : ControllerBase
{
    private readonly ApplicationDbContext _db;

    public CouponsController(ApplicationDbContext db)
    {
        _db = db;
    }

    [HttpGet("active")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetActiveCoupons(CancellationToken ct)
    {
        var nowUtc = DateTime.UtcNow;

        var coupons = await _db.Coupons
            .AsNoTracking()
            .Where(c => c.IsActive &&
                        c.ValidFromUtc <= nowUtc &&
                        c.ValidUntilUtc >= nowUtc &&
                        c.CurrentUses < c.MaxUses)
            .OrderBy(c => c.ValidUntilUtc)
            .Select(c => new
            {
                code = c.Code,
                discountType = c.DiscountType.ToString(),
                discountValue = c.DiscountValue,
                minSpendUsd = c.MinSpend,
                maxDiscountUsd = c.MaxDiscountAmount,
                validUntilUtc = c.ValidUntilUtc
            })
            .ToListAsync(ct);

        return Ok(coupons);
    }

    [HttpPost("validate")]
    [ProducesResponseType(typeof(CouponValidationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ValidateCoupon(
        [FromBody] ValidateCouponRequest request,
        [FromServices] IValidator<ValidateCouponRequest> validator,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var userId = GetCurrentUserId();
        var nowUtc = DateTime.UtcNow;
        var normalizedCode = request.Code.Trim().ToUpperInvariant();

        var coupon = await _db.Coupons
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Code == normalizedCode, ct)
            ?? throw new NotFoundException($"Coupon '{normalizedCode}' does not exist.");

        if (!coupon.IsActive || nowUtc < coupon.ValidFromUtc || nowUtc > coupon.ValidUntilUtc)
            throw new ValidationFailedException("Coupon is inactive or expired.");

        if (coupon.CurrentUses >= coupon.MaxUses)
            throw new ConflictException("Coupon redemption limit has been reached.");

        if (request.OrderSubtotalUsd < coupon.MinSpend)
            throw new ValidationFailedException($"Minimum spend of {coupon.MinSpend:F2} USD is required for this coupon.");

        var userUses = await _db.CouponUsages
            .AsNoTracking()
            .CountAsync(cu => cu.CouponId == coupon.CouponId && cu.UserId == userId, ct);

        if (userUses >= coupon.MaxUsesPerUser)
            throw new ConflictException("You have already reached the usage limit for this coupon.");

        var discountUsd = coupon.DiscountType == CouponDiscountType.Percentage
            ? decimal.Round(request.OrderSubtotalUsd * (coupon.DiscountValue / 100m), 2, MidpointRounding.AwayFromZero)
            : decimal.Round(coupon.DiscountValue, 2, MidpointRounding.AwayFromZero);

        if (coupon.MaxDiscountAmount.HasValue)
            discountUsd = Math.Min(discountUsd, coupon.MaxDiscountAmount.Value);

        discountUsd = Math.Min(discountUsd, request.OrderSubtotalUsd);

        return Ok(new CouponValidationResponse(
            coupon.Code,
            coupon.DiscountType.ToString(),
            coupon.DiscountValue,
            discountUsd,
            coupon.ValidUntilUtc));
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
