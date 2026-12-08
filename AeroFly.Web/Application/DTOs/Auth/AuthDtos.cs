using System.Text.Json.Serialization;

namespace AeroFly.Web.Application.DTOs.Auth;

public enum AuthClientMode
{
    Jwt = 1,
    Cookie = 2
}

public sealed record RegisterRequest(
    string FirstName,
    string LastName,
    string Email,
    string Password,
    string ConfirmPassword,
    string? PhoneNumber,
    DateOnly DateOfBirth,
    string PreferredCurrency = "USD"
);

public sealed record ConfirmEmailRequest(
    string Email,
    string Token
);

public sealed record ValidateOtpRequest(
    string Email,
    string OtpCode
);

public sealed record ResendOtpRequest(
    string Email
);

public sealed record LoginRequest(
    string Email,
    string Password,
    bool RememberMe = false,
    AuthClientMode ClientMode = AuthClientMode.Jwt
);

public sealed record RefreshTokenRequest(
    string RefreshToken
);

public sealed record ForgotPasswordRequest(
    string Email
);

public sealed record ResetPasswordRequest(
    string Email,
    string Token,
    string NewPassword,
    string ConfirmNewPassword
);

public sealed record LogoutRequest(
    string? RefreshToken = null
);

public sealed record AuthUserDto(
    int UserId,
    string FirstName,
    string LastName,
    string Email,
    string Role,
    string PreferredCurrency,
    bool EmailConfirmed,
    bool OtpVerified
);

public sealed record AuthResponse(
    string AuthMode,
    string? AccessToken,
    DateTime? AccessTokenExpiresAtUtc,
    string? RefreshToken,
    DateTime? RefreshTokenExpiresAtUtc,
    string? CsrfToken,
    AuthUserDto User
);

public sealed record MessageResponse(
    string Message,
    DateTime TimestampUtc
);
