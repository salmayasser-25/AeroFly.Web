using System.ComponentModel.DataAnnotations;
using AeroFly.Web.Domain.Common;
using AeroFly.Web.Domain.Enums;

namespace AeroFly.Web.Domain.Entities;

public class SeatClass : BaseAuditableEntity
{
    [Key]
    public int ClassId { get; set; }

    [Required]
    [MaxLength(30)]
    public string ClassName { get; set; } = null!;

    [Required]
    public decimal ClassMultiplier { get; set; }

    public virtual ICollection<FlightSeatClass> FlightSeatClasses { get; set; } = new List<FlightSeatClass>();
}

public class FlightSeatClass : BaseAuditableEntity
{
    [Required]
    public int FlightId { get; set; }

    [Required]
    public int ClassId { get; set; }

    [Required]
    public int AvailableSeats { get; set; }

    [Required]
    public decimal FinalPrice { get; set; }

    public virtual Flight Flight { get; set; } = null!;
    public virtual SeatClass SeatClass { get; set; } = null!;
    public virtual ICollection<Passenger> Passengers { get; set; } = new List<Passenger>();
}

public class FlightSeat : BaseAuditableEntity
{
    [Key]
    public int FlightSeatId { get; set; }

    [Required]
    public int FlightId { get; set; }

    [Required]
    public int ClassId { get; set; }

    [Required]
    [MaxLength(10)]
    public string SeatNumber { get; set; } = null!;

    public int RowNumber { get; set; }

    [Required]
    [MaxLength(2)]
    public string SeatLetter { get; set; } = null!;

    public bool IsWindow { get; set; }
    public bool IsAisle { get; set; }
    public bool IsExitRow { get; set; }

    [Required]
    public SeatStatus Status { get; set; } = SeatStatus.Available;

    public int? PassengerId { get; set; }
    public int? BookingId { get; set; }
    public DateTime? ReservedUntilUtc { get; set; }

    public virtual Flight Flight { get; set; } = null!;
    public virtual SeatClass SeatClass { get; set; } = null!;
    public virtual Passenger? Passenger { get; set; }
}
