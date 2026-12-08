using System.ComponentModel.DataAnnotations;
using AeroFly.Web.Domain.Common;

namespace AeroFly.Web.Domain.Entities;

public class Passenger : BaseAuditableEntity
{
    [Key]
    public int PassengerId { get; set; }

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

    [Required]
    public int BookingId { get; set; }

    [Required]
    public int FlightId { get; set; }

    [Required]
    public int ClassId { get; set; }

    public int? FlightSeatId { get; set; }

    public virtual Booking Booking { get; set; } = null!;
    public virtual FlightSeatClass FlightSeatClass { get; set; } = null!;
    public virtual FlightSeat? FlightSeat { get; set; }
    public virtual Ticket? Ticket { get; set; }
}
