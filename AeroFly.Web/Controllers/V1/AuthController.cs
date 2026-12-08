using System.Security.Claims;
using AeroFly.Web.Application.Common;
using AeroFly.Web.Application.DTOs.Auth;
using AeroFly.Web.Domain.Entities;
using AeroFly.Web.Domain.Enums;
using AeroFly.Web.Infrastructure.Data;
using AeroFly.Web.Infrastructure.Security;
using FluentValidation;
using Hangfire;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace AeroFly.Web.Controllers.V1;

[ApiController]
[Route("api/v1/auth")]
[Produces("application/json")]
public sealed class AuthController : ControllerBase
{
    private const int MaxLoginAttempts = 5;
    private const int LockoutMinutes = 15;
    private const int MaxOtpAttempts = 5;
    private const int OtpLockoutMinutes = 15;

    private readonly ApplicationDbContext _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITokenSecurityService _tokenSecurity;
    private readonly IJwtTokenService _jwtService;
    private readonly IBackgroundJobClient _jobs;
    private readonly IAuditService _auditService;
    private readonly IAntiforgery _antiforgery;
    private readonly IConfiguration _config;
    private readonly ILogger<AuthController> _logger;

    // Dummy BCrypt hash used when email is not found so timing stays uniform against enumeration
    private static readonly string DummyPasswordHash =
        "$2a$12$R9h/cIPz0gi.URNNX3kh2OPST9/PgBkqquzi.Ss7KIUgO2t0jWMUW";

    public AuthController(
        ApplicationDbContext db,
        IPasswordHasher passwordHasher,
        ITokenSecurityService tokenSecurity,
        IJwtTokenService jwtService,
        IBackgroundJobClient jobs,
        IAuditService auditService,
        IAntiforgery antiforgery,
        IConfiguration config,
        ILogger<AuthController> logger)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _tokenSecurity = tokenSecurity;
        _jwtService = jwtService;
        _jobs = jobs;
        _auditService = auditService;
        _antiforgery = antiforgery;
        _config = config;
        _logger = logger;
    }

    [HttpGet("csrf-token")]
    [AllowAnonymous]
    public IActionResult GetCsrfToken()
    {
        var tokens = _antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new { csrfToken = tokens.RequestToken });
    }

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register(
        [FromBody] RegisterRequest request,
        [FromServices] IValidator<RegisterRequest> validator,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var exists = await _db.Users.AnyAsync(u => u.Email == normalizedEmail, ct);
        if (exists)
        {
            _logger.LogInformation("Registration attempt for already registered email {MaskedEmail}",
                PiiMasker.MaskEmail(normalizedEmail));

            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Registration Conflict",
                Detail = "Unable to complete registration with the provided details."
            });
        }

        var rawConfirmToken = _tokenSecurity.GenerateOpaqueToken();
        var confirmTokenHash = _tokenSecurity.ComputeSha256Hex(rawConfirmToken);
        var nowUtc = DateTime.UtcNow;

        var user = new User
        {
            FName = request.FirstName.Trim(),
            LName = request.LastName.Trim(),
            Email = normalizedEmail,
            PasswordHash = _passwordHasher.Hash(request.Password),
            PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim(),
            DateOfBirth = request.DateOfBirth,
            PreferredCurrency = request.PreferredCurrency.ToUpperInvariant(),
            Role = UserRole.Customer,
            EmailConfirmed = false,
            EmailConfirmTokenHash = confirmTokenHash,
            EmailConfirmTokenExpiryUtc = nowUtc.AddHours(24),
            OtpVerified = false,
            CreatedAtUtc = nowUtc
        };

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        _db.Users.Add(user);
        await _db.SaveChangesAsync(ct);

        _db.RewardAccounts.Add(new RewardAccount
        {
            UserId = user.UserId,
            PointsBalance = 0
        });
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var frontendBaseUrl = _config["App:FrontendBaseUrl"]?.TrimEnd('/') ?? "https://app.aerofly.com";
        var confirmLink = $"{frontendBaseUrl}/confirm-email?email={Uri.EscapeDataString(user.Email)}&token={Uri.EscapeDataString(rawConfirmToken)}";

        _jobs.Enqueue<IEmailService>(svc =>
            svc.SendConfirmationEmailAsync(user.Email, user.FullName, confirmLink));

        await _auditService.LogAsync(
            user.UserId, user.Email, "USER_REGISTERED", nameof(User), user.UserId.ToString(),
            new { role = user.Role.ToString() }, GetClientIp(), GetUserAgent(), ct);

        return StatusCode(StatusCodes.Status201Created, new MessageResponse(
            "Registration successful. Please verify your email using the link sent to your inbox.",
            DateTime.UtcNow));
    }

    [HttpPost("confirm-email")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ConfirmEmail(
        [FromBody] ConfirmEmailRequest request,
        [FromServices] IValidator<ConfirmEmailRequest> validator,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);
        var nowUtc = DateTime.UtcNow;

        if (user == null ||
            user.EmailConfirmed ||
            user.EmailConfirmTokenHash == null ||
            !user.EmailConfirmTokenExpiryUtc.HasValue ||
            user.EmailConfirmTokenExpiryUtc.Value <= nowUtc ||
            !_tokenSecurity.FixedTimeEqualsHex(request.Token, user.EmailConfirmTokenHash))
        {
            _logger.LogWarning("Invalid or expired email confirmation attempt for {MaskedEmail}",
                PiiMasker.MaskEmail(normalizedEmail));

            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid Verification Link",
                Detail = "The confirmation link is invalid or has expired."
            });
        }

        // Single-use token invalidation + issue 6-digit OTP
        var rawOtp = _tokenSecurity.GenerateSixDigitOtp();
        user.EmailConfirmed = true;
        user.EmailConfirmTokenHash = null;
        user.EmailConfirmTokenExpiryUtc = null;
        user.OtpCodeHash = _tokenSecurity.ComputeSha256Hex(rawOtp);
        user.OtpExpiryUtc = nowUtc.AddMinutes(10);
        user.OtpVerified = false;
        user.OtpFailedAttempts = 0;

        await _db.SaveChangesAsync(ct);

        _jobs.Enqueue<IEmailService>(svc =>
            svc.SendOtpEmailAsync(user.Email, user.FullName, rawOtp));

        await _auditService.LogAsync(
            user.UserId, user.Email, "EMAIL_CONFIRMED", nameof(User), user.UserId.ToString(),
            null, GetClientIp(), GetUserAgent(), ct);

        return Ok(new MessageResponse(
            "Email confirmed. A 6-digit verification code has been sent to your email.",
            DateTime.UtcNow));
    }

    [HttpPost("validate-otp")]
    [AllowAnonymous]
    [EnableRateLimiting("otp")]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status423Locked)]
    public async Task<IActionResult> ValidateOtp(
        [FromBody] ValidateOtpRequest request,
        [FromServices] IValidator<ValidateOtpRequest> validator,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);
        var nowUtc = DateTime.UtcNow;

        if (user == null)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Verification Failed",
                Detail = "Invalid or expired verification code."
            });
        }

        if (user.IsOtpLockedOut)
        {
            return StatusCode(StatusCodes.Status423Locked, new ProblemDetails
            {
                Status = StatusCodes.Status423Locked,
                Title = "OTP Verification Temporarily Locked",
                Detail = "Too many invalid verification attempts. Please request a new code later."
            });
        }

        if (user.OtpCodeHash == null ||
            !user.OtpExpiryUtc.HasValue ||
            user.OtpExpiryUtc.Value <= nowUtc ||
            !_tokenSecurity.FixedTimeEqualsHex(request.OtpCode.Trim(), user.OtpCodeHash))
        {
            user.RecordFailedOtpAttempt(MaxOtpAttempts, OtpLockoutMinutes);
            await _db.SaveChangesAsync(ct);

            _logger.LogWarning("Failed OTP attempt ({Count}/{Max}) for {MaskedEmail}",
                user.OtpFailedAttempts, MaxOtpAttempts, PiiMasker.MaskEmail(normalizedEmail));

            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Verification Failed",
                Detail = "Invalid or expired verification code."
            });
        }

        user.OtpVerified = true;
        user.ResetOtpState();
        await _db.SaveChangesAsync(ct);

        await _auditService.LogAsync(
            user.UserId, user.Email, "OTP_VERIFIED", nameof(User), user.UserId.ToString(),
            null, GetClientIp(), GetUserAgent(), ct);

        return Ok(new MessageResponse("Verification successful. You may now sign in.", DateTime.UtcNow));
    }

    [HttpPost("resend-otp")]
    [AllowAnonymous]
    [EnableRateLimiting("otp")]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> ResendOtp(
        [FromBody] ResendOtpRequest request,
        [FromServices] IValidator<ResendOtpRequest> validator,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);
        var nowUtc = DateTime.UtcNow;

        if (user != null && user.EmailConfirmed && !user.IsLockedOut && !user.IsOtpLockedOut)
        {
            var rawOtp = _tokenSecurity.GenerateSixDigitOtp();
            user.OtpCodeHash = _tokenSecurity.ComputeSha256Hex(rawOtp);
            user.OtpExpiryUtc = nowUtc.AddMinutes(10);
            user.OtpFailedAttempts = 0;
            await _db.SaveChangesAsync(ct);

            _jobs.Enqueue<IEmailService>(svc =>
                svc.SendOtpEmailAsync(user.Email, user.FullName, rawOtp));
        }

        // Generic response prevents account enumeration
        return Ok(new MessageResponse(
            "If an eligible account exists for this email, a verification code has been sent.",
            DateTime.UtcNow));
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status423Locked)]
    public async Task<IActionResult> Login(
        [FromBody] LoginRequest request,
        [FromServices] IValidator<LoginRequest> validator,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _db.Users
            .Include(u => u.Admin)
            .FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);

        if (user == null)
        {
            // Constant-time mitigation against timing-based user enumeration
            _passwordHasher.Verify(request.Password, DummyPasswordHash);
            return Unauthorized(GenericInvalidCredentials());
        }

        if (user.IsLockedOut)
        {
            _logger.LogWarning("Locked account login attempt for {MaskedEmail}", PiiMasker.MaskEmail(normalizedEmail));
            return StatusCode(StatusCodes.Status423Locked, new ProblemDetails
            {
                Status = StatusCodes.Status423Locked,
                Title = "Account Locked",
                Detail = "Your account is temporarily locked due to multiple failed sign-in attempts. Please try again later."
            });
        }

        if (!_passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            user.RecordFailedLoginAttempt(MaxLoginAttempts, LockoutMinutes);
            await _db.SaveChangesAsync(ct);

            _logger.LogWarning("Failed login attempt ({Count}/{Max}) for {MaskedEmail}",
                user.AccessFailedCount, MaxLoginAttempts, PiiMasker.MaskEmail(normalizedEmail));

            await _auditService.LogAsync(
                user.UserId, user.Email, "LOGIN_FAILED", nameof(User), user.UserId.ToString(),
                new { failedCount = user.AccessFailedCount }, GetClientIp(), GetUserAgent(), ct);

            // Do NOT reveal remaining attempts or email validity
            return Unauthorized(GenericInvalidCredentials());
        }

        if (!user.EmailConfirmed || !user.OtpVerified)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Account Verification Incomplete",
                Detail = "Please complete email and verification code confirmation before signing in."
            });
        }

        var nowUtc = DateTime.UtcNow;
        user.ResetLockout();
        user.LastLoginAtUtc = nowUtc;

        var userDto = new AuthUserDto(
            user.UserId, user.FName, user.LName, user.Email,
            user.Role.ToString(), user.PreferredCurrency,
            user.EmailConfirmed, user.OtpVerified);

        if (request.ClientMode == AuthClientMode.Cookie)
        {
            await _db.SaveChangesAsync(ct);
            await SignInWithCookieAsync(user, request.RememberMe);
            var csrf = _antiforgery.GetAndStoreTokens(HttpContext).RequestToken;

            await _auditService.LogAsync(
                user.UserId, user.Email, "LOGIN_SUCCESS_COOKIE", nameof(User), user.UserId.ToString(),
                null, GetClientIp(), GetUserAgent(), ct);

            return Ok(new AuthResponse("Cookie", null, null, null, null, csrf, userDto));
        }

        // JWT + Refresh Token Flow
        var (accessToken, accessExpUtc) = _jwtService.GenerateAccessToken(user);
        var rawRefreshToken = _jwtService.GenerateRefreshToken();
        var refreshExpUtc = nowUtc.AddDays(request.RememberMe ? 30 : 7);

        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.UserId,
            TokenHash = _tokenSecurity.ComputeSha256Hex(rawRefreshToken),
            FamilyId = Guid.NewGuid().ToString("N"),
            ExpiresAtUtc = refreshExpUtc,
            CreatedByIp = GetClientIp(),
            CreatedAtUtc = nowUtc
        });
        await _db.SaveChangesAsync(ct);

        await _auditService.LogAsync(
            user.UserId, user.Email, "LOGIN_SUCCESS_JWT", nameof(User), user.UserId.ToString(),
            null, GetClientIp(), GetUserAgent(), ct);

        return Ok(new AuthResponse("Jwt", accessToken, accessExpUtc, rawRefreshToken, refreshExpUtc, null, userDto));
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Refresh(
        [FromBody] RefreshTokenRequest request,
        [FromServices] IValidator<RefreshTokenRequest> validator,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var tokenHash = _tokenSecurity.ComputeSha256Hex(request.RefreshToken);
        var existing = await _db.RefreshTokens
            .Include(rt => rt.User)
            .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash, ct);

        if (existing == null)
        {
            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Invalid Token",
                Detail = "Refresh token is invalid or expired."
            });
        }

        var nowUtc = DateTime.UtcNow;

        // Reuse detection: if a previously revoked token is presented again, revoke the entire token family
        if (existing.IsRevoked)
        {
            var familyTokens = await _db.RefreshTokens
                .Where(rt => rt.FamilyId == existing.FamilyId && rt.RevokedAtUtc == null)
                .ToListAsync(ct);

            foreach (var ft in familyTokens)
            {
                ft.RevokedAtUtc = nowUtc;
                ft.RevokedByIp = GetClientIp();
                ft.RevokedReason = "Refresh token reuse detected";
            }
            await _db.SaveChangesAsync(ct);

            await _auditService.LogAsync(
                existing.UserId, existing.User.Email, "REFRESH_TOKEN_REUSE_DETECTED",
                nameof(RefreshToken), existing.FamilyId, null, GetClientIp(), GetUserAgent(), ct);

            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Session Revoked",
                Detail = "Refresh token is invalid or expired."
            });
        }

        if (existing.IsExpired || existing.User.IsLockedOut)
        {
            existing.RevokedAtUtc = nowUtc;
            existing.RevokedByIp = GetClientIp();
            existing.RevokedReason = "Expired or locked";
            await _db.SaveChangesAsync(ct);

            return Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Session Expired",
                Detail = "Refresh token is invalid or expired."
            });
        }

        var newRawRefresh = _jwtService.GenerateRefreshToken();
        var newRefreshHash = _tokenSecurity.ComputeSha256Hex(newRawRefresh);
        var newRefreshExpUtc = nowUtc.AddDays(7);

        existing.RevokedAtUtc = nowUtc;
        existing.RevokedByIp = GetClientIp();
        existing.RevokedReason = "Rotated";
        existing.ReplacedByTokenHash = newRefreshHash;

        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = existing.UserId,
            TokenHash = newRefreshHash,
            FamilyId = existing.FamilyId,
            ExpiresAtUtc = newRefreshExpUtc,
            CreatedByIp = GetClientIp(),
            CreatedAtUtc = nowUtc
        });

        var (accessToken, accessExpUtc) = _jwtService.GenerateAccessToken(existing.User);
        await _db.SaveChangesAsync(ct);

        var userDto = new AuthUserDto(
            existing.User.UserId, existing.User.FName, existing.User.LName, existing.User.Email,
            existing.User.Role.ToString(), existing.User.PreferredCurrency,
            existing.User.EmailConfirmed, existing.User.OtpVerified);

        return Ok(new AuthResponse("Jwt", accessToken, accessExpUtc, newRawRefresh, newRefreshExpUtc, null, userDto));
    }

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting("otp")]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> ForgotPassword(
        [FromBody] ForgotPasswordRequest request,
        [FromServices] IValidator<ForgotPasswordRequest> validator,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);
        var nowUtc = DateTime.UtcNow;

        if (user != null && user.EmailConfirmed)
        {
            var rawToken = _tokenSecurity.GenerateOpaqueToken();
            user.ResetPasswordTokenHash = _tokenSecurity.ComputeSha256Hex(rawToken);
            user.ResetPasswordTokenExpiryUtc = nowUtc.AddHours(1);
            await _db.SaveChangesAsync(ct);

            var frontendBaseUrl = _config["App:FrontendBaseUrl"]?.TrimEnd('/') ?? "https://app.aerofly.com";
            var resetLink = $"{frontendBaseUrl}/reset-password?email={Uri.EscapeDataString(user.Email)}&token={Uri.EscapeDataString(rawToken)}";

            _jobs.Enqueue<IEmailService>(svc =>
                svc.SendResetPasswordEmailAsync(user.Email, user.FullName, resetLink));

            await _auditService.LogAsync(
                user.UserId, user.Email, "PASSWORD_RESET_REQUESTED", nameof(User), user.UserId.ToString(),
                null, GetClientIp(), GetUserAgent(), ct);
        }

        return Ok(new MessageResponse(
            "If this email is registered and verified, a password reset link has been sent.",
            DateTime.UtcNow));
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword(
        [FromBody] ResetPasswordRequest request,
        [FromServices] IValidator<ResetPasswordRequest> validator,
        CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(request, ct);
        if (!validation.IsValid)
            return ValidationProblem(validation);

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);
        var nowUtc = DateTime.UtcNow;

        if (user == null ||
            user.ResetPasswordTokenHash == null ||
            !user.ResetPasswordTokenExpiryUtc.HasValue ||
            user.ResetPasswordTokenExpiryUtc.Value <= nowUtc ||
            !_tokenSecurity.FixedTimeEqualsHex(request.Token, user.ResetPasswordTokenHash))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Password Reset Failed",
                Detail = "The reset link is invalid or has expired."
            });
        }

        user.PasswordHash = _passwordHasher.Hash(request.NewPassword);
        user.ResetSecurityTokens();
        user.ResetLockout();

        // Revoke all active refresh tokens upon password reset
        var activeTokens = await _db.RefreshTokens
            .Where(rt => rt.UserId == user.UserId && rt.RevokedAtUtc == null)
            .ToListAsync(ct);

        foreach (var rt in activeTokens)
        {
            rt.RevokedAtUtc = nowUtc;
            rt.RevokedByIp = GetClientIp();
            rt.RevokedReason = "Password reset";
        }

        await _db.SaveChangesAsync(ct);

        await _auditService.LogAsync(
            user.UserId, user.Email, "PASSWORD_RESET_COMPLETED", nameof(User), user.UserId.ToString(),
            null, GetClientIp(), GetUserAgent(), ct);

        return Ok(new MessageResponse("Password has been reset successfully. You may now sign in.", DateTime.UtcNow));
    }

    [HttpPost("logout")]
    [Authorize]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Logout([FromBody] LogoutRequest? request, CancellationToken ct)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!string.IsNullOrWhiteSpace(request?.RefreshToken) && int.TryParse(userIdClaim, out var userId))
        {
            var tokenHash = _tokenSecurity.ComputeSha256Hex(request.RefreshToken);
            var token = await _db.RefreshTokens
                .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash && rt.UserId == userId, ct);

            if (token != null && !token.IsRevoked)
            {
                token.RevokedAtUtc = DateTime.UtcNow;
                token.RevokedByIp = GetClientIp();
                token.RevokedReason = "User logout";
                await _db.SaveChangesAsync(ct);
            }
        }

        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        return Ok(new MessageResponse("Signed out successfully.", DateTime.UtcNow));
    }

    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(AuthUserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Me(CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Unauthorized();

        var user = await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.UserId == userId, ct);

        if (user == null)
            return Unauthorized();

        return Ok(new AuthUserDto(
            user.UserId, user.FName, user.LName, user.Email,
            user.Role.ToString(), user.PreferredCurrency,
            user.EmailConfirmed, user.OtpVerified));
    }

    private async Task SignInWithCookieAsync(User user, bool rememberMe)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.GivenName, user.FName),
            new(ClaimTypes.Surname, user.LName),
            new(ClaimTypes.Role, user.Role.ToString()),
            new("email_verified", user.EmailConfirmed ? "true" : "false")
        };

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var principal = new ClaimsPrincipal(identity);

        var authProps = new AuthenticationProperties
        {
            IsPersistent = rememberMe,
            ExpiresUtc = rememberMe
                ? DateTimeOffset.UtcNow.AddDays(30)
                : DateTimeOffset.UtcNow.AddHours(8)
        };

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            authProps);
    }

    private ProblemDetails GenericInvalidCredentials() => new()
    {
        Status = StatusCodes.Status401Unauthorized,
        Title = "Authentication Failed",
        Detail = "Invalid credentials."
    };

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

    private string? GetClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString();
    private string? GetUserAgent() => Request.Headers.UserAgent.FirstOrDefault();
}
