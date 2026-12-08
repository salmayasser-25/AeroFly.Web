using AeroFly.Web.Application.Common;
using AeroFly.Web.Application.DTOs.Flights;
using AeroFly.Web.Domain.Enums;
using AeroFly.Web.Infrastructure.Data;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace AeroFly.Web.Controllers.V1;

[ApiController]
[Route("api/v1/flights")]
[Produces("application/json")]
public sealed class FlightsController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IRedisCacheService _cache;
    private readonly ICurrencyService _currencyService;

    public FlightsController(
        ApplicationDbContext db,
        IRedisCacheService cache,
        ICurrencyService currencyService)
    {
        _db = db;
        _cache = cache;
        _currencyService = currencyService;
    }

    [HttpGet("airports")]
    [AllowAnonymous]
    [EnableRateLimiting("search")]
    [ProducesResponseType(typeof(IReadOnlyList<AirportDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAirports(CancellationToken ct)
    {
        var airports = await _cache.GetOrCreateAsync(
            "flights:airports:all",
            async () => await _db.Airports
                .AsNoTracking()
                .OrderBy(a => a.City)
                .ThenBy(a => a.IataCode)
                .Select(a => new AirportDto(a.AirportId, a.Name, a.City, a.Country, a.IataCode))
                .ToListAsync(ct),
            TimeSpan.FromMinutes(30),
            ct);

        return Ok(airports);
    }

    [HttpGet]
    [AllowAnonymous]
    [EnableRateLimiting("search")]
    [ProducesResponseType(typeof(PagedResult<FlightSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Search(
        [FromQuery] FlightSearchQuery query,
        [FromServices] IValidator<FlightSearchQuery> validator,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(query, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var origin = query.OriginIata?.Trim().ToUpperInvariant() ?? "";
        var dest = query.DestinationIata?.Trim().ToUpperInvariant() ?? "";
        var currency = query.Currency.Trim().ToUpperInvariant();
        var sortBy = query.SortBy.Trim().ToLowerInvariant();
        var sortOrder = query.SortOrder.Trim().ToLowerInvariant();
        var dateKey = query.DepartureDateUtc?.ToString("yyyy-MM-dd") ?? "any";

        var cacheKey = $"flights:search:{origin}:{dest}:{dateKey}:{query.Passengers}:{query.ClassId?.ToString() ?? "any"}:{currency}:{query.MaxPrice?.ToString() ?? "any"}:{sortBy}:{sortOrder}:{query.Page}:{query.PageSize}";

        var result = await _cache.GetOrCreateAsync(
            cacheKey,
            async () =>
            {
                var nowUtc = DateTime.UtcNow;

                var q = _db.Flights
                    .AsNoTracking()
                    .Include(f => f.DepartureAirport)
                    .Include(f => f.ArrivalAirport)
                    .Include(f => f.FlightSeatClasses)
                    .Where(f => f.Status == FlightStatus.Scheduled &&
                                f.DepartureTimeUtc > nowUtc &&
                                f.AvailableSeats >= query.Passengers);

                if (!string.IsNullOrEmpty(origin))
                {
                    q = q.Where(f => f.DepartureAirport.IataCode == origin);
                }

                if (!string.IsNullOrEmpty(dest))
                {
                    q = q.Where(f => f.ArrivalAirport.IataCode == dest);
                }

                if (query.DepartureDateUtc.HasValue)
                {
                    var dayStartUtc = query.DepartureDateUtc.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
                    var dayEndUtc = dayStartUtc.AddDays(1);
                    q = q.Where(f => f.DepartureTimeUtc >= dayStartUtc && f.DepartureTimeUtc < dayEndUtc);
                }

                if (query.ClassId.HasValue)
                {
                    q = q.Where(f => f.FlightSeatClasses.Any(sc =>
                        sc.ClassId == query.ClassId.Value &&
                        sc.AvailableSeats >= query.Passengers));
                }

                var rawFlights = await q.ToListAsync(ct);

                var summaries = new List<FlightSummaryDto>(rawFlights.Count);
                foreach (var f in rawFlights)
                {
                    var matchingClasses = query.ClassId.HasValue
                        ? f.FlightSeatClasses.Where(sc => sc.ClassId == query.ClassId.Value).ToList()
                        : f.FlightSeatClasses.Where(sc => sc.AvailableSeats >= query.Passengers).ToList();

                    var baseStartingUsd = matchingClasses.Count > 0
                        ? matchingClasses.Min(sc => sc.FinalPrice)
                        : f.BasePrice;

                    var (convertedPrice, _) = await _currencyService.ConvertFromUsdAsync(baseStartingUsd, currency, ct);

                    if (query.MaxPrice.HasValue && convertedPrice > query.MaxPrice.Value)
                        continue;

                    var availableForSelection = query.ClassId.HasValue
                        ? matchingClasses.Sum(sc => sc.AvailableSeats)
                        : f.AvailableSeats;

                    summaries.Add(new FlightSummaryDto(
                        f.FlightId,
                        f.FlightNum,
                        f.DepartureAirport.IataCode,
                        f.DepartureAirport.City,
                        f.ArrivalAirport.IataCode,
                        f.ArrivalAirport.City,
                        f.DepartureTimeUtc,
                        f.ArrivalTimeUtc,
                        Math.Round((f.ArrivalTimeUtc - f.DepartureTimeUtc).TotalMinutes, 1),
                        convertedPrice,
                        currency,
                        availableForSelection,
                        f.Status.ToString()));
                }

                IEnumerable<FlightSummaryDto> sorted = (sortBy, sortOrder) switch
                {
                    ("price", "desc") => summaries.OrderByDescending(s => s.StartingPrice),
                    ("price", _) => summaries.OrderBy(s => s.StartingPrice),
                    ("duration", "desc") => summaries.OrderByDescending(s => s.DurationMinutes),
                    ("duration", _) => summaries.OrderBy(s => s.DurationMinutes),
                    (_, "desc") => summaries.OrderByDescending(s => s.DepartureTimeUtc),
                    _ => summaries.OrderBy(s => s.DepartureTimeUtc)
                };

                var totalCount = sorted.Count();
                var pagedItems = sorted
                    .Skip((query.Page - 1) * query.PageSize)
                    .Take(query.PageSize)
                    .ToList();

                return new PagedResult<FlightSummaryDto>(pagedItems, query.Page, query.PageSize, totalCount);
            },
            TimeSpan.FromMinutes(2),
            ct);

        return Ok(result);
    }

    [HttpGet("{id:int}")]
    [AllowAnonymous]
    [EnableRateLimiting("search")]
    [ProducesResponseType(typeof(FlightDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> GetById(
        int id,
        [FromQuery] string currency = "USD",
        CancellationToken ct = default)
    {
        if (id <= 0)
            throw new ValidationFailedException("Flight ID must be a positive integer.");

        var normalizedCurrency = currency.Trim().ToUpperInvariant();
        if (!await _currencyService.IsSupportedCurrencyAsync(normalizedCurrency, ct))
            throw new ValidationFailedException($"Unsupported currency '{normalizedCurrency}'.");

        var details = await _cache.GetOrCreateAsync(
            $"flights:details:{id}:{normalizedCurrency}",
            async () =>
            {
                var flight = await _db.Flights
                    .AsNoTracking()
                    .Include(f => f.DepartureAirport)
                    .Include(f => f.ArrivalAirport)
                    .Include(f => f.FlightSeatClasses)
                        .ThenInclude(fsc => fsc.SeatClass)
                    .FirstOrDefaultAsync(f => f.FlightId == id, ct);

                if (flight == null)
                    return null;

                var classDtos = new List<FlightSeatClassDto>();
                foreach (var sc in flight.FlightSeatClasses.OrderBy(s => s.ClassId))
                {
                    var (convertedPrice, _) = await _currencyService.ConvertFromUsdAsync(sc.FinalPrice, normalizedCurrency, ct);
                    classDtos.Add(new FlightSeatClassDto(
                        sc.ClassId,
                        sc.SeatClass.ClassName,
                        convertedPrice,
                        normalizedCurrency,
                        sc.AvailableSeats));
                }

                return new FlightDetailsDto(
                    flight.FlightId,
                    flight.FlightNum,
                    new AirportDto(
                        flight.DepartureAirport.AirportId,
                        flight.DepartureAirport.Name,
                        flight.DepartureAirport.City,
                        flight.DepartureAirport.Country,
                        flight.DepartureAirport.IataCode),
                    new AirportDto(
                        flight.ArrivalAirport.AirportId,
                        flight.ArrivalAirport.Name,
                        flight.ArrivalAirport.City,
                        flight.ArrivalAirport.Country,
                        flight.ArrivalAirport.IataCode),
                    flight.DepartureTimeUtc,
                    flight.ArrivalTimeUtc,
                    Math.Round((flight.ArrivalTimeUtc - flight.DepartureTimeUtc).TotalMinutes, 1),
                    flight.Status.ToString(),
                    flight.AvailableSeats,
                    normalizedCurrency,
                    classDtos);
            },
            TimeSpan.FromMinutes(2),
            ct);

        if (details == null)
            throw new NotFoundException("Flight not found.");

        return Ok(details);
    }

    [HttpGet("{id:int}/seats")]
    [AllowAnonymous]
    [EnableRateLimiting("search")]
    [ProducesResponseType(typeof(FlightSeatMapDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> GetSeatMap(
        int id,
        [FromQuery] int? classId = null,
        [FromQuery] string currency = "USD",
        CancellationToken ct = default)
    {
        if (id <= 0)
            throw new ValidationFailedException("Flight ID must be a positive integer.");

        if (classId.HasValue && classId.Value <= 0)
            throw new ValidationFailedException("ClassId must be a positive integer.");

        var normalizedCurrency = currency.Trim().ToUpperInvariant();
        if (!await _currencyService.IsSupportedCurrencyAsync(normalizedCurrency, ct))
            throw new ValidationFailedException($"Unsupported currency '{normalizedCurrency}'.");

        var seatMap = await _cache.GetOrCreateAsync(
            $"flights:seats:{id}:{classId?.ToString() ?? "all"}:{normalizedCurrency}",
            async () =>
            {
                var flight = await _db.Flights
                    .AsNoTracking()
                    .Include(f => f.FlightSeatClasses)
                        .ThenInclude(fsc => fsc.SeatClass)
                    .FirstOrDefaultAsync(f => f.FlightId == id, ct);

                if (flight == null)
                    return null;

                var classPrices = new Dictionary<int, (string Name, decimal ConvertedPrice)>();
                foreach (var fsc in flight.FlightSeatClasses)
                {
                    var (converted, _) = await _currencyService.ConvertFromUsdAsync(fsc.FinalPrice, normalizedCurrency, ct);
                    classPrices[fsc.ClassId] = (fsc.SeatClass.ClassName, converted);
                }

                var seatQuery = _db.FlightSeats
                    .AsNoTracking()
                    .Where(s => s.FlightId == id);

                if (classId.HasValue)
                {
                    seatQuery = seatQuery.Where(s => s.ClassId == classId.Value);
                }

                var seats = await seatQuery
                    .OrderBy(s => s.RowNumber)
                    .ThenBy(s => s.SeatLetter)
                    .ToListAsync(ct);

                var seatDtos = seats.Select(s =>
                {
                    var classInfo = classPrices.TryGetValue(s.ClassId, out var info)
                        ? info
                        : (Name: "Standard", ConvertedPrice: flight.BasePrice);

                    return new FlightSeatDto(
                        s.FlightSeatId,
                        s.SeatNumber,
                        s.RowNumber,
                        s.SeatLetter,
                        s.ClassId,
                        classInfo.Name,
                        s.IsWindow,
                        s.IsAisle,
                        s.IsExitRow,
                        s.Status.ToString(),
                        classInfo.ConvertedPrice,
                        normalizedCurrency);
                }).ToList();

                var availableCount = seats.Count(s => s.Status == SeatStatus.Available);

                return new FlightSeatMapDto(
                    flight.FlightId,
                    flight.FlightNum,
                    normalizedCurrency,
                    availableCount,
                    seatDtos);
            },
            TimeSpan.FromSeconds(30),
            ct);

        if (seatMap == null)
            throw new NotFoundException("Flight not found.");

        return Ok(seatMap);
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
