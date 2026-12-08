using AeroFly.Web.Application.Common;
using AeroFly.Web.Application.DTOs.Admin;
using AeroFly.Web.Domain.Enums;
using AeroFly.Web.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AeroFly.Web.Controllers.V1.Admin;

[ApiController]
[Route("api/v1/admin/dashboard")]
[Authorize(Policy = "AdminOnly")]
[Produces("application/json")]
public sealed class AdminDashboardController : ControllerBase
{
    private readonly ApplicationDbContext _db;

    public AdminDashboardController(ApplicationDbContext db)
    {
        _db = db;
    }

    [HttpGet("stats")]
    [ProducesResponseType(typeof(AdminDashboardStatsDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStats(CancellationToken ct)
    {
        var nowUtc = DateTime.UtcNow;

        var totalFlights = await _db.Flights.CountAsync(ct);
        var totalBookings = await _db.Bookings.CountAsync(ct);
        var activeUsers = await _db.Users.CountAsync(u =>
            u.EmailConfirmed &&
            (!u.LockoutEndUtc.HasValue || u.LockoutEndUtc.Value <= nowUtc), ct);

        var confirmedBookings = await _db.Bookings
            .AsNoTracking()
            .Where(b => b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.Completed)
            .Select(b => new { b.TotalPrice, b.ExchangeRateSnapshot })
            .ToListAsync(ct);

        var totalRevenueUsd = confirmedBookings.Sum(b =>
        {
            var rate = b.ExchangeRateSnapshot > 0m ? b.ExchangeRateSnapshot : 1.0m;
            return decimal.Round(b.TotalPrice / rate, 2, MidpointRounding.AwayFromZero);
        });

        var pendingRefunds = await _db.Refunds.CountAsync(r =>
            r.Status == RefundStatus.Requested || r.Status == RefundStatus.Processing, ct);

        return Ok(new AdminDashboardStatsDto(
            totalFlights,
            totalBookings,
            activeUsers,
            totalRevenueUsd,
            pendingRefunds,
            nowUtc));
    }

    [HttpGet("audit-logs")]
    [ProducesResponseType(typeof(PagedResult<AuditLogDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAuditLogs(
        [FromQuery] string? actionFilter = null,
        [FromQuery] string? entityName = null,
        [FromQuery] int? actorUserId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken ct = default)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 25;
        if (pageSize > 100) pageSize = 100;

        var query = _db.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(actionFilter))
        {
            var act = actionFilter.Trim().ToUpperInvariant();
            query = query.Where(a => a.Action == act);
        }

        if (!string.IsNullOrWhiteSpace(entityName))
        {
            var ent = entityName.Trim();
            query = query.Where(a => a.EntityName == ent);
        }

        if (actorUserId.HasValue)
        {
            query = query.Where(a => a.ActorUserId == actorUserId.Value);
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(a => a.TimestampUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AuditLogDto(
                a.AuditLogId,
                a.ActorUserId,
                a.MaskedActorEmail,
                a.Action,
                a.EntityName,
                a.EntityId,
                a.DetailsJson,
                a.IpAddress,
                a.TimestampUtc))
            .ToListAsync(ct);

        return Ok(new PagedResult<AuditLogDto>(items, page, pageSize, totalCount));
    }
}
