using System.ComponentModel.DataAnnotations;
using AeroFly.Web.Domain.Common;

namespace AeroFly.Web.Domain.Entities;

public class Airport : BaseAuditableEntity
{
    [Key]
    public int AirportId { get; set; }

    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = null!;

    [Required]
    [MaxLength(50)]
    public string City { get; set; } = null!;

    [Required]
    [MaxLength(50)]
    public string Country { get; set; } = null!;

    public double Latitude { get; set; }
    public double Longitude { get; set; }

    [Required]
    [MaxLength(3)]
    public string IataCode { get; set; } = null!;

    public virtual ICollection<Flight> DepartureFlights { get; set; } = new List<Flight>();
    public virtual ICollection<Flight> ArrivalFlights { get; set; } = new List<Flight>();
}
