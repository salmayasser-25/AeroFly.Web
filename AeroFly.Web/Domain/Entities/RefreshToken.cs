using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using AeroFly.Web.Domain.Common;

namespace AeroFly.Web.Domain.Entities;

public class RefreshToken : BaseAuditableEntity
{
    [Key]
    public int RefreshTokenId { get; set; }

    [Required]
    public int UserId { get; set; }

    [Required]
    [MaxLength(128)]
    public string TokenHash { get; set; } = null!;

    [Required]
    [MaxLength(64)]
    public string FamilyId { get; set; } = null!;

    [Required]
    public DateTime ExpiresAtUtc { get; set; }

    public DateTime? RevokedAtUtc { get; set; }

    [MaxLength(128)]
    public string? ReplacedByTokenHash { get; set; }

    [MaxLength(45)]
    public string? CreatedByIp { get; set; }

    [MaxLength(45)]
    public string? RevokedByIp { get; set; }

    [MaxLength(200)]
    public string? RevokedReason { get; set; }

    [NotMapped]
    public bool IsExpired => DateTime.UtcNow >= ExpiresAtUtc;

    [NotMapped]
    public bool IsRevoked => RevokedAtUtc.HasValue;

    [NotMapped]
    public bool IsActive => !IsRevoked && !IsExpired && !IsDeleted;

    public virtual User User { get; set; } = null!;
}
