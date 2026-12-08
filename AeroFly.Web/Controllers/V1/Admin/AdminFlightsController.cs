using System.Security.Claims;
using AeroFly.Web.Application.Common;
using AeroFly.Web.Application.DTOs.Admin;
using AeroFly.Web.Application.DTOs.Flights;
using AeroFly.Web.Domain.Entities;
using AeroFly.Web.Domain.Enums;
using AeroFly.Web.Infrastructure.Data;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AeroFly.Web.Controllers.V1.Admin;

[ApiController]
[Route("api/v1/admin/flights")]
[Authorize(Policy = "AdminOnly")]
[Produces("application/json")]
public sealed class AdminFlightsController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IRedisCacheService _cache;
    private readonly IAuditService _audit;

    public AdminFlightsController(
        ApplicationDbContext db,
        IRedisCacheService cache,
        IAuditService audit)
    {
        _db = db;
        _cache = cache;
        _audit = audit;
    }

    [HttpPost("airports")]
    [ProducesResponseType(typeof(AirportDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateAirport(
        [FromBody] CreateAirportRequest request,
        [FromServices] IValidator<CreateAirportRequest> validator,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var iata = request.IataCode.Trim().ToUpperInvariant();
        if (await _db.Airports.AnyAsync(a => a.IataCode == iata, ct))
            throw new ConflictException($"Airport with IATA code '{iata}' already exists.");

        var airport = new Airport
        {
            Name = request.Name.Trim(),
            City = request.City.Trim(),
            Country = request.Country.Trim(),
            IataCode = iata,
            Latitude = request.Latitude,
            Longitude = request.Longitude
        };

        _db.Airports.Add(airport);
        await _db.SaveChangesAsync(ct);

        await _cache.RemoveAsync("flights:airports:all", ct);

        await _audit.LogAsync(
            GetCurrentUserId(), User.FindFirstValue(ClaimTypes.Email), "ADMIN_AIRPORT_CREATED",
            nameof(Airport), airport.AirportId.ToString(),
            new { iataCode = airport.IataCode, city = airport.City },
            GetClientIp(), GetUserAgent(), ct);

        var dto = new AirportDto(airport.AirportId, airport.Name, airport.City, airport.Country, airport.IataCode);
        return Created($"/api/v1/flights/airports", dto);
    }

    [HttpPost]
    [ProducesResponseType(typeof(FlightDetailsDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CreateFlight(
        [FromBody] CreateFlightRequest request,
        [FromServices] IValidator<CreateFlightRequest> validator,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var depAirport = await _db.Airports.FirstOrDefaultAsync(a => a.AirportId == request.DepartureAirportId, ct)
            ?? throw new NotFoundException("Departure airport not found.");
        var arrAirport = await _db.Airports.FirstOrDefaultAsync(a => a.AirportId == request.ArrivalAirportId, ct)
            ?? throw new NotFoundException("Arrival airport not found.");

        var seatClasses = await _db.SeatClasses.OrderBy(s => s.ClassId).ToListAsync(ct);
        if (seatClasses.Count == 0)
            throw new DomainException("Seat classes are not configured in the system.");

        var totalSeats = request.EconomySeats + request.BusinessSeats + request.FirstClassSeats;

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var flight = new Flight
        {
            FlightNum = request.FlightNumber.Trim().ToUpperInvariant(),
            DepartureAirportId = depAirport.AirportId,
            ArrivalAirportId = arrAirport.AirportId,
            DepartureTimeUtc = DateTime.SpecifyKind(request.DepartureTimeUtc, DateTimeKind.Utc),
            ArrivalTimeUtc = DateTime.SpecifyKind(request.ArrivalTimeUtc, DateTimeKind.Utc),
            BasePrice = decimal.Round(request.BasePriceUsd, 2, MidpointRounding.AwayFromZero),
            BaseCurrency = "USD",
            AvailableSeats = totalSeats,
            Status = request.Status
        };

        _db.Flights.Add(flight);
        await _db.SaveChangesAsync(ct);

        var classCapacities = new List<(SeatClass Sc, int Count)>();
        foreach (var sc in seatClasses)
        {
            var count = sc.ClassName.ToLowerInvariant() switch
            {
                "first class" => request.FirstClassSeats,
                "business" => request.BusinessSeats,
                _ => request.EconomySeats
            };

            if (count > 0)
            {
                classCapacities.Add((sc, count));
                _db.FlightSeatClasses.Add(new FlightSeatClass
                {
                    FlightId = flight.FlightId,
                    ClassId = sc.ClassId,
                    AvailableSeats = count,
                    FinalPrice = decimal.Round(flight.BasePrice * sc.ClassMultiplier, 2, MidpointRounding.AwayFromZero)
                });
            }
        }

        // Generate physical FlightSeat map (6 seats per row: A-F)
        var seatLetters = new[] { "A", "B", "C", "D", "E", "F" };
        var generatedSeats = new List<FlightSeat>(totalSeats);
        var currentRow = 1;

        foreach (var (sc, count) in classCapacities.OrderByDescending(x => x.Sc.ClassMultiplier))
        {
            var remaining = count;
            while (remaining > 0)
            {
                for (int col = 0; col < 6 && remaining > 0; col++)
                {
                    var letter = seatLetters[col];
                    generatedSeats.Add(new FlightSeat
                    {
                        FlightId = flight.FlightId,
                        ClassId = sc.ClassId,
                        RowNumber = currentRow,
                        SeatLetter = letter,
                        SeatNumber = $"{currentRow}{letter}",
                        IsWindow = letter is "A" or "F",
                        IsAisle = letter is "C" or "D",
                        IsExitRow = currentRow == 6,
                        Status = SeatStatus.Available
                    });
                    remaining--;
                }
                currentRow++;
            }
        }

        _db.FlightSeats.AddRange(generatedSeats);
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await _cache.RemoveByPrefixAsync("flights:", ct);

        await _audit.LogAsync(
            GetCurrentUserId(), User.FindFirstValue(ClaimTypes.Email), "ADMIN_FLIGHT_CREATED",
            nameof(Flight), flight.FlightId.ToString(),
            new { flightNum = flight.FlightNum, route = $"{depAirport.IataCode}-{arrAirport.IataCode}", totalSeats },
            GetClientIp(), GetUserAgent(), ct);

        var classDtos = classCapacities.Select(c => new FlightSeatClassDto(
            c.Sc.ClassId,
            c.Sc.ClassName,
            decimal.Round(flight.BasePrice * c.Sc.ClassMultiplier, 2, MidpointRounding.AwayFromZero),
            "USD",
            c.Count)).ToList();

        var details = new FlightDetailsDto(
            flight.FlightId,
            flight.FlightNum,
            new AirportDto(depAirport.AirportId, depAirport.Name, depAirport.City, depAirport.Country, depAirport.IataCode),
            new AirportDto(arrAirport.AirportId, arrAirport.Name, arrAirport.City, arrAirport.Country, arrAirport.IataCode),
            flight.DepartureTimeUtc,
            flight.ArrivalTimeUtc,
            Math.Round((flight.ArrivalTimeUtc - flight.DepartureTimeUtc).TotalMinutes, 1),
            flight.Status.ToString(),
            flight.AvailableSeats,
            "USD",
            classDtos);

        return Created($"/api/v1/flights/{flight.FlightId}", details);
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateFlight(
        int id,
        [FromBody] UpdateFlightRequest request,
        [FromServices] IValidator<UpdateFlightRequest> validator,
        CancellationToken ct)
    {
        if (id <= 0)
            throw new ValidationFailedException("Flight ID must be positive.");

        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var flight = await _db.Flights
            .Include(f => f.FlightSeatClasses).ThenInclude(fsc => fsc.SeatClass)
            .FirstOrDefaultAsync(f => f.FlightId == id, ct)
            ?? throw new NotFoundException("Flight not found.");

        if (!await _db.Airports.AnyAsync(a => a.AirportId == request.DepartureAirportId, ct) ||
            !await _db.Airports.AnyAsync(a => a.AirportId == request.ArrivalAirportId, ct))
        {
            throw new NotFoundException("Departure or arrival airport not found.");
        }

        flight.FlightNum = request.FlightNumber.Trim().ToUpperInvariant();
        flight.DepartureAirportId = request.DepartureAirportId;
        flight.ArrivalAirportId = request.ArrivalAirportId;
        flight.DepartureTimeUtc = DateTime.SpecifyKind(request.DepartureTimeUtc, DateTimeKind.Utc);
        flight.ArrivalTimeUtc = DateTime.SpecifyKind(request.ArrivalTimeUtc, DateTimeKind.Utc);
        flight.BasePrice = decimal.Round(request.BasePriceUsd, 2, MidpointRounding.AwayFromZero);
        flight.Status = request.Status;

        foreach (var fsc in flight.FlightSeatClasses)
        {
            fsc.FinalPrice = decimal.Round(flight.BasePrice * fsc.SeatClass.ClassMultiplier, 2, MidpointRounding.AwayFromZero);
        }

        await _db.SaveChangesAsync(ct);
        await _cache.RemoveByPrefixAsync("flights:", ct);

        await _audit.LogAsync(
            GetCurrentUserId(), User.FindFirstValue(ClaimTypes.Email), "ADMIN_FLIGHT_UPDATED",
            nameof(Flight), flight.FlightId.ToString(),
            new { flightNum = flight.FlightNum, status = flight.Status.ToString(), basePriceUsd = flight.BasePrice },
            GetClientIp(), GetUserAgent(), ct);

        return Ok(new
        {
            flightId = flight.FlightId,
            flightNumber = flight.FlightNum,
            status = flight.Status.ToString(),
            basePriceUsd = flight.BasePrice,
            departureTimeUtc = flight.DepartureTimeUtc,
            arrivalTimeUtc = flight.ArrivalTimeUtc
        });
    }

    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteFlight(int id, CancellationToken ct)
    {
        if (id <= 0)
            throw new ValidationFailedException("Flight ID must be positive.");

        var flight = await _db.Flights.FirstOrDefaultAsync(f => f.FlightId == id, ct)
            ?? throw new NotFoundException("Flight not found.");

        var hasActiveBookings = await _db.Bookings.AnyAsync(b =>
            b.FlightId == id &&
            (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.Pending), ct);

        if (hasActiveBookings)
            throw new ConflictException("Cannot delete a flight with active Pending or Confirmed bookings.");

        _db.Flights.Remove(flight); // Soft-deleted via ApplicationDbContext
        await _db.SaveChangesAsync(ct);

        await _cache.RemoveByPrefixAsync("flights:", ct);

        await _audit.LogAsync(
            GetCurrentUserId(), User.FindFirstValue(ClaimTypes.Email), "ADMIN_FLIGHT_DELETED",
            nameof(Flight), id.ToString(), null, GetClientIp(), GetUserAgent(), ct);

        return NoContent();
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

    private string? GetClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString();
    private string? GetUserAgent() => Request.Headers.UserAgent.FirstOrDefault();
}
