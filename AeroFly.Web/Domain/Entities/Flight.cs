using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using AeroFly.Web.Domain.Common;
using AeroFly.Web.Domain.Enums;

namespace AeroFly.Web.Domain.Entities;

public class Flight : BaseAuditableEntity
{
    [Key]
    public int FlightId { get; set; }

    [Required]
    [MaxLength(10)]
    public string FlightNum { get; set; } = null!;

    [Required]
    public DateTime DepartureTimeUtc { get; set; }

    [Required]
    public DateTime ArrivalTimeUtc { get; set; }

    [Required]
    public decimal BasePrice { get; set; }

    [Required]
    [MaxLength(3)]
    public string BaseCurrency { get; set; } = "USD";

    [Required]
    public FlightStatus Status { get; set; } = FlightStatus.Scheduled;

    [Required]
    public int DepartureAirportId { get; set; }

    [Required]
    public int ArrivalAirportId { get; set; }

    [Required]
    public int AvailableSeats { get; set; }

    [NotMapped]
    public TimeSpan Duration => ArrivalTimeUtc - DepartureTimeUtc;

    public virtual Airport DepartureAirport { get; set; } = null!;
    public virtual Airport ArrivalAirport { get; set; } = null!;
    public virtual ICollection<FlightSeatClass> FlightSeatClasses { get; set; } = new List<FlightSeatClass>();
    public virtual ICollection<FlightSeat> FlightSeats { get; set; } = new List<FlightSeat>();
    public virtual ICollection<FlightRule> FlightRules { get; set; } = new List<FlightRule>();
}
