using System.Text.RegularExpressions;
using AeroFly.Web.Application.DTOs.Admin;
using AeroFly.Web.Application.DTOs.PaymentsAndPromos;
using AeroFly.Web.Application.DTOs.Travelers;
using AeroFly.Web.Domain.Enums;
using FluentValidation;

namespace AeroFly.Web.Application.Validators;

public sealed partial class CreateSavedTravelerRequestValidator : AbstractValidator<CreateSavedTravelerRequest>
{
    private static readonly Regex PassportRegex = PassportPattern();
    private static readonly Regex PlaceNameRegex = PlacePattern();

    public CreateSavedTravelerRequestValidator()
    {
        RuleFor(x => x.FullName).ValidPersonName("Traveler full name");

        RuleFor(x => x.PassportNumber)
            .NotEmpty().WithMessage("Passport number is required.")
            .Length(5, 20).WithMessage("Passport number must be between 5 and 20 characters.")
            .Must(p => !CommonValidationRules.ContainsDangerousInput(p)).WithMessage("Invalid passport number.")
            .Must(p => PassportRegex.IsMatch(p.Trim())).WithMessage("Passport number may only contain letters, digits, and hyphens.");

        RuleFor(x => x.DateOfBirth)
            .Must(dob => dob <= DateOnly.FromDateTime(DateTime.UtcNow))
            .WithMessage("Date of birth cannot be in the future.")
            .Must(dob => dob >= DateOnly.FromDateTime(DateTime.UtcNow.AddYears(-120)))
            .WithMessage("Date of birth is out of valid range.");

        RuleFor(x => x.PhoneNumber).ValidE164Phone();

        RuleFor(x => x.Nationality)
            .Must(n => string.IsNullOrWhiteSpace(n) ||
                       (n.Trim().Length is >= 2 and <= 60 &&
                        !CommonValidationRules.ContainsDangerousInput(n) &&
                        PlaceNameRegex.IsMatch(n.Trim())))
            .WithMessage("Nationality must be 2-60 alphabetic characters.");
    }

    [GeneratedRegex(@"^[A-Za-z0-9\-]{5,20}$", RegexOptions.Compiled)]
    private static partial Regex PassportPattern();

    [GeneratedRegex(@"^[\p{L}\s\-]{2,60}$", RegexOptions.Compiled)]
    private static partial Regex PlacePattern();
}

public sealed partial class UpdateSavedTravelerRequestValidator : AbstractValidator<UpdateSavedTravelerRequest>
{
    private static readonly Regex PassportRegex = PassportPattern();
    private static readonly Regex PlaceNameRegex = PlacePattern();

    public UpdateSavedTravelerRequestValidator()
    {
        RuleFor(x => x.FullName).ValidPersonName("Traveler full name");

        RuleFor(x => x.PassportNumber)
            .NotEmpty().WithMessage("Passport number is required.")
            .Length(5, 20).WithMessage("Passport number must be between 5 and 20 characters.")
            .Must(p => !CommonValidationRules.ContainsDangerousInput(p)).WithMessage("Invalid passport number.")
            .Must(p => PassportRegex.IsMatch(p.Trim())).WithMessage("Passport number may only contain letters, digits, and hyphens.");

        RuleFor(x => x.DateOfBirth)
            .Must(dob => dob <= DateOnly.FromDateTime(DateTime.UtcNow))
            .WithMessage("Date of birth cannot be in the future.")
            .Must(dob => dob >= DateOnly.FromDateTime(DateTime.UtcNow.AddYears(-120)))
            .WithMessage("Date of birth is out of valid range.");

        RuleFor(x => x.PhoneNumber).ValidE164Phone();

        RuleFor(x => x.Nationality)
            .Must(n => string.IsNullOrWhiteSpace(n) ||
                       (n.Trim().Length is >= 2 and <= 60 &&
                        !CommonValidationRules.ContainsDangerousInput(n) &&
                        PlaceNameRegex.IsMatch(n.Trim())))
            .WithMessage("Nationality must be 2-60 alphabetic characters.");
    }

    [GeneratedRegex(@"^[A-Za-z0-9\-]{5,20}$", RegexOptions.Compiled)]
    private static partial Regex PassportPattern();

    [GeneratedRegex(@"^[\p{L}\s\-]{2,60}$", RegexOptions.Compiled)]
    private static partial Regex PlacePattern();
}

public sealed class CreatePaymentIntentRequestValidator : AbstractValidator<CreatePaymentIntentRequest>
{
    public CreatePaymentIntentRequestValidator()
    {
        RuleFor(x => x.BookingId)
            .GreaterThan(0).WithMessage("Valid BookingId is required.");
    }
}

public sealed class RefundRequestValidator : AbstractValidator<RefundRequest>
{
    public RefundRequestValidator()
    {
        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("Refund reason is required.")
            .Length(5, 300).WithMessage("Refund reason must be between 5 and 300 characters.")
            .Must(r => !CommonValidationRules.ContainsDangerousInput(r))
            .WithMessage("Refund reason contains disallowed characters.");
    }
}

public sealed partial class ValidateCouponRequestValidator : AbstractValidator<ValidateCouponRequest>
{
    private static readonly Regex CouponRegex = CouponPattern();

    public ValidateCouponRequestValidator()
    {
        RuleFor(x => x.Code)
            .NotEmpty().WithMessage("Coupon code is required.")
            .Must(c => !CommonValidationRules.ContainsDangerousInput(c) && CouponRegex.IsMatch(c.Trim()))
            .WithMessage("Invalid coupon code format.");

        RuleFor(x => x.OrderSubtotalUsd)
            .GreaterThan(0m).WithMessage("Order subtotal must be greater than zero.");
    }

    [GeneratedRegex(@"^[A-Za-z0-9\-_]{3,32}$", RegexOptions.Compiled)]
    private static partial Regex CouponPattern();
}

public sealed class RedeemPointsRequestValidator : AbstractValidator<RedeemPointsRequest>
{
    public RedeemPointsRequestValidator()
    {
        RuleFor(x => x.BookingId)
            .GreaterThan(0).WithMessage("Valid BookingId is required.");

        RuleFor(x => x.PointsToUse)
            .InclusiveBetween(100, 1_000_000)
            .WithMessage("Points redemption must be between 100 and 1,000,000 points.");
    }
}

public sealed partial class CreateFlightRequestValidator : AbstractValidator<CreateFlightRequest>
{
    private static readonly Regex FlightNumRegex = FlightNumPattern();

    public CreateFlightRequestValidator()
    {
        RuleFor(x => x.FlightNumber)
            .NotEmpty().WithMessage("Flight number is required.")
            .Must(f => FlightNumRegex.IsMatch(f.Trim().ToUpperInvariant()))
            .WithMessage("Flight number must match airline format (e.g., AF101).");

        RuleFor(x => x.DepartureAirportId)
            .GreaterThan(0).WithMessage("Valid DepartureAirportId is required.");

        RuleFor(x => x.ArrivalAirportId)
            .GreaterThan(0).WithMessage("Valid ArrivalAirportId is required.")
            .NotEqual(x => x.DepartureAirportId)
            .WithMessage("Departure and arrival airports must be different.");

        RuleFor(x => x.DepartureTimeUtc)
            .GreaterThan(_ => DateTime.UtcNow.AddMinutes(30))
            .WithMessage("Departure time must be at least 30 minutes in the future (UTC).");

        RuleFor(x => x.ArrivalTimeUtc)
            .GreaterThan(x => x.DepartureTimeUtc)
            .WithMessage("Arrival time must be after departure time.");

        RuleFor(x => x.BasePriceUsd)
            .GreaterThan(0m).WithMessage("Base price must be greater than zero.")
            .LessThanOrEqualTo(50_000m).WithMessage("Base price exceeds maximum threshold.");

        RuleFor(x => x.EconomySeats).GreaterThanOrEqualTo(0);
        RuleFor(x => x.BusinessSeats).GreaterThanOrEqualTo(0);
        RuleFor(x => x.FirstClassSeats).GreaterThanOrEqualTo(0);

        RuleFor(x => x)
            .Must(x => x.EconomySeats + x.BusinessSeats + x.FirstClassSeats is >= 6 and <= 600)
            .WithName("TotalSeats")
            .WithMessage("Total flight seats must be between 6 and 600.");

        RuleFor(x => x.Status).IsInEnum();
    }

    [GeneratedRegex(@"^[A-Z0-9]{2,3}\d{1,5}$", RegexOptions.Compiled)]
    private static partial Regex FlightNumPattern();
}

public sealed partial class UpdateFlightRequestValidator : AbstractValidator<UpdateFlightRequest>
{
    private static readonly Regex FlightNumRegex = FlightNumPattern();

    public UpdateFlightRequestValidator()
    {
        RuleFor(x => x.FlightNumber)
            .NotEmpty().WithMessage("Flight number is required.")
            .Must(f => FlightNumRegex.IsMatch(f.Trim().ToUpperInvariant()))
            .WithMessage("Flight number must match airline format (e.g., AF101).");

        RuleFor(x => x.DepartureAirportId).GreaterThan(0);
        RuleFor(x => x.ArrivalAirportId).GreaterThan(0)
            .NotEqual(x => x.DepartureAirportId)
            .WithMessage("Departure and arrival airports must be different.");

        RuleFor(x => x.ArrivalTimeUtc)
            .GreaterThan(x => x.DepartureTimeUtc)
            .WithMessage("Arrival time must be after departure time.");

        RuleFor(x => x.BasePriceUsd)
            .GreaterThan(0m).LessThanOrEqualTo(50_000m);

        RuleFor(x => x.Status).IsInEnum();
    }

    [GeneratedRegex(@"^[A-Z0-9]{2,3}\d{1,5}$", RegexOptions.Compiled)]
    private static partial Regex FlightNumPattern();
}

public sealed partial class CreateAirportRequestValidator : AbstractValidator<CreateAirportRequest>
{
    private static readonly Regex IataRegex = IataPattern();
    private static readonly Regex PlaceRegex = PlacePattern();

    public CreateAirportRequestValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().Length(2, 100)
            .Must(n => !CommonValidationRules.ContainsDangerousInput(n))
            .WithMessage("Airport name contains invalid characters.");

        RuleFor(x => x.City)
            .NotEmpty().Length(2, 50)
            .Must(c => !CommonValidationRules.ContainsDangerousInput(c) && PlaceRegex.IsMatch(c.Trim()))
            .WithMessage("City may only contain letters, spaces, and hyphens.");

        RuleFor(x => x.Country)
            .NotEmpty().Length(2, 50)
            .Must(c => !CommonValidationRules.ContainsDangerousInput(c) && PlaceRegex.IsMatch(c.Trim()))
            .WithMessage("Country may only contain letters, spaces, and hyphens.");

        RuleFor(x => x.IataCode)
            .NotEmpty()
            .Must(i => IataRegex.IsMatch(i.Trim().ToUpperInvariant()))
            .WithMessage("IATA code must be exactly 3 letters.");

        RuleFor(x => x.Latitude).InclusiveBetween(-90.0, 90.0);
        RuleFor(x => x.Longitude).InclusiveBetween(-180.0, 180.0);
    }

    [GeneratedRegex(@"^[A-Z]{3}$", RegexOptions.Compiled)]
    private static partial Regex IataPattern();

    [GeneratedRegex(@"^[\p{L}\s\-']{2,50}$", RegexOptions.Compiled)]
    private static partial Regex PlacePattern();
}

public sealed partial class CreateCouponRequestValidator : AbstractValidator<CreateCouponRequest>
{
    private static readonly Regex CouponRegex = CouponPattern();

    public CreateCouponRequestValidator()
    {
        RuleFor(x => x.Code)
            .NotEmpty()
            .Must(c => !CommonValidationRules.ContainsDangerousInput(c) && CouponRegex.IsMatch(c.Trim()))
            .WithMessage("Coupon code must be 3-32 alphanumeric, hyphen, or underscore characters.");

        RuleFor(x => x.DiscountType).IsInEnum();

        RuleFor(x => x.DiscountValue)
            .GreaterThan(0m).WithMessage("Discount value must be greater than zero.");

        RuleFor(x => x.DiscountValue)
            .LessThanOrEqualTo(100m)
            .When(x => x.DiscountType == CouponDiscountType.Percentage)
            .WithMessage("Percentage discount cannot exceed 100%.");

        RuleFor(x => x.MinSpend).GreaterThanOrEqualTo(0m);

        RuleFor(x => x.MaxDiscountAmount)
            .Must(m => !m.HasValue || m.Value > 0m)
            .WithMessage("MaxDiscountAmount must be greater than zero when specified.");

        RuleFor(x => x.MaxUses).InclusiveBetween(1, 1_000_000);

        RuleFor(x => x.MaxUsesPerUser)
            .GreaterThanOrEqualTo(1)
            .LessThanOrEqualTo(x => x.MaxUses)
            .WithMessage("MaxUsesPerUser must be between 1 and MaxUses.");

        RuleFor(x => x.ValidUntilUtc)
            .GreaterThan(x => x.ValidFromUtc)
            .WithMessage("ValidUntilUtc must be after ValidFromUtc.");
    }

    [GeneratedRegex(@"^[A-Za-z0-9\-_]{3,32}$", RegexOptions.Compiled)]
    private static partial Regex CouponPattern();
}

public sealed class BlockUserRequestValidator : AbstractValidator<BlockUserRequest>
{
    public BlockUserRequestValidator()
    {
        RuleFor(x => x.Minutes)
            .InclusiveBetween(1, 525_600)
            .WithMessage("Block duration must be between 1 minute and 1 year.");

        RuleFor(x => x.Reason)
            .MaximumLength(300)
            .Must(r => !CommonValidationRules.ContainsDangerousInput(r))
            .WithMessage("Reason contains disallowed characters.");
    }
}

public sealed class UpdateUserRoleRequestValidator : AbstractValidator<UpdateUserRoleRequest>
{
    public UpdateUserRoleRequestValidator()
    {
        RuleFor(x => x.Role).IsInEnum();
    }
}