using System.ComponentModel.DataAnnotations;
using AeroFly.Web.Domain.Common;

namespace AeroFly.Web.Domain.Entities;

public class Admin : BaseAuditableEntity
{
    [Key]
    public int AdminId { get; set; }

    [Required]
    public int UserId { get; set; }

    [Required]
    [MaxLength(30)]
    public string AdminLevel { get; set; } = "Admin";

    [MaxLength(200)]
    public string Permissions { get; set; } = "Read,Write";

    public virtual User User { get; set; } = null!;
}
