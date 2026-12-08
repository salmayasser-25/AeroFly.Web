using System.ComponentModel.DataAnnotations;
using AeroFly.Web.Domain.Common;
using AeroFly.Web.Domain.Enums;

namespace AeroFly.Web.Domain.Entities;

public class Coupon : BaseAuditableEntity
{
    [Key]
    public int CouponId { get; set; }

    [Required]
    [MaxLength(32)]
    public string Code { get; set; } = null!;

    [Required]
    public CouponDiscountType DiscountType { get; set; }

    [Required]
    public decimal DiscountValue { get; set; }

    public decimal MinSpend { get; set; } = 0m;
    public decimal? MaxDiscountAmount { get; set; }

    public int MaxUses { get; set; } = 100;
    public int CurrentUses { get; set; } = 0;
    public int MaxUsesPerUser { get; set; } = 1;

    [Required]
    public DateTime ValidFromUtc { get; set; }

    [Required]
    public DateTime ValidUntilUtc { get; set; }

    public bool IsActive { get; set; } = true;

    public virtual ICollection<CouponUsage> Usages { get; set; } = new List<CouponUsage>();
}

public class CouponUsage : BaseAuditableEntity
{
    [Key]
    public int CouponUsageId { get; set; }

    [Required]
    public int CouponId { get; set; }

    [Required]
    public int UserId { get; set; }

    [Required]
    public int BookingId { get; set; }

    [Required]
    public DateTime UsedAtUtc { get; set; } = DateTime.UtcNow;

    public virtual Coupon Coupon { get; set; } = null!;
    public virtual User User { get; set; } = null!;
    public virtual Booking Booking { get; set; } = null!;
}
