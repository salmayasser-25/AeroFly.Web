namespace AeroFly.Web.Application.DTOs.Flights;

public sealed record FlightSearchQuery(
    string? OriginIata,
    string? DestinationIata,
    DateOnly? DepartureDateUtc,
    int Passengers = 1,
    int? ClassId = null,
    string Currency = "USD",
    decimal? MaxPrice = null,
    string SortBy = "departure",
    string SortOrder = "asc",
    int Page = 1,
    int PageSize = 10
);

public sealed record AirportDto(
    int AirportId,
    string Name,
    string City,
    string Country,
    string IataCode
);

public sealed record FlightSummaryDto(
    int FlightId,
    string FlightNumber,
    string DepartureIata,
    string DepartureCity,
    string ArrivalIata,
    string ArrivalCity,
    DateTime DepartureTimeUtc,
    DateTime ArrivalTimeUtc,
    double DurationMinutes,
    decimal StartingPrice,
    string Currency,
    int AvailableSeats,
    string Status
);

public sealed record FlightSeatClassDto(
    int ClassId,
    string ClassName,
    decimal Price,
    string Currency,
    int AvailableSeats
);

public sealed record FlightDetailsDto(
    int FlightId,
    string FlightNumber,
    AirportDto DepartureAirport,
    AirportDto ArrivalAirport,
    DateTime DepartureTimeUtc,
    DateTime ArrivalTimeUtc,
    double DurationMinutes,
    string Status,
    int TotalAvailableSeats,
    string Currency,
    IReadOnlyList<FlightSeatClassDto> SeatClasses
);

public sealed record FlightSeatDto(
    int FlightSeatId,
    string SeatNumber,
    int RowNumber,
    string SeatLetter,
    int ClassId,
    string ClassName,
    bool IsWindow,
    bool IsAisle,
    bool IsExitRow,
    string Status,
    decimal Price,
    string Currency
);

public sealed record FlightSeatMapDto(
    int FlightId,
    string FlightNumber,
    string Currency,
    int AvailableCount,
    IReadOnlyList<FlightSeatDto> Seats
);
