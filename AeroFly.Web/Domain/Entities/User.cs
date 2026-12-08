using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using AeroFly.Web.Domain.Common;
using AeroFly.Web.Domain.Enums;

namespace AeroFly.Web.Domain.Entities;

public class User : BaseAuditableEntity
{
    [Key]
    public int UserId { get; set; }

    [Required]
    [MaxLength(50)]
    public string FName { get; set; } = null!;

    [Required]
    [MaxLength(50)]
    public string LName { get; set; } = null!;

    [Required]
    [MaxLength(254)]
    public string Email { get; set; } = null!;

    [Required]
    [MaxLength(255)]
    public string PasswordHash { get; set; } = null!;

    [MaxLength(20)]
    public string? PhoneNumber { get; set; }

    public DateOnly? DateOfBirth { get; set; }

    [Required]
    [MaxLength(3)]
    public string PreferredCurrency { get; set; } = "USD";

    [Required]
    public UserRole Role { get; set; } = UserRole.Customer;

    // Email Confirmation (Token stored as SHA-256 hash, single-use, UTC)
    public bool EmailConfirmed { get; set; } = false;
    [MaxLength(128)]
    public string? EmailConfirmTokenHash { get; set; }
    public DateTime? EmailConfirmTokenExpiryUtc { get; set; }

    // OTP Verification (OTP stored as SHA-256 hash, attempt cap + lockout, UTC)
    [MaxLength(128)]
    public string? OtpCodeHash { get; set; }
    public DateTime? OtpExpiryUtc { get; set; }
    public bool OtpVerified { get; set; } = false;
    public int OtpFailedAttempts { get; set; } = 0;
    public DateTime? OtpLockoutEndUtc { get; set; }

    // Password Reset (Token stored as SHA-256 hash, single-use, UTC)
    [MaxLength(128)]
    public string? ResetPasswordTokenHash { get; set; }
    public DateTime? ResetPasswordTokenExpiryUtc { get; set; }

    // Account Lockout & Telemetry (UTC)
    public int AccessFailedCount { get; set; } = 0;
    public DateTime? LockoutEndUtc { get; set; }
    public DateTime? LastLoginAtUtc { get; set; }

    [NotMapped]
    public string FullName => $"{FName} {LName}";

    [NotMapped]
    public bool IsLockedOut => LockoutEndUtc.HasValue && LockoutEndUtc.Value > DateTime.UtcNow;

    [NotMapped]
    public bool IsOtpLockedOut => OtpLockoutEndUtc.HasValue && OtpLockoutEndUtc.Value > DateTime.UtcNow;

    // Navigation Properties
    public virtual Admin? Admin { get; set; }
    public virtual RewardAccount? RewardAccount { get; set; }
    public virtual ICollection<Booking> Bookings { get; set; } = new List<Booking>();
    public virtual ICollection<SavedTraveler> SavedTravelers { get; set; } = new List<SavedTraveler>();
    public virtual ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
    public virtual ICollection<CouponUsage> CouponUsages { get; set; } = new List<CouponUsage>();

    public void ResetLockout()
    {
        AccessFailedCount = 0;
        LockoutEndUtc = null;
    }

    public void RecordFailedLoginAttempt(int maxAttempts = 5, int lockoutMinutes = 15)
    {
        AccessFailedCount++;
        if (AccessFailedCount >= maxAttempts)
        {
            LockoutEndUtc = DateTime.UtcNow.AddMinutes(lockoutMinutes);
        }
    }

    public void RecordFailedOtpAttempt(int maxAttempts = 5, int lockoutMinutes = 15)
    {
        OtpFailedAttempts++;
        if (OtpFailedAttempts >= maxAttempts)
        {
            OtpLockoutEndUtc = DateTime.UtcNow.AddMinutes(lockoutMinutes);
            OtpCodeHash = null;
            OtpExpiryUtc = null;
        }
    }

    public void ResetOtpState()
    {
        OtpCodeHash = null;
        OtpExpiryUtc = null;
        OtpFailedAttempts = 0;
        OtpLockoutEndUtc = null;
    }

    public void ResetSecurityTokens()
    {
        ResetOtpState();
        OtpVerified = false;
        ResetPasswordTokenHash = null;
        ResetPasswordTokenExpiryUtc = null;
    }
}
