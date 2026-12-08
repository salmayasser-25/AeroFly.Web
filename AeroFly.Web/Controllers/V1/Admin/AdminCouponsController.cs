using System.Security.Claims;
using AeroFly.Web.Application.Common;
using AeroFly.Web.Application.DTOs.Admin;
using AeroFly.Web.Domain.Entities;
using AeroFly.Web.Infrastructure.Data;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AeroFly.Web.Controllers.V1.Admin;

[ApiController]
[Route("api/v1/admin/coupons")]
[Authorize(Policy = "AdminOnly")]
[Produces("application/json")]
public sealed class AdminCouponsController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IAuditService _audit;

    public AdminCouponsController(ApplicationDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(CancellationToken ct)
    {
        var list = await _db.Coupons
            .AsNoTracking()
            .OrderByDescending(c => c.CreatedAtUtc)
            .Select(c => new
            {
                c.CouponId,
                c.Code,
                discountType = c.DiscountType.ToString(),
                c.DiscountValue,
                c.MinSpend,
                c.MaxDiscountAmount,
                c.MaxUses,
                c.CurrentUses,
                c.MaxUsesPerUser,
                c.ValidFromUtc,
                c.ValidUntilUtc,
                c.IsActive
            })
            .ToListAsync(ct);

        return Ok(list);
    }

    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(
        [FromBody] CreateCouponRequest request,
        [FromServices] IValidator<CreateCouponRequest> validator,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var code = request.Code.Trim().ToUpperInvariant();
        if (await _db.Coupons.AnyAsync(c => c.Code == code, ct))
            throw new ConflictException($"Coupon '{code}' already exists.");

        var coupon = new Coupon
        {
            Code = code,
            DiscountType = request.DiscountType,
            DiscountValue = decimal.Round(request.DiscountValue, 2, MidpointRounding.AwayFromZero),
            MinSpend = decimal.Round(request.MinSpend, 2, MidpointRounding.AwayFromZero),
            MaxDiscountAmount = request.MaxDiscountAmount.HasValue
                ? decimal.Round(request.MaxDiscountAmount.Value, 2, MidpointRounding.AwayFromZero)
                : null,
            MaxUses = request.MaxUses,
            MaxUsesPerUser = request.MaxUsesPerUser,
            ValidFromUtc = DateTime.SpecifyKind(request.ValidFromUtc, DateTimeKind.Utc),
            ValidUntilUtc = DateTime.SpecifyKind(request.ValidUntilUtc, DateTimeKind.Utc),
            IsActive = true
        };

        _db.Coupons.Add(coupon);
        await _db.SaveChangesAsync(ct);

        var actorId = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var uid) ? uid : 0;
        await _audit.LogAsync(
            actorId, User.FindFirstValue(ClaimTypes.Email), "ADMIN_COUPON_CREATED",
            nameof(Coupon), coupon.CouponId.ToString(),
            new { code = coupon.Code, discountType = coupon.DiscountType.ToString(), coupon.DiscountValue },
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.FirstOrDefault(),
            ct);

        return Created($"/api/v1/admin/coupons/{coupon.CouponId}", new
        {
            coupon.CouponId,
            coupon.Code,
            discountType = coupon.DiscountType.ToString(),
            coupon.DiscountValue,
            coupon.MinSpend,
            coupon.MaxDiscountAmount,
            coupon.MaxUses,
            coupon.MaxUsesPerUser,
            coupon.ValidFromUtc,
            coupon.ValidUntilUtc,
            coupon.IsActive
        });
    }

    [HttpPatch("{id:int}/deactivate")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Deactivate(int id, CancellationToken ct)
    {
        if (id <= 0)
            throw new ValidationFailedException("Coupon ID must be positive.");

        var coupon = await _db.Coupons.FirstOrDefaultAsync(c => c.CouponId == id, ct)
            ?? throw new NotFoundException("Coupon not found.");

        coupon.IsActive = false;
        await _db.SaveChangesAsync(ct);

        var actorId = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var uid) ? uid : 0;
        await _audit.LogAsync(
            actorId, User.FindFirstValue(ClaimTypes.Email), "ADMIN_COUPON_DEACTIVATED",
            nameof(Coupon), coupon.CouponId.ToString(),
            new { code = coupon.Code },
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.FirstOrDefault(),
            ct);

        return Ok(new { coupon.CouponId, coupon.Code, coupon.IsActive });
    }

    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        if (id <= 0)
            throw new ValidationFailedException("Coupon ID must be positive.");

        var coupon = await _db.Coupons.FirstOrDefaultAsync(c => c.CouponId == id, ct)
            ?? throw new NotFoundException("Coupon not found.");

        _db.Coupons.Remove(coupon);
        await _db.SaveChangesAsync(ct);

        return NoContent();
    }

    private ActionResult ValidationProblem(FluentValidation.Results.ValidationResult validation)
    {
        foreach (var error in validation.Errors)
            ModelState.AddModelError(error.PropertyName, error.ErrorMessage);

        return ValidationProblem(new ValidationProblemDetails(ModelState)
        {
            Status = StatusCodes.Status422UnprocessableEntity,
            Title = "One or more validation errors occurred."
        });
    }
}
