using System.Text.RegularExpressions;
using AeroFly.Web.Application.Common;
using FluentValidation;

namespace AeroFly.Web.Application.Validators;

public static partial class CommonValidationRules
{
    private static readonly HashSet<string> CommonPasswords = new(StringComparer.OrdinalIgnoreCase)
    {
        "Password123!", "Password@123", "Qwerty123!", "Admin@123", "Admin123!",
        "Welcome123!", "Letmein123!", "12345678Aa!", "Passw0rd!", "Aerofly123!"
    };

    private static readonly Regex NameSafeRegex = NamePattern();
    private static readonly Regex PhoneE164Regex = PhonePattern();
    private static readonly Regex OtpRegex = OtpPattern();
    private static readonly Regex TokenFormatRegex = TokenPattern();
    private static readonly Regex DangerousPatternRegex = DangerousInputPattern();

    public static bool ContainsDangerousInput(string? input)
    {
        if (string.IsNullOrEmpty(input)) return false;
        return DangerousPatternRegex.IsMatch(input);
    }

    public static IRuleBuilderOptions<T, string> ValidPersonName<T>(this IRuleBuilder<T, string> ruleBuilder, string fieldLabel)
    {
        return ruleBuilder
            .NotEmpty().WithMessage($"{fieldLabel} is required.")
            .Length(2, 50).WithMessage($"{fieldLabel} must be between 2 and 50 characters.")
            .Must(v => !ContainsDangerousInput(v)).WithMessage($"{fieldLabel} contains invalid characters.")
            .Must(v => NameSafeRegex.IsMatch(v.Trim())).WithMessage($"{fieldLabel} may only contain letters, spaces, hyphens, or apostrophes (no digits).");
    }

    public static IRuleBuilderOptions<T, string> ValidEmailWithMx<T>(
        this IRuleBuilder<T, string> ruleBuilder,
        IEmailDomainValidator domainValidator)
    {
        return ruleBuilder
            .NotEmpty().WithMessage("Email is required.")
            .MaximumLength(254).WithMessage("Email must not exceed 254 characters.")
            .EmailAddress().WithMessage("Invalid email format.")
            .Must(v => !ContainsDangerousInput(v)).WithMessage("Invalid email characters.")
            .MustAsync(async (email, ct) => await domainValidator.HasValidMxRecordAsync(email, ct))
            .WithMessage("Email domain cannot receive mail or is not permitted.");
    }

    public static IRuleBuilderOptions<T, string> StrongPassword<T>(this IRuleBuilder<T, string> ruleBuilder)
    {
        return ruleBuilder
            .NotEmpty().WithMessage("Password is required.")
            .MinimumLength(8).WithMessage("Password must be at least 8 characters long.")
            .MaximumLength(128).WithMessage("Password must not exceed 128 characters.")
            .Matches("[A-Z]").WithMessage("Password must contain at least one uppercase letter.")
            .Matches("[a-z]").WithMessage("Password must contain at least one lowercase letter.")
            .Matches("[0-9]").WithMessage("Password must contain at least one digit.")
            .Matches("[^a-zA-Z0-9]").WithMessage("Password must contain at least one special character.")
            .Must(p => !CommonPasswords.Contains(p)).WithMessage("Password is too common. Please choose a stronger password.");
    }

    public static IRuleBuilderOptions<T, string?> ValidE164Phone<T>(this IRuleBuilder<T, string?> ruleBuilder)
    {
        return ruleBuilder
            .Must(p => string.IsNullOrWhiteSpace(p) || PhoneE164Regex.IsMatch(p.Trim()))
            .WithMessage("Phone number must be in valid international E.164 format (e.g. +12025550123).");
    }

    public static IRuleBuilderOptions<T, DateOnly> ValidAdultDateOfBirth<T>(this IRuleBuilder<T, DateOnly> ruleBuilder)
    {
        return ruleBuilder
            .Must(dob => dob <= DateOnly.FromDateTime(DateTime.UtcNow))
            .WithMessage("Date of birth cannot be in the future.")
            .Must(dob =>
            {
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                var age = today.Year - dob.Year;
                if (dob > today.AddYears(-age)) age--;
                return age >= 18 && age <= 120;
            })
            .WithMessage("Account holder must be at least 18 years old.");
    }

    public static IRuleBuilderOptions<T, string> ValidOtpCode<T>(this IRuleBuilder<T, string> ruleBuilder)
    {
        return ruleBuilder
            .NotEmpty().WithMessage("OTP code is required.")
            .Must(o => OtpRegex.IsMatch(o?.Trim() ?? string.Empty))
            .WithMessage("OTP must be exactly 6 numeric digits.");
    }

    public static IRuleBuilderOptions<T, string> ValidOpaqueToken<T>(this IRuleBuilder<T, string> ruleBuilder)
    {
        return ruleBuilder
            .NotEmpty().WithMessage("Verification token is required.")
            .Length(20, 256).WithMessage("Invalid token format.")
            .Must(t => TokenFormatRegex.IsMatch(t))
            .WithMessage("Invalid token format.");
    }

    [GeneratedRegex(@"^[\p{L}][\p{L}\s'\-]{1,49}$", RegexOptions.Compiled)]
    private static partial Regex NamePattern();

    [GeneratedRegex(@"^\+[1-9]\d{6,14}$", RegexOptions.Compiled)]
    private static partial Regex PhonePattern();

    [GeneratedRegex(@"^\d{6}$", RegexOptions.Compiled)]
    private static partial Regex OtpPattern();

    [GeneratedRegex(@"^[A-Za-z0-9\-_]+$", RegexOptions.Compiled)]
    private static partial Regex TokenPattern();

    [GeneratedRegex(@"(<script|</script|javascript:|onerror\s*=|onload\s*=|--\s|/\*|\*/|;\s*(drop|delete|insert|update|alter|exec)\b|\bunion\s+select\b)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex DangerousInputPattern();
}
