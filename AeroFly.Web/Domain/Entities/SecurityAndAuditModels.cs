using System.ComponentModel.DataAnnotations;

namespace AeroFly.Web.Domain.Entities;

public class AuditLog
{
    [Key]
    public long AuditLogId { get; set; }

    public int? ActorUserId { get; set; }

    [MaxLength(150)]
    public string? MaskedActorEmail { get; set; }

    [Required]
    [MaxLength(60)]
    public string Action { get; set; } = null!;

    [Required]
    [MaxLength(60)]
    public string EntityName { get; set; } = null!;

    [MaxLength(64)]
    public string? EntityId { get; set; }

    public string? DetailsJson { get; set; }

    [MaxLength(45)]
    public string? IpAddress { get; set; }

    [MaxLength(256)]
    public string? UserAgent { get; set; }

    [Required]
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
}

public class PaymentIdempotencyRecord
{
    [Key]
    public long Id { get; set; }

    [Required]
    [MaxLength(128)]
    public string IdempotencyKey { get; set; } = null!;

    [Required]
    public int UserId { get; set; }

    [Required]
    public int BookingId { get; set; }

    [Required]
    [MaxLength(64)]
    public string RequestHash { get; set; } = null!;

    public int ResponseStatusCode { get; set; }

    [Required]
    public string ResponseBodyJson { get; set; } = null!;

    [Required]
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    [Required]
    public DateTime ExpiresAtUtc { get; set; }
}

public class ProcessedWebhookEvent
{
    [Key]
    public long Id { get; set; }

    [Required]
    [MaxLength(128)]
    public string StripeEventId { get; set; } = null!;

    [Required]
    [MaxLength(80)]
    public string EventType { get; set; } = null!;

    [Required]
    public DateTime ProcessedAtUtc { get; set; } = DateTime.UtcNow;

    [Required]
    [MaxLength(30)]
    public string ProcessingStatus { get; set; } = "Processed";
}

public class CurrencyRate
{
    [Key]
    [MaxLength(3)]
    public string CurrencyCode { get; set; } = null!;

    [Required]
    public decimal RateFromUsd { get; set; }

    [Required]
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
