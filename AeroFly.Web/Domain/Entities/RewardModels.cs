using System.ComponentModel.DataAnnotations;
using AeroFly.Web.Domain.Common;
using AeroFly.Web.Domain.Enums;

namespace AeroFly.Web.Domain.Entities;

public class RewardAccount : BaseAuditableEntity
{
    [Key]
    public int AccountId { get; set; }

    [Required]
    public int PointsBalance { get; set; } = 0;

    [Required]
    public int UserId { get; set; }

    public virtual User User { get; set; } = null!;
    public virtual ICollection<PointsTransaction> Transactions { get; set; } = new List<PointsTransaction>();
}

public class PointsTransaction : BaseAuditableEntity
{
    [Key]
    public int TransId { get; set; }

    [Required]
    public int AccountId { get; set; }

    [Required]
    public int Points { get; set; }

    [Required]
    public PointsTransactionType Type { get; set; }

    [Required]
    public DateTime DateUtc { get; set; } = DateTime.UtcNow;

    [MaxLength(250)]
    public string? Description { get; set; }

    public int? BookingId { get; set; }

    public virtual RewardAccount RewardAccount { get; set; } = null!;
}
