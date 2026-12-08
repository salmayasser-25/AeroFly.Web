using System.ComponentModel.DataAnnotations;
using AeroFly.Web.Domain.Common;
using AeroFly.Web.Domain.Enums;

namespace AeroFly.Web.Domain.Entities;

public class Payment : BaseAuditableEntity
{
    [Key]
    public int PayId { get; set; }

    [Required]
    public int BookingId { get; set; }

    [Required]
    public decimal Amount { get; set; }

    [Required]
    [MaxLength(3)]
    public string Currency { get; set; } = "USD";

    [Required]
    public PaymentMethod PayMethod { get; set; } = PaymentMethod.CreditCard;

    [Required]
    public PaymentStatus PayStatus { get; set; } = PaymentStatus.Pending;

    [Required]
    public DateTime PayDateUtc { get; set; } = DateTime.UtcNow;

    [Required]
    [MaxLength(100)]
    public string TransactionRef { get; set; } = Guid.NewGuid().ToString("N");

    [MaxLength(100)]
    public string? StripePaymentIntentId { get; set; }

    [MaxLength(128)]
    public string? IdempotencyKey { get; set; }

    public virtual Booking Booking { get; set; } = null!;
    public virtual ICollection<Refund> Refunds { get; set; } = new List<Refund>();
}

public class Refund : BaseAuditableEntity
{
    [Key]
    public int RefundId { get; set; }

    [Required]
    public int BookingId { get; set; }

    [Required]
    public int PaymentId { get; set; }

    [Required]
    public int RequestedByUserId { get; set; }

    [Required]
    public decimal Amount { get; set; }

    [Required]
    [MaxLength(3)]
    public string Currency { get; set; } = "USD";

    [Required]
    [MaxLength(300)]
    public string Reason { get; set; } = null!;

    [Required]
    public RefundStatus Status { get; set; } = RefundStatus.Requested;

    [MaxLength(100)]
    public string? StripeRefundId { get; set; }

    [Required]
    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? ProcessedAtUtc { get; set; }

    [MaxLength(500)]
    public string? FailureReason { get; set; }

    public virtual Booking Booking { get; set; } = null!;
    public virtual Payment Payment { get; set; } = null!;
}
