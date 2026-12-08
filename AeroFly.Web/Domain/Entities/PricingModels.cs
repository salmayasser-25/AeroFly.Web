using System.ComponentModel.DataAnnotations;
using AeroFly.Web.Domain.Common;

namespace AeroFly.Web.Domain.Entities;

public class PriceRule : BaseAuditableEntity
{
    [Key]
    public int RuleId { get; set; }

    [Required]
    [MaxLength(50)]
    public string ConditionType { get; set; } = null!;

    [Required]
    public decimal Multiplier { get; set; }

    [Required]
    public DateTime StartDateUtc { get; set; }

    [Required]
    public DateTime EndDateUtc { get; set; }

    [MaxLength(100)]
    public string? ConditionValue { get; set; }

    public virtual ICollection<FlightRule> FlightRules { get; set; } = new List<FlightRule>();
}

public class FlightRule : BaseAuditableEntity
{
    public int FlightId { get; set; }
    public int RuleId { get; set; }

    public virtual Flight Flight { get; set; } = null!;
    public virtual PriceRule PriceRule { get; set; } = null!;
}
