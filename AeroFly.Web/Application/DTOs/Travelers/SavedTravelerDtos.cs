namespace AeroFly.Web.Application.DTOs.Travelers;

public sealed record CreateSavedTravelerRequest(
    string FullName,
    string PassportNumber,
    DateOnly DateOfBirth,
    string? PhoneNumber,
    string? Nationality,
    bool IsDefault = false
);

public sealed record UpdateSavedTravelerRequest(
    string FullName,
    string PassportNumber,
    DateOnly DateOfBirth,
    string? PhoneNumber,
    string? Nationality,
    bool IsDefault = false
);

public sealed record SavedTravelerDto(
    int SavedTravelerId,
    string FullName,
    string MaskedPassport,
    DateOnly DateOfBirth,
    string? MaskedPhone,
    string? Nationality,
    bool IsDefault,
    DateTime CreatedAtUtc
);
