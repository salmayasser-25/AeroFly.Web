using System.Security.Claims;
using AeroFly.Web.Application.Common;
using AeroFly.Web.Application.DTOs.Admin;
using AeroFly.Web.Domain.Entities;
using AeroFly.Web.Domain.Enums;
using AeroFly.Web.Infrastructure.Data;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AeroFly.Web.Controllers.V1.Admin;

[ApiController]
[Route("api/v1/admin/users")]
[Authorize(Policy = "AdminOnly")]
[Produces("application/json")]
public sealed class AdminUsersController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IAuditService _audit;

    public AdminUsersController(ApplicationDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<AdminUserDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUsers(
        [FromQuery] UserRole? role = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 20;
        if (pageSize > 100) pageSize = 100;

        var nowUtc = DateTime.UtcNow;

        var query = _db.Users
            .AsNoTracking()
            .Include(u => u.RewardAccount)
            .Include(u => u.Bookings)
            .AsQueryable();

        if (role.HasValue)
            query = query.Where(u => u.Role == role.Value);

        var totalCount = await query.CountAsync(ct);

        var users = await query
            .OrderByDescending(u => u.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var dtos = users.Select(u =>
        {
            var paidTotalUsd = u.Bookings
                .Where(b => b.Status is BookingStatus.Confirmed or BookingStatus.Completed)
                .Sum(b =>
                {
                    var rate = b.ExchangeRateSnapshot > 0m ? b.ExchangeRateSnapshot : 1.0m;
                    return decimal.Round(b.TotalPrice / rate, 2, MidpointRounding.AwayFromZero);
                });

            return new AdminUserDto(
                u.UserId,
                u.FullName,
                u.Email,
                u.Role.ToString(),
                u.EmailConfirmed,
                u.LockoutEndUtc.HasValue && u.LockoutEndUtc.Value > nowUtc,
                u.LockoutEndUtc,
                u.RewardAccount?.PointsBalance ?? 0,
                u.Bookings.Count,
                paidTotalUsd,
                u.CreatedAtUtc);
        }).ToList();

        return Ok(new PagedResult<AdminUserDto>(dtos, page, pageSize, totalCount));
    }

    [HttpPost("{id:int}/block")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> BlockUser(
        int id,
        [FromBody] BlockUserRequest request,
        [FromServices] IValidator<BlockUserRequest> validator,
        CancellationToken ct)
    {
        if (id <= 0)
            throw new ValidationFailedException("User ID must be positive.");

        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var actorId = GetCurrentUserId();
        if (id == actorId)
            throw new ForbiddenException("You cannot block your own account.");

        var target = await _db.Users.FirstOrDefaultAsync(u => u.UserId == id, ct)
            ?? throw new NotFoundException("User not found.");

        if (target.Role == UserRole.SuperAdmin && !User.IsInRole(nameof(UserRole.SuperAdmin)))
            throw new ForbiddenException("Only a SuperAdmin can restrict another SuperAdmin account.");

        var nowUtc = DateTime.UtcNow;
        target.LockoutEndUtc = nowUtc.AddMinutes(request.Minutes);

        // Revoke all active refresh tokens immediately
        var activeTokens = await _db.RefreshTokens
            .Where(rt => rt.UserId == id && rt.RevokedAtUtc == null)
            .ToListAsync(ct);

        foreach (var rt in activeTokens)
        {
            rt.RevokedAtUtc = nowUtc;
            rt.RevokeReason = "Account blocked by administrator";
        }

        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(
            actorId, User.FindFirstValue(ClaimTypes.Email), "ADMIN_USER_BLOCKED",
            nameof(User), target.UserId.ToString(),
            new { minutes = request.Minutes, reason = request.Reason },
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.FirstOrDefault(),
            ct);

        return Ok(new
        {
            userId = target.UserId,
            isLockedOut = true,
            lockoutEndUtc = target.LockoutEndUtc
        });
    }

    [HttpPost("{id:int}/unblock")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UnblockUser(int id, CancellationToken ct)
    {
        if (id <= 0)
            throw new ValidationFailedException("User ID must be positive.");

        var target = await _db.Users.FirstOrDefaultAsync(u => u.UserId == id, ct)
            ?? throw new NotFoundException("User not found.");

        target.ResetLockout();
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(
            GetCurrentUserId(), User.FindFirstValue(ClaimTypes.Email), "ADMIN_USER_UNBLOCKED",
            nameof(User), target.UserId.ToString(), null,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.FirstOrDefault(),
            ct);

        return Ok(new { userId = target.UserId, isLockedOut = false });
    }

    [HttpPut("{id:int}/role")]
    [Authorize(Policy = "SuperAdminOnly")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateRole(
        int id,
        [FromBody] UpdateUserRoleRequest request,
        [FromServices] IValidator<UpdateUserRoleRequest> validator,
        CancellationToken ct)
    {
        if (id <= 0)
            throw new ValidationFailedException("User ID must be positive.");

        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var actorId = GetCurrentUserId();
        if (id == actorId)
            throw new ForbiddenException("You cannot alter your own role.");

        var target = await _db.Users.FirstOrDefaultAsync(u => u.UserId == id, ct)
            ?? throw new NotFoundException("User not found.");

        var previousRole = target.Role;
        target.Role = request.Role;

        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(
            actorId, User.FindFirstValue(ClaimTypes.Email), "SUPERADMIN_USER_ROLE_CHANGED",
            nameof(User), target.UserId.ToString(),
            new { from = previousRole.ToString(), to = request.Role.ToString() },
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.FirstOrDefault(),
            ct);

        return Ok(new
        {
            userId = target.UserId,
            previousRole = previousRole.ToString(),
            role = target.Role.ToString()
        });
    }

    private int GetCurrentUserId()
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(claim, out var uid) ? uid : 0;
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
