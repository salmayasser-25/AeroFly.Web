using AeroFly.Web.Domain.Enums;

namespace AeroFly.Web.Application.DTOs.Admin;

public sealed record AdminDashboardStatsDto(
    int TotalFlights,
    int TotalBookings,
    int ActiveUsers,
    decimal TotalRevenueUsd,
    int PendingRefunds,
    DateTime GeneratedAtUtc
);

public sealed record CreateFlightRequest(
    string FlightNumber,
    int DepartureAirportId,
    int ArrivalAirportId,
    DateTime DepartureTimeUtc,
    DateTime ArrivalTimeUtc,
    decimal BasePriceUsd,
    int EconomySeats,
    int BusinessSeats,
    int FirstClassSeats,
    FlightStatus Status = FlightStatus.Scheduled
);

public sealed record UpdateFlightRequest(
    string FlightNumber,
    int DepartureAirportId,
    int ArrivalAirportId,
    DateTime DepartureTimeUtc,
    DateTime ArrivalTimeUtc,
    decimal BasePriceUsd,
    FlightStatus Status
);

public sealed record CreateAirportRequest(
    string Name,
    string City,
    string Country,
    string IataCode,
    double Latitude,
    double Longitude
);

public sealed record CreateCouponRequest(
    string Code,
    CouponDiscountType DiscountType,
    decimal DiscountValue,
    decimal MinSpend,
    decimal? MaxDiscountAmount,
    int MaxUses,
    int MaxUsesPerUser,
    DateTime ValidFromUtc,
    DateTime ValidUntilUtc
);

public sealed record BlockUserRequest(
    int Minutes = 15,
    string? Reason = null
);

public sealed record UpdateUserRoleRequest(
    UserRole Role
);

public sealed record AdminUserDto(
    int UserId,
    string FullName,
    string Email,
    string Role,
    bool EmailConfirmed,
    bool IsLockedOut,
    DateTime? LockoutEndUtc,
    int RewardPoints,
    int TotalBookings,
    decimal TotalSpentUsd,
    DateTime CreatedAtUtc
);

public sealed record AuditLogDto(
    long AuditLogId,
    int? ActorUserId,
    string? MaskedActorEmail,
    string Action,
    string EntityName,
    string? EntityId,
    string? DetailsJson,
    string? IpAddress,
    DateTime TimestampUtc
);
