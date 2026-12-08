using System.ComponentModel.DataAnnotations;
using AeroFly.Web.Domain.Common;

namespace AeroFly.Web.Domain.Entities;

public class SavedTraveler : BaseAuditableEntity
{
    [Key]
    public int SavedTravelerId { get; set; }

    [Required]
    public int UserId { get; set; }

    [Required]
    [MaxLength(100)]
    public string FullName { get; set; } = null!;

    [Required]
    [MaxLength(20)]
    public string PassportNumber { get; set; } = null!;

    [Required]
    public DateOnly DateOfBirth { get; set; }

    [MaxLength(20)]
    public string? PhoneNumber { get; set; }

    [MaxLength(60)]
    public string? Nationality { get; set; }

    public bool IsDefault { get; set; } = false;

    public virtual User User { get; set; } = null!;
}
