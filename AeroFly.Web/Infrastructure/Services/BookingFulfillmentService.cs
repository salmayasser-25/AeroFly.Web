using AeroFly.Web.Application.Common;
using AeroFly.Web.Domain.Entities;
using AeroFly.Web.Domain.Enums;
using AeroFly.Web.Infrastructure.Data;
using AeroFly.Web.Infrastructure.Security;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace AeroFly.Web.Infrastructure.Services;

public sealed class BookingFulfillmentService : IBookingFulfillmentService
{
    private readonly ApplicationDbContext _db;
    private readonly IBackgroundJobClient _jobs;
    private readonly ILogger<BookingFulfillmentService> _logger;

    public BookingFulfillmentService(
        ApplicationDbContext db,
        IBackgroundJobClient jobs,
        ILogger<BookingFulfillmentService> logger)
    {
        _db = db;
        _jobs = jobs;
        _logger = logger;
    }

    public async Task FulfillPaidBookingAsync(int bookingId, string paymentIntentId)
    {
        var booking = await _db.Bookings
            .Include(b => b.User)
            .Include(b => b.Flight).ThenInclude(f => f.DepartureAirport)
            .Include(b => b.Flight).ThenInclude(f => f.ArrivalAirport)
            .Include(b => b.Payment)
            .Include(b => b.Passengers).ThenInclude(p => p.FlightSeat)
            .Include(b => b.Passengers).ThenInclude(p => p.FlightSeatClass).ThenInclude(fsc => fsc.SeatClass)
            .Include(b => b.Tickets)
            .FirstOrDefaultAsync(b => b.BookingId == bookingId);

        if (booking == null)
        {
            _logger.LogWarning("Fulfillment skipped: Booking {BookingId} not found.", bookingId);
            return;
        }

        var nowUtc = DateTime.UtcNow;

        // 1. Generate Tickets idempotently (preserve chosen FlightSeat.SeatNumber)
        var newTickets = new List<Ticket>();
        foreach (var passenger in booking.Passengers)
        {
            var alreadyHasTicket = booking.Tickets.Any(t => t.PassengerId == passenger.PassengerId);
            if (!alreadyHasTicket)
            {
                var seatNumber = passenger.FlightSeat?.SeatNumber ?? $"AUTO-{passenger.PassengerId}";
                newTickets.Add(new Ticket
                {
                    BookingId = booking.BookingId,
                    PassengerId = passenger.PassengerId,
                    IssueDateUtc = nowUtc,
                    SeatNum = seatNumber,
                    QrCode = $"{booking.PNR}:{passenger.PassengerId}:{Guid.NewGuid():N}"
                });
            }
        }

        if (newTickets.Count > 0)
        {
            _db.Tickets.AddRange(newTickets);
        }

        // 2. Credit Reward Points idempotently (check if points were already awarded for this booking)
        var pointsAlreadyAwarded = await _db.PointsTransactions
            .AnyAsync(pt => pt.BookingId == booking.BookingId && pt.Type == PointsTransactionType.Earned);

        if (!pointsAlreadyAwarded && booking.TotalPrice > 0)
        {
            var usdEquivalent = booking.ExchangeRateSnapshot > 0
                ? booking.TotalPrice / booking.ExchangeRateSnapshot
                : booking.TotalPrice;
            var pointsEarned = (int)Math.Floor(usdEquivalent);

            if (pointsEarned > 0)
            {
                var reward = await _db.RewardAccounts.FirstOrDefaultAsync(r => r.UserId == booking.UserId);
                if (reward == null)
                {
                    reward = new RewardAccount { UserId = booking.UserId, PointsBalance = 0 };
                    _db.RewardAccounts.Add(reward);
                    await _db.SaveChangesAsync();
                }

                reward.PointsBalance += pointsEarned;
                _db.PointsTransactions.Add(new PointsTransaction
                {
                    AccountId = reward.AccountId,
                    Points = pointsEarned,
                    Type = PointsTransactionType.Earned,
                    DateUtc = nowUtc,
                    BookingId = booking.BookingId,
                    Description = $"Earned {pointsEarned} points for booking {booking.PNR}"
                });
            }
        }

        await _db.SaveChangesAsync();

        // 3. Queue confirmation + payment receipt emails via Hangfire
        var primaryClass = booking.Passengers.FirstOrDefault()?.FlightSeatClass?.SeatClass?.ClassName ?? "Economy";
        var confirmationModel = new BookingConfirmationEmailModel(
            booking.BookingId,
            booking.PNR,
            booking.Flight.FlightNum,
            $"{booking.Flight.DepartureAirport.City} ({booking.Flight.DepartureAirport.IataCode}) -> {booking.Flight.ArrivalAirport.City} ({booking.Flight.ArrivalAirport.IataCode})",
            booking.Flight.DepartureTimeUtc,
            booking.Flight.ArrivalTimeUtc,
            primaryClass,
            booking.TotalPrice,
            booking.Currency,
            booking.Passengers.Select(p => (
                p.FullName,
                PiiMasker.MaskPassport(p.PassportNumber),
                p.FlightSeat?.SeatNumber ?? "Assigned"
            )).ToList());

        _jobs.Enqueue<IEmailService>(svc =>
            svc.SendBookingConfirmationEmailAsync(booking.User.Email, booking.User.FullName, confirmationModel));

        if (booking.Payment != null)
        {
            var receiptModel = new PaymentReceiptEmailModel(
                booking.BookingId,
                booking.PNR,
                paymentIntentId,
                booking.Payment.Amount,
                booking.Payment.Currency,
                booking.Payment.PayMethod.ToString(),
                booking.Payment.PayDateUtc);

            _jobs.Enqueue<IEmailService>(svc =>
                svc.SendPaymentReceiptEmailAsync(booking.User.Email, booking.User.FullName, receiptModel));
        }
    }
}
