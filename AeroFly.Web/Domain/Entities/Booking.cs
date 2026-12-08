using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using AeroFly.Web.Domain.Common;
using AeroFly.Web.Domain.Enums;

namespace AeroFly.Web.Domain.Entities;

public class Booking : BaseAuditableEntity
{
    [Key]
    public int BookingId { get; set; }

    [Required]
    public int UserId { get; set; }

    [Required]
    public int FlightId { get; set; }

    [Required]
    public DateTime BookingDateUtc { get; set; } = DateTime.UtcNow;

    [Required]
    public BookingStatus Status { get; set; } = BookingStatus.Pending;

    [Required]
    public decimal SubtotalPrice { get; set; }

    public decimal CouponDiscountAmount { get; set; } = 0m;
    public decimal PointsDiscountAmount { get; set; } = 0m;

    [Required]
    public decimal TotalPrice { get; set; }

    [Required]
    [MaxLength(3)]
    public string Currency { get; set; } = "USD";

    public decimal ExchangeRateSnapshot { get; set; } = 1.0m;

    public bool DiscountApplied { get; set; } = false;
    public int PointsUsed { get; set; } = 0;

    public int? CouponId { get; set; }

    public DateTime? ConfirmedAtUtc { get; set; }
    public DateTime? CancelledAtUtc { get; set; }

    [NotMapped]
    public string PNR => $"AF{BookingId:D6}";

    public virtual User User { get; set; } = null!;
    public virtual Flight Flight { get; set; } = null!;
    public virtual Coupon? Coupon { get; set; }
    public virtual Payment? Payment { get; set; }
    public virtual ICollection<Refund> Refunds { get; set; } = new List<Refund>();
    public virtual ICollection<Ticket> Tickets { get; set; } = new List<Ticket>();
    public virtual ICollection<Passenger> Passengers { get; set; } = new List<Passenger>();

    public static bool IsValidTransition(BookingStatus current, BookingStatus next)
    {
        return (current, next) switch
        {
            (BookingStatus.Pending, BookingStatus.Confirmed) => true,
            (BookingStatus.Pending, BookingStatus.Cancelled) => true,
            (BookingStatus.Confirmed, BookingStatus.Completed) => true,
            (BookingStatus.Confirmed, BookingStatus.Cancelled) => true,
            (BookingStatus.Confirmed, BookingStatus.Refunded) => true,
            (BookingStatus.Cancelled, BookingStatus.Refunded) => true,
            _ => false
        };
    }
}
