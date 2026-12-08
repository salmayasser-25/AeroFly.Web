using AeroFly.Web.Application.Common;
using AeroFly.Web.Application.DTOs.Auth;
using FluentValidation;

namespace AeroFly.Web.Application.Validators;

public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    private static readonly HashSet<string> SupportedCurrencies = new(StringComparer.OrdinalIgnoreCase)
    {
        "USD", "EUR", "GBP", "AED", "EGP"
    };

    public RegisterRequestValidator(IEmailDomainValidator domainValidator)
    {
        RuleFor(x => x.FirstName).ValidPersonName("First name");
        RuleFor(x => x.LastName).ValidPersonName("Last name");
        RuleFor(x => x.Email).ValidEmailWithMx(domainValidator);
        RuleFor(x => x.Password).StrongPassword();
        RuleFor(x => x.ConfirmPassword)
            .NotEmpty().WithMessage("Confirm password is required.")
            .Equal(x => x.Password).WithMessage("Passwords do not match.");
        RuleFor(x => x.PhoneNumber).ValidE164Phone();
        RuleFor(x => x.DateOfBirth).ValidAdultDateOfBirth();
        RuleFor(x => x.PreferredCurrency)
            .NotEmpty()
            .Length(3)
            .Must(c => SupportedCurrencies.Contains(c))
            .WithMessage("Unsupported currency code.");
    }
}

public sealed class ConfirmEmailRequestValidator : AbstractValidator<ConfirmEmailRequest>
{
    public ConfirmEmailRequestValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty().MaximumLength(254).EmailAddress();
        RuleFor(x => x.Token).ValidOpaqueToken();
    }
}

public sealed class ValidateOtpRequestValidator : AbstractValidator<ValidateOtpRequest>
{
    public ValidateOtpRequestValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty().MaximumLength(254).EmailAddress();
        RuleFor(x => x.OtpCode).ValidOtpCode();
    }
}

public sealed class ResendOtpRequestValidator : AbstractValidator<ResendOtpRequest>
{
    public ResendOtpRequestValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty().MaximumLength(254).EmailAddress();
    }
}

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Email is required.")
            .MaximumLength(254)
            .EmailAddress().WithMessage("Invalid email format.");
        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("Password is required.")
            .MaximumLength(128);
        RuleFor(x => x.ClientMode)
            .IsInEnum().WithMessage("Invalid client authentication mode.");
    }
}

public sealed class RefreshTokenRequestValidator : AbstractValidator<RefreshTokenRequest>
{
    public RefreshTokenRequestValidator()
    {
        RuleFor(x => x.RefreshToken)
            .NotEmpty().WithMessage("Refresh token is required.")
            .Length(32, 256);
    }
}

public sealed class ForgotPasswordRequestValidator : AbstractValidator<ForgotPasswordRequest>
{
    public ForgotPasswordRequestValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty().MaximumLength(254).EmailAddress();
    }
}

public sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty().MaximumLength(254).EmailAddress();
        RuleFor(x => x.Token).ValidOpaqueToken();
        RuleFor(x => x.NewPassword).StrongPassword();
        RuleFor(x => x.ConfirmNewPassword)
            .NotEmpty()
            .Equal(x => x.NewPassword).WithMessage("Passwords do not match.");
    }
}
