using System.Text.RegularExpressions;
using AeroFly.Web.Application.Common;
using AeroFly.Web.Application.DTOs.Bookings;
using AeroFly.Web.Application.DTOs.Flights;
using FluentValidation;

namespace AeroFly.Web.Application.Validators;

public sealed partial class FlightSearchQueryValidator : AbstractValidator<FlightSearchQuery>
{
    private static readonly Regex IataRegex = IataPattern();
    private static readonly Regex CurrencyRegex = CurrencyPattern();
    private static readonly HashSet<string> AllowedSortBy = new(StringComparer.OrdinalIgnoreCase)
    {
        "departure", "price", "duration"
    };

    public FlightSearchQueryValidator(ICurrencyService currencyService)
    {
        RuleFor(x => x.OriginIata)
            .Must(v => string.IsNullOrWhiteSpace(v) || IataRegex.IsMatch(v.Trim().ToUpperInvariant()))
            .WithMessage("Origin IATA code must be exactly 3 letters (e.g., CAI).");

        RuleFor(x => x.DestinationIata)
            .Must(v => string.IsNullOrWhiteSpace(v) || IataRegex.IsMatch(v.Trim().ToUpperInvariant()))
            .WithMessage("Destination IATA code must be exactly 3 letters (e.g., DXB).");

        RuleFor(x => x)
            .Must(x => string.IsNullOrWhiteSpace(x.OriginIata) ||
                       string.IsNullOrWhiteSpace(x.DestinationIata) ||
                       !string.Equals(x.OriginIata.Trim(), x.DestinationIata.Trim(), StringComparison.OrdinalIgnoreCase))
            .WithMessage("Origin and destination airports must be different.");

        RuleFor(x => x.DepartureDateUtc)
            .Must(d => !d.HasValue || d.Value >= DateOnly.FromDateTime(DateTime.UtcNow))
            .WithMessage("Departure date cannot be in the past.");

        RuleFor(x => x.Passengers)
            .InclusiveBetween(1, 9)
            .WithMessage("Passenger count must be between 1 and 9.");

        RuleFor(x => x.ClassId)
            .Must(c => !c.HasValue || c.Value > 0)
            .WithMessage("Seat class ID must be positive.");

        RuleFor(x => x.Currency)
            .NotEmpty().WithMessage("Currency is required.")
            .Must(c => CurrencyRegex.IsMatch(c.Trim().ToUpperInvariant()))
            .WithMessage("Currency must be a valid 3-letter ISO code.")
            .MustAsync(async (c, ct) => await currencyService.IsSupportedCurrencyAsync(c.Trim().ToUpperInvariant(), ct))
            .WithMessage("Unsupported currency requested.");

        RuleFor(x => x.MaxPrice)
            .Must(p => !p.HasValue || p.Value > 0m)
            .WithMessage("Maximum price filter must be greater than zero.");

        RuleFor(x => x.SortBy)
            .Must(s => AllowedSortBy.Contains(s ?? string.Empty))
            .WithMessage("SortBy must be one of: departure, price, duration.");

        RuleFor(x => x.SortOrder)
            .Must(s => string.Equals(s, "asc", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(s, "desc", StringComparison.OrdinalIgnoreCase))
            .WithMessage("SortOrder must be 'asc' or 'desc'.");

        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1)
            .WithMessage("Page must be at least 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 50)
            .WithMessage("PageSize must be between 1 and 50.");
    }

    [GeneratedRegex(@"^[A-Z]{3}$", RegexOptions.Compiled)]
    private static partial Regex IataPattern();

    [GeneratedRegex(@"^[A-Z]{3}$", RegexOptions.Compiled)]
    private static partial Regex CurrencyPattern();
}

public sealed partial class BookingPassengerInputValidator : AbstractValidator<BookingPassengerInput>
{
    private static readonly Regex PassportRegex = PassportPattern();
    private static readonly Regex SeatRegex = SeatPattern();

    public BookingPassengerInputValidator()
    {
        RuleFor(x => x.SavedTravelerId)
            .Must(id => !id.HasValue || id.Value > 0)
            .WithMessage("SavedTravelerId must be positive.");

        RuleFor(x => x.FullName)
            .ValidPersonName("Passenger full name");

        RuleFor(x => x.PassportNumber)
            .NotEmpty().WithMessage("Passport number is required.")
            .Length(5, 20).WithMessage("Passport number must be between 5 and 20 characters.")
            .Must(p => !CommonValidationRules.ContainsDangerousInput(p))
            .WithMessage("Passport number contains invalid characters.")
            .Must(p => PassportRegex.IsMatch(p.Trim()))
            .WithMessage("Passport number may only contain letters, digits, and hyphens.");

        RuleFor(x => x.DateOfBirth)
            .Must(dob => dob <= DateOnly.FromDateTime(DateTime.UtcNow))
            .WithMessage("Passenger date of birth cannot be in the future.")
            .Must(dob => dob >= DateOnly.FromDateTime(DateTime.UtcNow.AddYears(-120)))
            .WithMessage("Passenger date of birth is out of valid range.");

        RuleFor(x => x.PhoneNumber)
            .ValidE164Phone();

        RuleFor(x => x.SeatNumber)
            .NotEmpty().WithMessage("Seat selection is required for every passenger.")
            .Must(s => SeatRegex.IsMatch(s.Trim().ToUpperInvariant()))
            .WithMessage("Invalid seat number format (expected e.g. 12A).");
    }

    [GeneratedRegex(@"^[A-Za-z0-9\-]{5,20}$", RegexOptions.Compiled)]
    private static partial Regex PassportPattern();

    [GeneratedRegex(@"^[1-9]\d{0,1}[A-F]$", RegexOptions.Compiled)]
    private static partial Regex SeatPattern();
}

public sealed partial class CreateBookingRequestValidator : AbstractValidator<CreateBookingRequest>
{
    private static readonly Regex CurrencyRegex = CurrencyPattern();
    private static readonly Regex CouponRegex = CouponPattern();

    public CreateBookingRequestValidator(ICurrencyService currencyService)
    {
        RuleFor(x => x.FlightId)
            .GreaterThan(0).WithMessage("Valid FlightId is required.");

        RuleFor(x => x.ClassId)
            .GreaterThan(0).WithMessage("Valid ClassId is required.");

        RuleFor(x => x.Currency)
            .NotEmpty().WithMessage("Currency is required.")
            .Must(c => CurrencyRegex.IsMatch(c.Trim().ToUpperInvariant()))
            .WithMessage("Currency must be a valid 3-letter ISO code.")
            .MustAsync(async (c, ct) => await currencyService.IsSupportedCurrencyAsync(c.Trim().ToUpperInvariant(), ct))
            .WithMessage("Unsupported currency requested.");

        RuleFor(x => x.CouponCode)
            .Must(c => string.IsNullOrWhiteSpace(c) ||
                       (!CommonValidationRules.ContainsDangerousInput(c) && CouponRegex.IsMatch(c.Trim())))
            .WithMessage("Coupon code format is invalid.");

        RuleFor(x => x.PointsToRedeem)
            .InclusiveBetween(0, 1_000_000)
            .WithMessage("PointsToRedeem must be between 0 and 1,000,000.");

        RuleFor(x => x.Passengers)
            .NotEmpty().WithMessage("At least one passenger is required.")
            .Must(p => p.Count is >= 1 and <= 9)
            .WithMessage("Passenger count must be between 1 and 9.")
            .Must(p => p.Select(i => i.SeatNumber?.Trim().ToUpperInvariant())
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .Count() == p.Count)
            .WithMessage("Each passenger must select a distinct seat.")
            .Must(p => p.Select(i => i.PassportNumber?.Trim().ToUpperInvariant())
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .Count() == p.Count)
            .WithMessage("Duplicate passport numbers within the same booking are not allowed.");

        RuleForEach(x => x.Passengers)
            .SetValidator(new BookingPassengerInputValidator());
    }

    [GeneratedRegex(@"^[A-Z]{3}$", RegexOptions.Compiled)]
    private static partial Regex CurrencyPattern();

    [GeneratedRegex(@"^[A-Za-z0-9\-_]{3,32}$", RegexOptions.Compiled)]
    private static partial Regex CouponPattern();
}

public sealed partial class ModifyBookingRequestValidator : AbstractValidator<ModifyBookingRequest>
{
    private static readonly Regex SeatRegex = SeatPattern();

    public ModifyBookingRequestValidator()
    {
        RuleFor(x => x.SeatChanges)
            .NotEmpty().WithMessage("At least one seat change is required.")
            .Must(c => c.Count <= 9).WithMessage("Cannot modify more than 9 seats in a single request.")
            .Must(c => c.Select(s => s.PassengerId).Distinct().Count() == c.Count)
            .WithMessage("Duplicate PassengerId entries are not allowed.")
            .Must(c => c.Select(s => s.NewSeatNumber?.Trim().ToUpperInvariant())
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .Count() == c.Count)
            .WithMessage("Each passenger must be assigned a unique seat.");

        RuleForEach(x => x.SeatChanges).ChildRules(seat =>
        {
            seat.RuleFor(s => s.PassengerId).GreaterThan(0).WithMessage("Valid PassengerId is required.");
            seat.RuleFor(s => s.NewSeatNumber)
                .NotEmpty().WithMessage("NewSeatNumber is required.")
                .Must(n => SeatRegex.IsMatch(n.Trim().ToUpperInvariant()))
                .WithMessage("Invalid seat number format (expected e.g. 12A).");
        });
    }

    [GeneratedRegex(@"^[1-9]\d{0,1}[A-F]$", RegexOptions.Compiled)]
    private static partial Regex SeatPattern();
}
