using System.Data;
using System.Security.Claims;
using AeroFly.Web.Application.Common;
using AeroFly.Web.Application.DTOs.Bookings;
using AeroFly.Web.Domain.Entities;
using AeroFly.Web.Domain.Enums;
using AeroFly.Web.Infrastructure.Data;
using AeroFly.Web.Infrastructure.Security;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AeroFly.Web.Controllers.V1;

[ApiController]
[Route("api/v1/bookings")]
[Authorize(Policy = "VerifiedUser")]
[Produces("application/json")]
public sealed class BookingsController : ControllerBase
{
    private const decimal PointsPerUsd = 100m; // 100 reward points = $1.00 USD

    private readonly ApplicationDbContext _db;
    private readonly ICurrencyService _currencyService;
    private readonly IRedisCacheService _cache;
    private readonly IPdfTicketService _pdfTicketService;
    private readonly IAuditService _audit;
    private readonly ILogger<BookingsController> _logger;

    public BookingsController(
        ApplicationDbContext db,
        ICurrencyService currencyService,
        IRedisCacheService cache,
        IPdfTicketService pdfTicketService,
        IAuditService audit,
        ILogger<BookingsController> logger)
    {
        _db = db;
        _currencyService = currencyService;
        _cache = cache;
        _pdfTicketService = pdfTicketService;
        _audit = audit;
        _logger = logger;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<BookingSummaryDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMyBookings(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] BookingStatus? status = null,
        CancellationToken ct = default)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 10;
        if (pageSize > 50) pageSize = 50;

        var userId = GetCurrentUserId();

        var query = _db.Bookings
            .AsNoTracking()
            .Include(b => b.Flight).ThenInclude(f => f.DepartureAirport)
            .Include(b => b.Flight).ThenInclude(f => f.ArrivalAirport)
            .Include(b => b.Payment)
            .Include(b => b.Passengers)
            .Where(b => b.UserId == userId);

        if (status.HasValue)
        {
            query = query.Where(b => b.Status == status.Value);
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

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(BookingDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        if (id <= 0)
            throw new ValidationFailedException("Booking ID must be a positive integer.");

        var booking = await LoadBookingDetailsEntityAsync(id, ct)
            ?? throw new NotFoundException("Booking not found.");

        EnsureOwnershipOrStaff(booking.UserId);

        return Ok(MapToDetailsDto(booking));
    }

    [HttpPost]
    [ProducesResponseType(typeof(BookingDetailsDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(
        [FromBody] CreateBookingRequest request,
        [FromServices] IValidator<CreateBookingRequest> validator,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var userId = GetCurrentUserId();
        var nowUtc = DateTime.UtcNow;
        var targetCurrency = request.Currency.Trim().ToUpperInvariant();

        var user = await _db.Users.FirstOrDefaultAsync(u => u.UserId == userId, ct)
            ?? throw new NotFoundException("User account not found.");

        if (!user.EmailConfirmed)
            throw new ForbiddenException("Email verification is required before booking.");

        if (user.IsLockedOut)
            throw new ForbiddenException("Account is currently restricted from making bookings.");

        // Validate saved traveler IDOR ownership before locking flight seats
        var requestedSavedIds = request.Passengers
            .Where(p => p.SavedTravelerId.HasValue)
            .Select(p => p.SavedTravelerId!.Value)
            .Distinct()
            .ToList();

        if (requestedSavedIds.Count > 0)
        {
            var ownedTravelerCount = await _db.SavedTravelers
                .AsNoTracking()
                .CountAsync(t => requestedSavedIds.Contains(t.SavedTravelerId) && t.UserId == userId, ct);

            if (ownedTravelerCount != requestedSavedIds.Count)
                throw new ForbiddenException("One or more referenced saved traveler profiles do not belong to your account.");
        }

        await using var distLock = await _cache.TryAcquireDistributedLockAsync(
            $"booking:flight:{request.FlightId}", TimeSpan.FromSeconds(20), ct);

        if (distLock == null)
            throw new ConflictException("Seat inventory for this flight is currently busy. Please retry shortly.");

        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        // Lock Flight row (prevents concurrent capacity oversell)
        var flight = await _db.Flights
            .FromSqlRaw(
                "SELECT * FROM Flights WITH (UPDLOCK, ROWLOCK) WHERE FlightId = @flightId AND IsDeleted = 0",
                new SqlParameter("@flightId", request.FlightId))
            .Include(f => f.DepartureAirport)
            .Include(f => f.ArrivalAirport)
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Flight not found.");

        if (flight.Status != FlightStatus.Scheduled)
            throw new ConflictException($"Flight is not available for booking (status: {flight.Status}).");

        if (flight.DepartureTimeUtc <= nowUtc.AddHours(1))
            throw new ConflictException("Booking window has closed for this departure.");

        var seatClass = await _db.FlightSeatClasses
            .FromSqlRaw(
                "SELECT * FROM FlightSeatClasses WITH (UPDLOCK, ROWLOCK) WHERE FlightId = @flightId AND ClassId = @classId AND IsDeleted = 0",
                new SqlParameter("@flightId", request.FlightId),
                new SqlParameter("@classId", request.ClassId))
            .Include(fsc => fsc.SeatClass)
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Selected seat class is not available on this flight.");

        var passengerCount = request.Passengers.Count;
        if (seatClass.AvailableSeats < passengerCount || flight.AvailableSeats < passengerCount)
            throw new ConflictException("Insufficient available seats in the selected cabin class.");

        // Duplicate booking prevention for same passenger passports on active bookings of same flight
        var normalizedPassports = request.Passengers
            .Select(p => p.PassportNumber.Trim().ToUpperInvariant())
            .ToList();

        var hasDuplicateBooking = await _db.Passengers
            .AsNoTracking()
            .AnyAsync(p =>
                p.FlightId == request.FlightId &&
                normalizedPassports.Contains(p.PassportNumber) &&
                (p.Booking.Status == BookingStatus.Pending || p.Booking.Status == BookingStatus.Confirmed),
                ct);

        if (hasDuplicateBooking)
            throw new ConflictException("One or more passengers already have an active booking on this flight.");

        // Lock requested physical FlightSeats with SQL Server row locks (seat double-booking prevention)
        var requestedSeats = request.Passengers
            .Select(p => p.SeatNumber.Trim().ToUpperInvariant())
            .ToList();

        var seatSqlParams = new List<SqlParameter> { new("@flightId", request.FlightId) };
        var inPlaceholders = new List<string>(requestedSeats.Count);
        for (int i = 0; i < requestedSeats.Count; i++)
        {
            var paramName = $"@seat{i}";
            seatSqlParams.Add(new SqlParameter(paramName, requestedSeats[i]));
            inPlaceholders.Add(paramName);
        }

        var lockedSeats = await _db.FlightSeats
            .FromSqlRaw(
                $"SELECT * FROM FlightSeats WITH (UPDLOCK, ROWLOCK) WHERE FlightId = @flightId AND IsDeleted = 0 AND SeatNumber IN ({string.Join(", ", inPlaceholders)})",
                seatSqlParams.ToArray())
            .ToListAsync(ct);

        if (lockedSeats.Count != requestedSeats.Count)
            throw new NotFoundException("One or more selected seats do not exist on this flight.");

        var seatMap = lockedSeats.ToDictionary(s => s.SeatNumber, StringComparer.OrdinalIgnoreCase);

        foreach (var seatNum in requestedSeats)
        {
            var seat = seatMap[seatNum];
            if (seat.ClassId != request.ClassId)
                throw new ValidationFailedException($"Seat '{seat.SeatNumber}' does not belong to the selected cabin class.");

            if (seat.Status != SeatStatus.Available)
                throw new ConflictException($"Seat '{seat.SeatNumber}' is no longer available.");
        }

        // Server-derived pricing (never trust client-supplied prices)
        var subtotalUsd = decimal.Round(seatClass.FinalPrice * passengerCount, 2, MidpointRounding.AwayFromZero);

        // Coupon validation & discount
        Coupon? appliedCoupon = null;
        var couponDiscountUsd = 0m;

        if (!string.IsNullOrWhiteSpace(request.CouponCode))
        {
            var normalizedCode = request.CouponCode.Trim().ToUpperInvariant();
            appliedCoupon = await _db.Coupons
                .FirstOrDefaultAsync(c => c.Code == normalizedCode, ct)
                ?? throw new NotFoundException($"Coupon '{normalizedCode}' does not exist.");

            if (!appliedCoupon.IsActive || nowUtc < appliedCoupon.ValidFromUtc || nowUtc > appliedCoupon.ValidUntilUtc)
                throw new ValidationFailedException("Coupon is inactive or expired.");

            if (appliedCoupon.CurrentUses >= appliedCoupon.MaxUses)
                throw new ConflictException("Coupon redemption limit has been reached.");

            if (subtotalUsd < appliedCoupon.MinSpend)
                throw new ValidationFailedException($"Minimum spend of {appliedCoupon.MinSpend:F2} USD is required for this coupon.");

            var userCouponUses = await _db.CouponUsages
                .CountAsync(cu => cu.CouponId == appliedCoupon.CouponId && cu.UserId == userId, ct);

            if (userCouponUses >= appliedCoupon.MaxUsesPerUser)
                throw new ConflictException("You have already reached the usage limit for this coupon.");

            couponDiscountUsd = appliedCoupon.DiscountType == CouponDiscountType.Percentage
                ? decimal.Round(subtotalUsd * (appliedCoupon.DiscountValue / 100m), 2, MidpointRounding.AwayFromZero)
                : decimal.Round(appliedCoupon.DiscountValue, 2, MidpointRounding.AwayFromZero);

            if (appliedCoupon.MaxDiscountAmount.HasValue)
            {
                couponDiscountUsd = Math.Min(couponDiscountUsd, appliedCoupon.MaxDiscountAmount.Value);
            }

            couponDiscountUsd = Math.Min(couponDiscountUsd, subtotalUsd);
            appliedCoupon.CurrentUses += 1;
        }

        // Reward points redemption validation
        var pointsUsed = 0;
        var pointsDiscountUsd = 0m;
        RewardAccount? rewardAccount = null;

        if (request.PointsToRedeem > 0)
        {
            rewardAccount = await _db.RewardAccounts
                .FirstOrDefaultAsync(r => r.UserId == userId, ct)
                ?? throw new ValidationFailedException("Reward account not found.");

            if (rewardAccount.PointsBalance < request.PointsToRedeem)
                throw new ValidationFailedException("Insufficient reward points balance.");

            var remainingAfterCouponUsd = Math.Max(0m, subtotalUsd - couponDiscountUsd);
            var requestedDiscountUsd = decimal.Round(request.PointsToRedeem / PointsPerUsd, 2, MidpointRounding.AwayFromZero);

            // Leave at least $1.00 USD payable for card verification/Stripe PaymentIntent
            var maxAllowedPointsDiscountUsd = Math.Max(0m, remainingAfterCouponUsd - 1.00m);
            if (requestedDiscountUsd > maxAllowedPointsDiscountUsd)
                throw new ValidationFailedException("Reward points discount exceeds allowable payable minimum ($1.00 USD minimum charge required).");

            pointsUsed = request.PointsToRedeem;
            pointsDiscountUsd = requestedDiscountUsd;
            rewardAccount.PointsBalance -= pointsUsed;
        }

        // Multi-currency conversion with consistent MidpointRounding.AwayFromZero
        var (convertedSubtotal, exchangeRate) = await _currencyService.ConvertFromUsdAsync(subtotalUsd, targetCurrency, ct);
        var (convertedCouponDiscount, _) = await _currencyService.ConvertFromUsdAsync(couponDiscountUsd, targetCurrency, ct);
        var (convertedPointsDiscount, _) = await _currencyService.ConvertFromUsdAsync(pointsDiscountUsd, targetCurrency, ct);
        var totalConverted = Math.Max(0m, convertedSubtotal - convertedCouponDiscount - convertedPointsDiscount);

        if (totalConverted <= 0m)
            throw new ValidationFailedException("Payable booking total must be greater than zero.");

        var booking = new Booking
        {
            UserId = userId,
            FlightId = flight.FlightId,
            BookingDateUtc = nowUtc,
            Status = BookingStatus.Pending,
            SubtotalPrice = convertedSubtotal,
            CouponDiscountAmount = convertedCouponDiscount,
            PointsDiscountAmount = convertedPointsDiscount,
            TotalPrice = totalConverted,
            Currency = targetCurrency,
            ExchangeRateSnapshot = exchangeRate,
            DiscountApplied = appliedCoupon != null || pointsUsed > 0,
            PointsUsed = pointsUsed,
            CouponId = appliedCoupon?.CouponId
        };

        _db.Bookings.Add(booking);
        await _db.SaveChangesAsync(ct);

        var createdPassengers = new List<Passenger>(passengerCount);
        foreach (var pInput in request.Passengers)
        {
            var seat = seatMap[pInput.SeatNumber.Trim().ToUpperInvariant()];
            var passenger = new Passenger
            {
                FullName = pInput.FullName.Trim(),
                PassportNumber = pInput.PassportNumber.Trim().ToUpperInvariant(),
                DateOfBirth = pInput.DateOfBirth,
                PhoneNumber = string.IsNullOrWhiteSpace(pInput.PhoneNumber) ? null : pInput.PhoneNumber.Trim(),
                BookingId = booking.BookingId,
                FlightId = flight.FlightId,
                ClassId = request.ClassId,
                FlightSeatId = seat.FlightSeatId
            };
            createdPassengers.Add(passenger);
        }

        _db.Passengers.AddRange(createdPassengers);
        await _db.SaveChangesAsync(ct);

        foreach (var passenger in createdPassengers)
        {
            var seat = lockedSeats.First(s => s.FlightSeatId == passenger.FlightSeatId);
            seat.Status = SeatStatus.Reserved;
            seat.BookingId = booking.BookingId;
            seat.PassengerId = passenger.PassengerId;
            seat.ReservedUntilUtc = nowUtc.AddMinutes(30);
        }

        seatClass.AvailableSeats -= passengerCount;
        flight.AvailableSeats -= passengerCount;

        if (appliedCoupon != null)
        {
            _db.CouponUsages.Add(new CouponUsage
            {
                CouponId = appliedCoupon.CouponId,
                UserId = userId,
                BookingId = booking.BookingId,
                UsedAtUtc = nowUtc
            });
        }

        if (pointsUsed > 0 && rewardAccount != null)
        {
            _db.PointsTransactions.Add(new PointsTransaction
            {
                AccountId = rewardAccount.AccountId,
                Points = -pointsUsed,
                Type = PointsTransactionType.Redeemed,
                DateUtc = nowUtc,
                BookingId = booking.BookingId,
                Description = $"Redeemed {pointsUsed} points on booking {booking.PNR}"
            });
        }

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await InvalidateFlightCachesAsync(flight.FlightId, ct);

        await _audit.LogAsync(
            userId,
            user.Email,
            "BOOKING_CREATED",
            nameof(Booking),
            booking.BookingId.ToString(),
            new
            {
                pnr = booking.PNR,
                flightId = flight.FlightId,
                passengers = passengerCount,
                total = booking.TotalPrice,
                currency = booking.Currency
            },
            GetClientIp(),
            GetUserAgent(),
            ct);

        _logger.LogInformation("Booking {PNR} created for user {UserId} on flight {FlightId}.",
            booking.PNR, userId, flight.FlightId);

        var loaded = await LoadBookingDetailsEntityAsync(booking.BookingId, ct);
        return CreatedAtAction(nameof(GetById), new { id = booking.BookingId }, MapToDetailsDto(loaded!));
    }

    [HttpPut("{id:int}/seats")]
    [ProducesResponseType(typeof(BookingDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ModifySeats(
        int id,
        [FromBody] ModifyBookingRequest request,
        [FromServices] IValidator<ModifyBookingRequest> validator,
        CancellationToken ct)
    {
        if (id <= 0)
            throw new ValidationFailedException("Booking ID must be a positive integer.");

        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var currentUserId = GetCurrentUserId();
        var bookingPreview = await _db.Bookings
            .AsNoTracking()
            .Include(b => b.Flight)
            .FirstOrDefaultAsync(b => b.BookingId == id, ct)
            ?? throw new NotFoundException("Booking not found.");

        EnsureOwnershipOrStaff(bookingPreview.UserId);

        if (bookingPreview.Status is not (BookingStatus.Pending or BookingStatus.Confirmed))
            throw new ConflictException($"Seats cannot be modified when booking status is '{bookingPreview.Status}'.");

        if (bookingPreview.Flight.DepartureTimeUtc <= DateTime.UtcNow.AddHours(2))
            throw new ConflictException("Seat modifications are closed within 2 hours of departure.");

        await using var distLock = await _cache.TryAcquireDistributedLockAsync(
            $"booking:flight:{bookingPreview.FlightId}", TimeSpan.FromSeconds(15), ct);

        if (distLock == null)
            throw new ConflictException("Seat map is currently busy. Please retry.");

        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var booking = await _db.Bookings
            .Include(b => b.Flight)
            .Include(b => b.Passengers)
                .ThenInclude(p => p.FlightSeat)
            .Include(b => b.Tickets)
            .FirstOrDefaultAsync(b => b.BookingId == id, ct)
            ?? throw new NotFoundException("Booking not found.");

        var passengersById = booking.Passengers.ToDictionary(p => p.PassengerId);
        foreach (var change in request.SeatChanges)
        {
            if (!passengersById.ContainsKey(change.PassengerId))
                throw new ForbiddenException($"Passenger {change.PassengerId} does not belong to this booking.");
        }

        var targetSeatNumbers = request.SeatChanges
            .Select(c => c.NewSeatNumber.Trim().ToUpperInvariant())
            .ToList();

        var oldSeatIds = request.SeatChanges
            .Select(c => passengersById[c.PassengerId].FlightSeatId)
            .Where(sid => sid.HasValue)
            .Select(sid => sid!.Value)
            .Distinct()
            .ToList();

        // Lock both old seats and target new seats inside the transaction
        var seatParams = new List<SqlParameter> { new("@flightId", booking.FlightId) };
        var placeholders = new List<string>(targetSeatNumbers.Count);
        for (int i = 0; i < targetSeatNumbers.Count; i++)
        {
            var paramName = $"@targetSeat{i}";
            seatParams.Add(new SqlParameter(paramName, targetSeatNumbers[i]));
            placeholders.Add(paramName);
        }

        var lockedTargetSeats = await _db.FlightSeats
            .FromSqlRaw(
                $"SELECT * FROM FlightSeats WITH (UPDLOCK, ROWLOCK) WHERE FlightId = @flightId AND IsDeleted = 0 AND SeatNumber IN ({string.Join(", ", placeholders)})",
                seatParams.ToArray())
            .ToListAsync(ct);

        if (lockedTargetSeats.Count != targetSeatNumbers.Count)
            throw new NotFoundException("One or more requested seats do not exist on this flight.");

        var oldSeats = oldSeatIds.Count > 0
            ? await _db.FlightSeats.Where(s => oldSeatIds.Contains(s.FlightSeatId)).ToListAsync(ct)
            : new List<FlightSeat>();

        // Release the changing passengers' old seats first (allows intra-booking seat swaps)
        var targetSeatStatus = booking.Status == BookingStatus.Confirmed ? SeatStatus.Booked : SeatStatus.Reserved;
        foreach (var oldSeat in oldSeats)
        {
            oldSeat.Status = SeatStatus.Available;
            oldSeat.BookingId = null;
            oldSeat.PassengerId = null;
            oldSeat.ReservedUntilUtc = null;
        }

        var targetSeatsByNumber = lockedTargetSeats.ToDictionary(s => s.SeatNumber, StringComparer.OrdinalIgnoreCase);

        foreach (var change in request.SeatChanges)
        {
            var passenger = passengersById[change.PassengerId];
            var newSeat = targetSeatsByNumber[change.NewSeatNumber.Trim().ToUpperInvariant()];

            if (newSeat.ClassId != passenger.ClassId)
                throw new ValidationFailedException($"Seat '{newSeat.SeatNumber}' does not match passenger's ticketed cabin class.");

            if (newSeat.Status != SeatStatus.Available)
                throw new ConflictException($"Seat '{newSeat.SeatNumber}' is already occupied.");

            newSeat.Status = targetSeatStatus;
            newSeat.BookingId = booking.BookingId;
            newSeat.PassengerId = passenger.PassengerId;
            newSeat.ReservedUntilUtc = booking.Status == BookingStatus.Pending ? DateTime.UtcNow.AddMinutes(30) : null;

            passenger.FlightSeatId = newSeat.FlightSeatId;

            var ticket = booking.Tickets.FirstOrDefault(t => t.PassengerId == passenger.PassengerId);
            if (ticket != null)
            {
                ticket.SeatNum = newSeat.SeatNumber;
            }
        }

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await InvalidateFlightCachesAsync(booking.FlightId, ct);

        await _audit.LogAsync(
            currentUserId, User.FindFirstValue(ClaimTypes.Email), "BOOKING_SEATS_MODIFIED",
            nameof(Booking), booking.BookingId.ToString(),
            new { seatChanges = request.SeatChanges.Select(s => new { s.PassengerId, s.NewSeatNumber }) },
            GetClientIp(), GetUserAgent(), ct);

        var updated = await LoadBookingDetailsEntityAsync(id, ct);
        return Ok(MapToDetailsDto(updated!));
    }

    [HttpPost("{id:int}/cancel")]
    [ProducesResponseType(typeof(BookingDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Cancel(int id, CancellationToken ct)
    {
        if (id <= 0)
            throw new ValidationFailedException("Booking ID must be a positive integer.");

        var currentUserId = GetCurrentUserId();
        var nowUtc = DateTime.UtcNow;

        var bookingPreview = await _db.Bookings
            .AsNoTracking()
            .Include(b => b.Flight)
            .FirstOrDefaultAsync(b => b.BookingId == id, ct)
            ?? throw new NotFoundException("Booking not found.");

        EnsureOwnershipOrStaff(bookingPreview.UserId);

        if (!Booking.IsValidTransition(bookingPreview.Status, BookingStatus.Cancelled))
            throw new ConflictException($"Booking cannot be cancelled in status '{bookingPreview.Status}'.");

        if (!IsAdminOrAgent() && bookingPreview.Flight.DepartureTimeUtc <= nowUtc)
            throw new ConflictException("Past or departed flights cannot be cancelled.");

        await using var distLock = await _cache.TryAcquireDistributedLockAsync(
            $"booking:flight:{bookingPreview.FlightId}", TimeSpan.FromSeconds(15), ct);

        if (distLock == null)
            throw new ConflictException("Booking cancellation is currently busy. Please retry.");

        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var flight = await _db.Flights
            .FromSqlRaw(
                "SELECT * FROM Flights WITH (UPDLOCK, ROWLOCK) WHERE FlightId = @flightId AND IsDeleted = 0",
                new SqlParameter("@flightId", bookingPreview.FlightId))
            .FirstAsync(ct);

        var booking = await _db.Bookings
            .Include(b => b.Passengers)
            .FirstOrDefaultAsync(b => b.BookingId == id, ct)
            ?? throw new NotFoundException("Booking not found.");

        if (!Booking.IsValidTransition(booking.Status, BookingStatus.Cancelled))
            throw new ConflictException($"Booking cannot be cancelled in status '{booking.Status}'.");

        var seatIds = booking.Passengers
            .Where(p => p.FlightSeatId.HasValue)
            .Select(p => p.FlightSeatId!.Value)
            .ToList();

        if (seatIds.Count > 0)
        {
            var seats = await _db.FlightSeats
                .Where(s => seatIds.Contains(s.FlightSeatId))
                .ToListAsync(ct);

            foreach (var seat in seats)
            {
                seat.Status = SeatStatus.Available;
                seat.BookingId = null;
                seat.PassengerId = null;
                seat.ReservedUntilUtc = null;
            }
        }

        // Restore seat counts per cabin class and overall flight
        var releasedByClass = booking.Passengers
            .GroupBy(p => p.ClassId)
            .Select(g => new { ClassId = g.Key, Count = g.Count() })
            .ToList();

        foreach (var group in releasedByClass)
        {
            var fsc = await _db.FlightSeatClasses
                .FirstOrDefaultAsync(x => x.FlightId == booking.FlightId && x.ClassId == group.ClassId, ct);

            if (fsc != null)
            {
                fsc.AvailableSeats += group.Count;
            }
        }

        flight.AvailableSeats += booking.Passengers.Count;

        // Restore redeemed points on cancellation if not already refunded
        if (booking.PointsUsed > 0)
        {
            var alreadyRefundedPoints = await _db.PointsTransactions
                .AnyAsync(pt => pt.BookingId == booking.BookingId && pt.Type == PointsTransactionType.Refunded, ct);

            if (!alreadyRefundedPoints)
            {
                var reward = await _db.RewardAccounts.FirstOrDefaultAsync(r => r.UserId == booking.UserId, ct);
                if (reward != null)
                {
                    reward.PointsBalance += booking.PointsUsed;
                    _db.PointsTransactions.Add(new PointsTransaction
                    {
                        AccountId = reward.AccountId,
                        Points = booking.PointsUsed,
                        Type = PointsTransactionType.Refunded,
                        DateUtc = nowUtc,
                        BookingId = booking.BookingId,
                        Description = $"Restored {booking.PointsUsed} redeemed points on cancellation of {booking.PNR}"
                    });
                }
            }
        }

        booking.Status = BookingStatus.Cancelled;
        booking.CancelledAtUtc = nowUtc;

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await InvalidateFlightCachesAsync(booking.FlightId, ct);

        await _audit.LogAsync(
            currentUserId, User.FindFirstValue(ClaimTypes.Email), "BOOKING_CANCELLED",
            nameof(Booking), booking.BookingId.ToString(),
            new { pnr = booking.PNR },
            GetClientIp(), GetUserAgent(), ct);

        var updated = await LoadBookingDetailsEntityAsync(id, ct);
        return Ok(MapToDetailsDto(updated!));
    }

    [HttpGet("{id:int}/receipt")]
    [ProducesResponseType(typeof(BookingReceiptDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> GetReceipt(int id, CancellationToken ct)
    {
        if (id <= 0)
            throw new ValidationFailedException("Booking ID must be a positive integer.");

        var booking = await LoadBookingDetailsEntityAsync(id, ct)
            ?? throw new NotFoundException("Booking not found.");

        EnsureOwnershipOrStaff(booking.UserId);

        if (booking.Payment == null ||
            booking.Payment.PayStatus is not (PaymentStatus.Completed or PaymentStatus.Refunded))
        {
            throw new ConflictException("Receipt is only available after payment completion.");
        }

        var receipt = new BookingReceiptDto(
            booking.BookingId,
            booking.PNR,
            booking.Payment.StripePaymentIntentId ?? booking.Payment.TransactionRef,
            booking.SubtotalPrice,
            booking.CouponDiscountAmount,
            booking.PointsDiscountAmount,
            booking.Payment.Amount,
            booking.Currency,
            booking.Payment.PayMethod.ToString(),
            booking.Payment.PayStatus.ToString(),
            booking.Payment.PayDateUtc,
            booking.Flight.FlightNum,
            $"{booking.Flight.DepartureAirport.IataCode} -> {booking.Flight.ArrivalAirport.IataCode}",
            booking.Flight.DepartureTimeUtc,
            MapPassengers(booking));

        return Ok(receipt);
    }

    [HttpGet("{id:int}/ticket/pdf")]
    [Produces("application/pdf")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DownloadTicketPdf(int id, CancellationToken ct)
    {
        if (id <= 0)
            throw new ValidationFailedException("Booking ID must be a positive integer.");

        var userId = GetCurrentUserId();
        var pdfBytes = await _pdfTicketService.GenerateBoardingPassPdfAsync(id, userId, IsAdminOrAgent(), ct);

        // Strict sanitized download filename (file path traversal prevention)
        var safeFileName = $"AeroFly-BoardingPass-AF{id:D6}.pdf";
        return File(pdfBytes, "application/pdf", safeFileName);
    }

    private async Task<Booking?> LoadBookingDetailsEntityAsync(int bookingId, CancellationToken ct)
    {
        return await _db.Bookings
            .AsNoTracking()
            .Include(b => b.Flight).ThenInclude(f => f.DepartureAirport)
            .Include(b => b.Flight).ThenInclude(f => f.ArrivalAirport)
            .Include(b => b.Payment)
            .Include(b => b.Passengers).ThenInclude(p => p.FlightSeat)
            .Include(b => b.Passengers).ThenInclude(p => p.FlightSeatClass).ThenInclude(fsc => fsc.SeatClass)
            .Include(b => b.Tickets)
            .FirstOrDefaultAsync(b => b.BookingId == bookingId, ct);
    }

    private static BookingDetailsDto MapToDetailsDto(Booking booking)
    {
        return new BookingDetailsDto(
            booking.BookingId,
            booking.PNR,
            booking.BookingDateUtc,
            booking.Status.ToString(),
            booking.SubtotalPrice,
            booking.CouponDiscountAmount,
            booking.PointsDiscountAmount,
            booking.TotalPrice,
            booking.Currency,
            booking.PointsUsed,
            booking.Flight.FlightNum,
            booking.Flight.DepartureAirport.Name,
            booking.Flight.DepartureAirport.IataCode,
            booking.Flight.ArrivalAirport.Name,
            booking.Flight.ArrivalAirport.IataCode,
            booking.Flight.DepartureTimeUtc,
            booking.Flight.ArrivalTimeUtc,
            booking.Payment?.PayStatus.ToString() ?? PaymentStatus.Pending.ToString(),
            booking.ConfirmedAtUtc,
            booking.CancelledAtUtc,
            MapPassengers(booking));
    }

    private static IReadOnlyList<BookingPassengerDto> MapPassengers(Booking booking)
    {
        return booking.Passengers.Select(p =>
        {
            var ticket = booking.Tickets.FirstOrDefault(t => t.PassengerId == p.PassengerId);
            return new BookingPassengerDto(
                p.PassengerId,
                p.FullName,
                PiiMasker.MaskPassport(p.PassportNumber),
                p.DateOfBirth,
                p.FlightSeatClass?.SeatClass?.ClassName ?? "Standard",
                p.FlightSeat?.SeatNumber ?? ticket?.SeatNum,
                ticket?.TicketNumber);
        }).ToList();
    }

    private async Task InvalidateFlightCachesAsync(int flightId, CancellationToken ct)
    {
        await _cache.RemoveByPrefixAsync("flights:search:", ct);
        await _cache.RemoveByPrefixAsync($"flights:details:{flightId}:", ct);
        await _cache.RemoveByPrefixAsync($"flights:seats:{flightId}:", ct);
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

    private void EnsureOwnershipOrStaff(int ownerUserId)
    {
        if (ownerUserId != GetCurrentUserId() && !IsAdminOrAgent())
            throw new ForbiddenException("You do not have permission to access this booking.");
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

    private string? GetClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString();
    private string? GetUserAgent() => Request.Headers.UserAgent.FirstOrDefault();
}
