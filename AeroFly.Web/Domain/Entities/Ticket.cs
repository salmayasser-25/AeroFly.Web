using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using AeroFly.Web.Domain.Common;

namespace AeroFly.Web.Domain.Entities;

public class Ticket : BaseAuditableEntity
{
    [Key]
    public int TicketId { get; set; }

    [Required]
    public int BookingId { get; set; }

    [Required]
    public int PassengerId { get; set; }

    [Required]
    public DateTime IssueDateUtc { get; set; } = DateTime.UtcNow;

    [Required]
    [MaxLength(10)]
    public string SeatNum { get; set; } = null!;

    [Required]
    [MaxLength(128)]
    public string QrCode { get; set; } = Guid.NewGuid().ToString("N");

    [NotMapped]
    public string TicketNumber => $"AF{TicketId:D8}";

    public virtual Booking Booking { get; set; } = null!;
    public virtual Passenger Passenger { get; set; } = null!;
}
