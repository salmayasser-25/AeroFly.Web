using System.Security.Claims;
using AeroFly.Web.Application.Common;
using AeroFly.Web.Application.DTOs.Bookings;
using AeroFly.Web.Domain.Entities;
using AeroFly.Web.Domain.Enums;
using AeroFly.Web.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AeroFly.Web.Controllers.V1.Admin;

public sealed record UpdateBookingStatusRequest(BookingStatus NewStatus);

[ApiController]
[Route("api/v1/admin/bookings")]
[Authorize(Policy = "AgentOrAdmin")]
[Produces("application/json")]
public sealed class AdminBookingsController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IAuditService _audit;

    public AdminBookingsController(ApplicationDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<BookingSummaryDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAllBookings(
        [FromQuery] BookingStatus? status = null,
        [FromQuery] int? flightId = null,
        [FromQuery] string? pnr = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 20;
        if (pageSize > 100) pageSize = 100;

        var query = _db.Bookings
            .AsNoTracking()
            .Include(b => b.Flight).ThenInclude(f => f.DepartureAirport)
            .Include(b => b.Flight).ThenInclude(f => f.ArrivalAirport)
            .Include(b => b.Payment)
            .Include(b => b.Passengers)
            .AsQueryable();

        if (status.HasValue)
            query = query.Where(b => b.Status == status.Value);

        if (flightId.HasValue)
            query = query.Where(b => b.FlightId == flightId.Value);

        if (!string.IsNullOrWhiteSpace(pnr))
        {
            var normalizedPnr = pnr.Trim().ToUpperInvariant();
            if (normalizedPnr.StartsWith("AF", StringComparison.Ordinal) &&
                int.TryParse(normalizedPnr[2..], out var parsedId))
            {
                query = query.Where(b => b.BookingId == parsedId);
            }
            else if (int.TryParse(normalizedPnr, out var directId))
            {
                query = query.Where(b => b.BookingId == directId);
            }
            else
            {
                return Ok(new PagedResult<BookingSummaryDto>(Array.Empty<BookingSummaryDto>(), page, pageSize, 0));
            }
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(b => b.BookingDateUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(b => new BookingSummaryDto(
                b.BookingId,
                $"AF{b.BookingId:D6}",
                b.Flight.FlightNum,
                b.Flight.DepartureAirport.IataCode,
                b.Flight.ArrivalAirport.IataCode,
                b.Flight.DepartureTimeUtc,
                b.BookingDateUtc,
                b.Passengers.Count,
                b.TotalPrice,
                b.Currency,
                b.Status.ToString(),
                b.Payment != null ? b.Payment.PayStatus.ToString() : PaymentStatus.Pending.ToString()))
            .ToListAsync(ct);

        return Ok(new PagedResult<BookingSummaryDto>(items, page, pageSize, totalCount));
    }

    [HttpPost("{id:int}/status")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> UpdateStatus(
        int id,
        [FromBody] UpdateBookingStatusRequest request,
        CancellationToken ct)
    {
        if (id <= 0)
            throw new ValidationFailedException("Booking ID must be positive.");

        if (!Enum.IsDefined(request.NewStatus))
            throw new ValidationFailedException("Invalid booking status specified.");

        var booking = await _db.Bookings.FirstOrDefaultAsync(b => b.BookingId == id, ct)
            ?? throw new NotFoundException("Booking not found.");

        if (!Booking.IsValidTransition(booking.Status, request.NewStatus))
        {
            throw new ConflictException(
                $"Invalid booking status transition from '{booking.Status}' to '{request.NewStatus}'.");
        }

        var previous = booking.Status;
        booking.Status = request.NewStatus;

        if (request.NewStatus == BookingStatus.Confirmed && !booking.ConfirmedAtUtc.HasValue)
            booking.ConfirmedAtUtc = DateTime.UtcNow;

        if (request.NewStatus == BookingStatus.Cancelled && !booking.CancelledAtUtc.HasValue)
            booking.CancelledAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);

        var actorId = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var uid) ? uid : 0;
        await _audit.LogAsync(
            actorId, User.FindFirstValue(ClaimTypes.Email), "STAFF_BOOKING_STATUS_CHANGED",
            nameof(Booking), booking.BookingId.ToString(),
            new { from = previous.ToString(), to = request.NewStatus.ToString() },
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.FirstOrDefault(),
            ct);

        return Ok(new
        {
            bookingId = booking.BookingId,
            pnr = booking.PNR,
            previousStatus = previous.ToString(),
            status = booking.Status.ToString(),
            updatedAtUtc = DateTime.UtcNow
        });
    }
}
