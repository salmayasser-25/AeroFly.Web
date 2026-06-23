//using AeroFly.Web.Data;
//using AeroFly.Web.Models;
//using AeroFly.Web.Services;
//using AeroFly.Web.ViewModels;
//using Microsoft.AspNetCore.Authorization;
//using Microsoft.AspNetCore.Mvc;
//using Microsoft.EntityFrameworkCore;
//using Rotativa.AspNetCore;
//using System.Security.Claims;
//using Microsoft.Extensions.Configuration;

//namespace AeroFly.Web.Areas.User.Controllers;

//[Area("User")]
//[Authorize]
//public class BookingController : Controller
//{
//    private readonly ApplicationDbContext _context;
//    private readonly IEmailService _emailService;
//    private readonly IStripeService _stripeService;
//    public BookingController(ApplicationDbContext context, IEmailService emailService, IStripeService stripeService)
//    {
//        _context = context;
//        _emailService = emailService;
//        _stripeService = stripeService;
//    }

//    // ================================================================
//    // 1. CREATE - Step 1: Select Flight & Enter Passenger Details
//    // ================================================================
//    [HttpGet]
//    public async Task<IActionResult> Create(int flightId, int classId, int passengers)
//    {
//        var flight = await _context.Flights
//            .Include(f => f.DepartureAirport)
//            .Include(f => f.ArrivalAirport)
//            .Include(f => f.FlightSeatClasses)
//                .ThenInclude(fsc => fsc.SeatClass)
//            .FirstOrDefaultAsync(f => f.FlightId == flightId);

//        if (flight == null)
//        {
//            TempData["Error"] = "Flight not found!";
//            return RedirectToAction("Index", "Home");
//        }

//        var seatClass = flight.FlightSeatClasses
//            .FirstOrDefault(fsc => fsc.ClassId == classId);

//        if (seatClass == null || seatClass.AvailableSeats < passengers)
//        {
//            TempData["Error"] = "Not enough seats available!";
//            return RedirectToAction("Details", "Home", new { id = flightId, passengers });
//        }

//        var model = new BookingCreateVM
//        {
//            FlightId = flightId,
//            ClassId = classId,
//            PassengerCount = passengers,
//            FlightNumber = flight.FlightNum,
//            Route = $"{flight.DepartureAirport.City} ({flight.DepartureAirport.IataCode}) → {flight.ArrivalAirport.City} ({flight.ArrivalAirport.IataCode})",
//            DepartureTime = flight.DepartureTime,
//            ArrivalTime = flight.ArrivalTime,
//            PricePerPassenger = seatClass.FinalPrice,
//            SeatClassName = seatClass.SeatClass.ClassName,
//            Passengers = Enumerable.Range(0, passengers)
//                .Select(i => new PassengerDetailsVM())
//                .ToList()
//        };

//        return View(model);
//    }

//    // ================================================================
//    // 2. CREATE - Step 2: Review & Confirm
//    // ================================================================
//    [HttpPost]
//    [ValidateAntiForgeryToken]
//    public async Task<IActionResult> Create(BookingCreateVM model)
//    {
//        if (!ModelState.IsValid)
//        {
//            // Reload flight details
//            var flight = await _context.Flights
//                .Include(f => f.DepartureAirport)
//                .Include(f => f.ArrivalAirport)
//                .Include(f => f.FlightSeatClasses)
//                    .ThenInclude(fsc => fsc.SeatClass)
//                .FirstOrDefaultAsync(f => f.FlightId == model.FlightId);

//            if (flight != null)
//            {
//                var seatClass = flight.FlightSeatClasses
//                    .FirstOrDefault(fsc => fsc.ClassId == model.ClassId);

//                model.FlightNumber = flight.FlightNum;
//                model.Route = $"{flight.DepartureAirport.City} ({flight.DepartureAirport.IataCode}) → {flight.ArrivalAirport.City} ({flight.ArrivalAirport.IataCode})";
//                model.DepartureTime = flight.DepartureTime;
//                model.ArrivalTime = flight.ArrivalTime;
//                model.PricePerPassenger = seatClass?.FinalPrice ?? 0;
//                model.SeatClassName = seatClass?.SeatClass.ClassName ?? "Economy";
//            }

//            return View(model);
//        }

//        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

//        var flightEntity = await _context.Flights
//            .Include(f => f.FlightSeatClasses)
//            .FirstOrDefaultAsync(f => f.FlightId == model.FlightId);

//        if (flightEntity == null)
//        {
//            TempData["Error"] = "Flight not found!";
//            return RedirectToAction("Index", "Home");
//        }

//        var seatClassEntity = flightEntity.FlightSeatClasses
//            .FirstOrDefault(fsc => fsc.ClassId == model.ClassId);

//        if (seatClassEntity == null || seatClassEntity.AvailableSeats < model.PassengerCount)
//        {
//            TempData["Error"] = "Not enough seats available!";
//            return RedirectToAction("Details", "Home", new { id = model.FlightId, passengers = model.PassengerCount });
//        }

//        // Create Booking
//        var booking = new Booking
//        {
//            UserId = userId,
//            FlightId = model.FlightId,
//            BookingDate = DateTime.Now,
//            Status = "Pending",
//            TotalPrice = (seatClassEntity.FinalPrice * model.PassengerCount),
//            DiscountApplied = false,
//            PointsUsed = 0
//        };

//        _context.Bookings.Add(booking);
//        await _context.SaveChangesAsync();

//        // Create Passengers
//        var passengers = new List<Passenger>();
//        foreach (var p in model.Passengers)
//        {
//            passengers.Add(new Passenger
//            {
//                FullName = p.FullName,
//                PassportNumber = p.PassportNumber,
//                Age = p.Age,
//                BookingId = booking.BookingId,
//                FlightId = model.FlightId,
//                ClassId = model.ClassId
//            });
//        }

//        _context.Passengers.AddRange(passengers);
//        await _context.SaveChangesAsync();

//        // Update available seats
//        seatClassEntity.AvailableSeats -= model.PassengerCount;
//        flightEntity.AvailableSeats -= model.PassengerCount;
//        await _context.SaveChangesAsync();

//        // Create Payment (pending)
//        var payment = new Payment
//        {
//            BookingId = booking.BookingId,
//            Amount = booking.TotalPrice,
//            PayMethod = "Pending",
//            PayStatus = "Pending",
//            PayDate = DateTime.Now,
//            TransactionRef = Guid.NewGuid().ToString()
//        };

//        _context.Payments.Add(payment);
//        await _context.SaveChangesAsync();

//        // Redirect to Payment
//        return RedirectToAction("Payment", new { bookingId = booking.BookingId });
//    }

//    // ================================================================
//    // 3. PAYMENT - Step 3: Payment
//    // ================================================================
//    [HttpGet]
//    public async Task<IActionResult> Payment(int bookingId)
//    {
//        var booking = await _context.Bookings
//            .Include(b => b.Flight)
//            .Include(b => b.Passengers)
//            .Include(b => b.Payment)
//            .FirstOrDefaultAsync(b => b.BookingId == bookingId);

//        if (booking == null)
//        {
//            TempData["Error"] = "Booking not found!";
//            return RedirectToAction("Index", "Home");
//        }

//        // ✅ Create Stripe Payment Intent
//        var paymentIntent = await _stripeService.CreatePaymentIntentAsync(booking.TotalPrice);

//        var model = new PaymentVM
//        {
//            BookingId = bookingId,
//            Amount = booking.TotalPrice,
//            StripeClientSecret = paymentIntent.ClientSecret,
//            StripePublishableKey = _config["Stripe:PublishableKey"]
//        };

//        ViewBag.Booking = booking;
//        return View(model);
//    }

//    // ================================================================
//    // 4. PAYMENT - Process Payment
//    // ================================================================
//    [HttpPost]
//    [ValidateAntiForgeryToken]
//    public async Task<IActionResult> Payment(PaymentVM model)
//    {
//        if (!ModelState.IsValid)
//        {
//            var booking = await _context.Bookings
//                .Include(b => b.Flight)
//                .Include(b => b.Passengers)
//                .FirstOrDefaultAsync(b => b.BookingId == model.BookingId);

//            ViewBag.Booking = booking;
//            return View(model);
//        }

//        var payment = await _context.Payments
//            .FirstOrDefaultAsync(p => p.BookingId == model.BookingId);

//        if (payment == null)
//        {
//            TempData["Error"] = "Payment not found!";
//            return RedirectToAction("Index", "Home");
//        }

//        // Simulate payment processing
//        var isSuccess = ProcessPayment(model);

//        if (isSuccess)
//        {
//            payment.PayStatus = "Completed";
//            payment.PayMethod = model.PaymentMethod;
//            payment.PayDate = DateTime.Now;
//            payment.TransactionRef = Guid.NewGuid().ToString();

//            var booking = await _context.Bookings
//                .Include(b => b.User)
//                .Include(b => b.Flight)
//                    .ThenInclude(f => f.DepartureAirport)
//                .Include(b => b.Flight)
//                    .ThenInclude(f => f.ArrivalAirport)
//                .Include(b => b.Passengers)
//                .FirstOrDefaultAsync(b => b.BookingId == model.BookingId);

//            if (booking != null)
//            {
//                booking.Status = "Confirmed";
//            }

//            await _context.SaveChangesAsync();

//            // Create tickets for each passenger (with duplicate check)
//            var passengers = await _context.Passengers
//                .Where(p => p.BookingId == model.BookingId)
//                .ToListAsync();

//            var tickets = new List<Ticket>();
//            int seatCounter = 1;

//            foreach (var passenger in passengers)
//            {
//                // ✅ التحقق من وجود تذكرة لنفس المسافر
//                var existingTicket = await _context.Tickets
//                    .FirstOrDefaultAsync(t => t.PassengerId == passenger.PassengerId);

//                if (existingTicket == null)
//                {
//                    tickets.Add(new Ticket
//                    {
//                        BookingId = model.BookingId,
//                        PassengerId = passenger.PassengerId,
//                        IssueDate = DateTime.Now,
//                        SeatNum = $"{seatCounter:D2}{GetRandomLetter()}",
//                        QrCode = Guid.NewGuid().ToString()
//                    });
//                    seatCounter++;
//                }
//                // لو التذكرة موجودة، نتخطى (مش هنضيف تاني)
//            }

//            if (tickets.Any())
//            {
//                _context.Tickets.AddRange(tickets);
//                await _context.SaveChangesAsync();
//            }


//            // ================================================================
//            // 🔥 Send Booking Confirmation Email
//            // ================================================================
//            if (booking != null)
//            {
//                var confirmationModel = new BookingConfirmationVM
//                {
//                    BookingId = booking.BookingId,
//                    FlightNumber = booking.Flight.FlightNum,
//                    Route = $"{booking.Flight.DepartureAirport.City} ({booking.Flight.DepartureAirport.IataCode}) → {booking.Flight.ArrivalAirport.City} ({booking.Flight.ArrivalAirport.IataCode})",
//                    DepartureTime = booking.Flight.DepartureTime,
//                    ArrivalTime = booking.Flight.ArrivalTime,
//                    DepartureCity = booking.Flight.DepartureAirport.City,
//                    DepartureIata = booking.Flight.DepartureAirport.IataCode,
//                    ArrivalCity = booking.Flight.ArrivalAirport.City,
//                    ArrivalIata = booking.Flight.ArrivalAirport.IataCode,
//                    PassengerCount = booking.Passengers.Count,
//                    TotalPrice = booking.TotalPrice,
//                    SeatClass = "Economy",
//                    Status = booking.Status,
//                    BookingDate = booking.BookingDate,
//                    Passengers = booking.Passengers.Select(p => new PassengerDetailsVM
//                    {
//                        FullName = p.FullName,
//                        PassportNumber = p.PassportNumber,
//                        Age = p.Age
//                    }).ToList()
//                };

//                await _emailService.SendBookingConfirmationEmailAsync(
//                    booking.User.Email,
//                    $"{booking.User.FName} {booking.User.LName}",
//                    confirmationModel
//                );
//            }

//            // Add reward points
//            await AddRewardPoints(int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), payment.Amount);

//            TempData["Success"] = "Payment successful! Your booking has been confirmed. ✈️";
//            return RedirectToAction("Confirmation", new { bookingId = model.BookingId });
//        }
//        else
//        {
//            payment.PayStatus = "Failed";
//            await _context.SaveChangesAsync();

//            TempData["Error"] = "Payment failed! Please try again.";
//            return RedirectToAction("Payment", new { bookingId = model.BookingId });
//        }
//    }

//    //PaymentSuccess action
//    [HttpGet]
//    public async Task<IActionResult> PaymentSuccess(string paymentIntentId, int bookingId)
//    {
//        // Verify payment with Stripe
//        var paymentIntent = await _stripeService.GetPaymentIntentAsync(paymentIntentId);

//        if (paymentIntent.Status != "succeeded")
//        {
//            TempData["Error"] = "Payment was not successful. Please try again.";
//            return RedirectToAction("Payment", new { bookingId });
//        }

//        // Update booking status
//        var booking = await _context.Bookings
//            .Include(b => b.Payment)
//            .Include(b => b.User)
//            .Include(b => b.Flight)
//            .Include(b => b.Passengers)
//            .FirstOrDefaultAsync(b => b.BookingId == bookingId);

//        if (booking != null)
//        {
//            booking.Status = "Confirmed";

//            // Update payment
//            if (booking.Payment != null)
//            {
//                booking.Payment.PayStatus = "Completed";
//                booking.Payment.PayMethod = "CreditCard";
//                booking.Payment.PayDate = DateTime.Now;
//                booking.Payment.TransactionRef = paymentIntentId;
//            }

//            await _context.SaveChangesAsync();

//            // Create tickets
//            await CreateTicketsAsync(bookingId);

//            // Send confirmation email
//            await SendConfirmationEmailAsync(booking);

//            // Add reward points
//            await AddRewardPoints(booking.UserId, booking.TotalPrice);
//        }

//        TempData["Success"] = "Payment successful! Your booking has been confirmed. ✈️";
//        return RedirectToAction("Confirmation", new { bookingId });
//    }

//    // ================================================================
//    // 5. CONFIRMATION - Booking Confirmation
//    // ================================================================
//    [HttpGet]
//    public async Task<IActionResult> Confirmation(int bookingId)
//    {
//        var booking = await _context.Bookings
//            .Include(b => b.User)
//            .Include(b => b.Flight)
//                .ThenInclude(f => f.DepartureAirport)
//            .Include(b => b.Flight)
//                .ThenInclude(f => f.ArrivalAirport)
//            .Include(b => b.Passengers)
//            .Include(b => b.Payment)
//            .FirstOrDefaultAsync(b => b.BookingId == bookingId);

//        if (booking == null)
//        {
//            TempData["Error"] = "Booking not found!";
//            return RedirectToAction("Index", "Home");
//        }

//        var model = new BookingConfirmationVM
//        {
//            BookingId = booking.BookingId,
//            FlightNumber = booking.Flight.FlightNum,
//            Route = $"{booking.Flight.DepartureAirport.City} ({booking.Flight.DepartureAirport.IataCode}) → {booking.Flight.ArrivalAirport.City} ({booking.Flight.ArrivalAirport.IataCode})",
//            DepartureTime = booking.Flight.DepartureTime,
//            ArrivalTime = booking.Flight.ArrivalTime,
//            DepartureCity = booking.Flight.DepartureAirport.City,
//            DepartureIata = booking.Flight.DepartureAirport.IataCode,
//            ArrivalCity = booking.Flight.ArrivalAirport.City,
//            ArrivalIata = booking.Flight.ArrivalAirport.IataCode,
//            PassengerCount = booking.Passengers.Count,
//            TotalPrice = booking.TotalPrice,
//            SeatClass = "Economy",
//            Status = booking.Status,
//            BookingDate = booking.BookingDate,
//            Passengers = booking.Passengers.Select(p => new PassengerDetailsVM
//            {
//                FullName = p.FullName,
//                PassportNumber = p.PassportNumber,
//                Age = p.Age
//            }).ToList()
//        };

//        return View(model);
//    }

//    // ================================================================
//    // 6. MY BOOKINGS - User's booking history
//    // ================================================================
//    [HttpGet]
//    public async Task<IActionResult> MyBookings()
//    {
//        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

//        var bookings = await _context.Bookings
//            .Include(b => b.User)
//            .Include(b => b.Flight)
//                .ThenInclude(f => f.DepartureAirport)
//            .Include(b => b.Flight)
//                .ThenInclude(f => f.ArrivalAirport)
//            .Include(b => b.Passengers)
//            .Include(b => b.Payment)
//            .Where(b => b.UserId == userId)
//            .OrderByDescending(b => b.BookingDate)
//            .Select(b => new BookingListVM
//            {
//                BookingId = b.BookingId,
//                PassengerName = b.User.FName + " " + b.User.LName,
//                Email = b.User.Email,
//                FlightNumber = b.Flight.FlightNum,
//                DepartureIata = b.Flight.DepartureAirport.IataCode,
//                ArrivalIata = b.Flight.ArrivalAirport.IataCode,
//                DepartureTime = b.Flight.DepartureTime,
//                BookingDate = b.BookingDate,
//                PassengerCount = b.Passengers.Count,
//                TotalPrice = b.TotalPrice,
//                Status = b.Status,
//                PaymentStatus = b.Payment != null ? b.Payment.PayStatus : "Not Paid",
//                PointsUsed = b.PointsUsed,
//                DiscountApplied = b.DiscountApplied
//            })
//            .ToListAsync();

//        return View(bookings);
//    }

//    // ================================================================
//    // 7. CANCEL - Cancel booking
//    // ================================================================
//    [HttpPost]
//    [ValidateAntiForgeryToken]
//    public async Task<IActionResult> Cancel(int id)
//    {
//        var booking = await _context.Bookings
//            .Include(b => b.Payment)
//            .Include(b => b.Tickets)
//            .Include(b => b.Passengers)
//            .Include(b => b.User)
//                .ThenInclude(u => u.RewardAccount)
//            .Include(b => b.Flight)
//            .FirstOrDefaultAsync(b => b.BookingId == id);

//        if (booking == null)
//        {
//            TempData["Error"] = "Booking not found!";
//            return RedirectToAction("MyBookings");
//        }

//        // Check if booking can be cancelled
//        if (booking.Status == "Cancelled")
//        {
//            TempData["Warning"] = "This booking is already cancelled.";
//            return RedirectToAction("MyBookings");
//        }

//        if (booking.Status == "Completed")
//        {
//            TempData["Error"] = "Cannot cancel a completed booking.";
//            return RedirectToAction("MyBookings");
//        }

//        // Check if flight already departed
//        if (booking.Flight.DepartureTime < DateTime.Now)
//        {
//            TempData["Error"] = "Cannot cancel a booking for a flight that has already departed.";
//            return RedirectToAction("MyBookings");
//        }

//        // Refund points if used
//        if (booking.PointsUsed > 0 && booking.User.RewardAccount != null)
//        {
//            booking.User.RewardAccount.PointsBalance += booking.PointsUsed;
//        }

//        // Update payment status if exists
//        if (booking.Payment != null && booking.Payment.PayStatus == "Completed")
//        {
//            booking.Payment.PayStatus = "Refunded";
//            booking.Payment.PayDate = DateTime.Now;
//        }

//        // Cancel tickets
//        if (booking.Tickets.Any())
//        {
//            _context.Tickets.RemoveRange(booking.Tickets);
//        }

//        // Update booking status
//        booking.Status = "Cancelled";

//        await _context.SaveChangesAsync();

//        TempData["Success"] = $"Booking {booking.PNR} has been cancelled successfully!";
//        return RedirectToAction("MyBookings");
//    }
//    // ================================================================
//    // 8. DOWNLOAD TICKET - Generate PDF ticket
//    // ================================================================
//    public async Task<IActionResult> DownloadTicket(int id)
//    {
//        var booking = await _context.Bookings
//            .Include(b => b.User)
//            .Include(b => b.Flight)
//                .ThenInclude(f => f.DepartureAirport)
//            .Include(b => b.Flight)
//                .ThenInclude(f => f.ArrivalAirport)
//            .Include(b => b.Passengers)
//            .Include(b => b.Payment)
//            .FirstOrDefaultAsync(b => b.BookingId == id);

//        if (booking == null)
//        {
//            TempData["Error"] = "Booking not found!";
//            return RedirectToAction("MyBookings");
//        }

//        // ✅ Check if the booking belongs to the current user
//        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
//        if (booking.UserId != userId)
//        {
//            TempData["Error"] = "You do not have access to this booking.";
//            return RedirectToAction("MyBookings");
//        }

//        // ✅ Check if booking is confirmed
//        if (booking.Status != "Confirmed" && booking.Status != "Completed")
//        {
//            TempData["Error"] = "Ticket is only available for confirmed bookings.";
//            return RedirectToAction("MyBookings");
//        }

//        var model = new BookingConfirmationVM
//        {
//            BookingId = booking.BookingId,
//            FlightNumber = booking.Flight.FlightNum,
//            Route = $"{booking.Flight.DepartureAirport.City} ({booking.Flight.DepartureAirport.IataCode}) → {booking.Flight.ArrivalAirport.City} ({booking.Flight.ArrivalAirport.IataCode})",
//            DepartureTime = booking.Flight.DepartureTime,
//            ArrivalTime = booking.Flight.ArrivalTime,
//            DepartureCity = booking.Flight.DepartureAirport.City,
//            DepartureIata = booking.Flight.DepartureAirport.IataCode,
//            ArrivalCity = booking.Flight.ArrivalAirport.City,
//            ArrivalIata = booking.Flight.ArrivalAirport.IataCode,
//            PassengerCount = booking.Passengers.Count,
//            TotalPrice = booking.TotalPrice,
//            SeatClass = "Economy",
//            Status = booking.Status,
//            BookingDate = booking.BookingDate,
//            Passengers = booking.Passengers.Select(p => new PassengerDetailsVM
//            {
//                FullName = p.FullName,
//                PassportNumber = p.PassportNumber,
//                Age = p.Age
//            }).ToList()
//        };

//        return new ViewAsPdf("Ticket", model)
//        {
//            FileName = $"Ticket_{model.PNR}.pdf",
//            PageSize = Rotativa.AspNetCore.Options.Size.A4,
//            PageOrientation = Rotativa.AspNetCore.Options.Orientation.Portrait,
//            CustomSwitches = "--margin-top 10 --margin-bottom 10 --margin-left 10 --margin-right 10"
//        };
//    }

//    // ================================================================
//    // Helper Methods
//    // ================================================================
//    private bool ProcessPayment(PaymentVM model)
//    {
//        // Simulate payment processing (always success for demo)
//        return true;
//    }

//    private string GetRandomLetter()
//    {
//        var letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
//        var random = new Random();
//        return letters[random.Next(letters.Length)].ToString();
//    }

//    private async Task AddRewardPoints(int userId, decimal amount)
//    {
//        var pointsToAdd = (int)Math.Floor(amount);

//        // ✅ البحث عن RewardAccount
//        var rewardAccount = await _context.RewardAccounts
//            .FirstOrDefaultAsync(r => r.UserId == userId);

//        if (rewardAccount == null)
//        {
//            rewardAccount = new RewardAccount
//            {
//                UserId = userId,
//                PointsBalance = 0
//            };
//            _context.RewardAccounts.Add(rewardAccount);
//            await _context.SaveChangesAsync(); // ✅ لازم نحفظ عشان ياخد AccountId
//        }

//        // ✅ إضافة النقاط
//        rewardAccount.PointsBalance += pointsToAdd;

//        // ✅ إضافة سجل النقاط
//        var transaction = new PointsTransaction
//        {
//            AccountId = rewardAccount.AccountId, // ✅ AccountId موجود
//            Points = pointsToAdd,
//            Type = "Earned",
//            Date = DateTime.Now,
//            Description = $"Earned {pointsToAdd} points from booking"
//        };

//        _context.PointsTransactions.Add(transaction);
//        await _context.SaveChangesAsync();
//    }
//}

using AeroFly.Web.Data;
using AeroFly.Web.Models;
using AeroFly.Web.Services;
using AeroFly.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rotativa.AspNetCore;
using System.Security.Claims;
using Microsoft.Extensions.Configuration;

namespace AeroFly.Web.Areas.User.Controllers;

[Area("User")]
[Authorize]
public class BookingController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly IEmailService _emailService;
    private readonly IStripeService _stripeService;
    private readonly IConfiguration _config; // ✅ جديد

    public BookingController(
        ApplicationDbContext context,
        IEmailService emailService,
        IStripeService stripeService,
        IConfiguration config) // ✅ جديد
    {
        _context = context;
        _emailService = emailService;
        _stripeService = stripeService;
        _config = config; // ✅ جديد
    }

    // ================================================================
    // 1. CREATE - Step 1: Select Flight & Enter Passenger Details
    // ================================================================
    [HttpGet]
    public async Task<IActionResult> Create(int flightId, int classId, int passengers)
    {
        var flight = await _context.Flights
            .Include(f => f.DepartureAirport)
            .Include(f => f.ArrivalAirport)
            .Include(f => f.FlightSeatClasses)
                .ThenInclude(fsc => fsc.SeatClass)
            .FirstOrDefaultAsync(f => f.FlightId == flightId);

        if (flight == null)
        {
            TempData["Error"] = "Flight not found!";
            return RedirectToAction("Index", "Home");
        }

        var seatClass = flight.FlightSeatClasses
            .FirstOrDefault(fsc => fsc.ClassId == classId);

        if (seatClass == null || seatClass.AvailableSeats < passengers)
        {
            TempData["Error"] = "Not enough seats available!";
            return RedirectToAction("Details", "Home", new { id = flightId, passengers });
        }

        var model = new BookingCreateVM
        {
            FlightId = flightId,
            ClassId = classId,
            PassengerCount = passengers,
            FlightNumber = flight.FlightNum,
            Route = $"{flight.DepartureAirport.City} ({flight.DepartureAirport.IataCode}) → {flight.ArrivalAirport.City} ({flight.ArrivalAirport.IataCode})",
            DepartureTime = flight.DepartureTime,
            ArrivalTime = flight.ArrivalTime,
            PricePerPassenger = seatClass.FinalPrice,
            SeatClassName = seatClass.SeatClass.ClassName,
            Passengers = Enumerable.Range(0, passengers)
                .Select(i => new PassengerDetailsVM())
                .ToList()
        };

        return View(model);
    }

    // ================================================================
    // 2. CREATE - Step 2: Review & Confirm
    // ================================================================
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(BookingCreateVM model)
    {
        if (!ModelState.IsValid)
        {
            // Reload flight details
            var flight = await _context.Flights
                .Include(f => f.DepartureAirport)
                .Include(f => f.ArrivalAirport)
                .Include(f => f.FlightSeatClasses)
                    .ThenInclude(fsc => fsc.SeatClass)
                .FirstOrDefaultAsync(f => f.FlightId == model.FlightId);

            if (flight != null)
            {
                var seatClass = flight.FlightSeatClasses
                    .FirstOrDefault(fsc => fsc.ClassId == model.ClassId);

                model.FlightNumber = flight.FlightNum;
                model.Route = $"{flight.DepartureAirport.City} ({flight.DepartureAirport.IataCode}) → {flight.ArrivalAirport.City} ({flight.ArrivalAirport.IataCode})";
                model.DepartureTime = flight.DepartureTime;
                model.ArrivalTime = flight.ArrivalTime;
                model.PricePerPassenger = seatClass?.FinalPrice ?? 0;
                model.SeatClassName = seatClass?.SeatClass.ClassName ?? "Economy";
            }

            return View(model);
        }

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        var flightEntity = await _context.Flights
            .Include(f => f.FlightSeatClasses)
            .FirstOrDefaultAsync(f => f.FlightId == model.FlightId);

        if (flightEntity == null)
        {
            TempData["Error"] = "Flight not found!";
            return RedirectToAction("Index", "Home");
        }

        var seatClassEntity = flightEntity.FlightSeatClasses
            .FirstOrDefault(fsc => fsc.ClassId == model.ClassId);

        if (seatClassEntity == null || seatClassEntity.AvailableSeats < model.PassengerCount)
        {
            TempData["Error"] = "Not enough seats available!";
            return RedirectToAction("Details", "Home", new { id = model.FlightId, passengers = model.PassengerCount });
        }

        // Create Booking
        var booking = new Booking
        {
            UserId = userId,
            FlightId = model.FlightId,
            BookingDate = DateTime.Now,
            Status = "Pending",
            TotalPrice = (seatClassEntity.FinalPrice * model.PassengerCount),
            DiscountApplied = false,
            PointsUsed = 0
        };

        _context.Bookings.Add(booking);
        await _context.SaveChangesAsync();

        // Create Passengers
        var passengers = new List<Passenger>();
        foreach (var p in model.Passengers)
        {
            passengers.Add(new Passenger
            {
                FullName = p.FullName,
                PassportNumber = p.PassportNumber,
                Age = p.Age,
                BookingId = booking.BookingId,
                FlightId = model.FlightId,
                ClassId = model.ClassId
            });
        }

        _context.Passengers.AddRange(passengers);
        await _context.SaveChangesAsync();

        // Update available seats
        seatClassEntity.AvailableSeats -= model.PassengerCount;
        flightEntity.AvailableSeats -= model.PassengerCount;
        await _context.SaveChangesAsync();

        // Create Payment (pending)
        var payment = new Payment
        {
            BookingId = booking.BookingId,
            Amount = booking.TotalPrice,
            PayMethod = "Pending",
            PayStatus = "Pending",
            PayDate = DateTime.Now,
            TransactionRef = Guid.NewGuid().ToString()
        };

        _context.Payments.Add(payment);
        await _context.SaveChangesAsync();

        // Redirect to Payment
        return RedirectToAction("Payment", new { bookingId = booking.BookingId });
    }

    // ================================================================
    // 3. PAYMENT - Step 3: Payment (GET) - With Stripe
    // ================================================================
    [HttpGet]
    public async Task<IActionResult> Payment(int bookingId)
    {
        var booking = await _context.Bookings
            .Include(b => b.Flight)
            .Include(b => b.Passengers)
            .Include(b => b.Payment)
            .FirstOrDefaultAsync(b => b.BookingId == bookingId);

        if (booking == null)
        {
            TempData["Error"] = "Booking not found!";
            return RedirectToAction("Index", "Home");
        }

        // ✅ Create Stripe Payment Intent
        var paymentIntent = await _stripeService.CreatePaymentIntentAsync(booking.TotalPrice);

        var model = new PaymentVM
        {
            BookingId = bookingId,
            Amount = booking.TotalPrice,
            StripeClientSecret = paymentIntent.ClientSecret,
            StripePublishableKey = _config["Stripe:PublishableKey"]
        };

        ViewBag.Booking = booking;
        return View(model);
    }

    // ================================================================
    // 4. PAYMENT - Process Payment (POST) - SIMULATED (Keep for compatibility)
    // ================================================================
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Payment(PaymentVM model)
    {
        if (!ModelState.IsValid)
        {
            var booking = await _context.Bookings
                .Include(b => b.Flight)
                .Include(b => b.Passengers)
                .FirstOrDefaultAsync(b => b.BookingId == model.BookingId);

            ViewBag.Booking = booking;
            return View(model);
        }

        var payment = await _context.Payments
            .FirstOrDefaultAsync(p => p.BookingId == model.BookingId);

        if (payment == null)
        {
            TempData["Error"] = "Payment not found!";
            return RedirectToAction("Index", "Home");
        }

        // Simulate payment processing
        var isSuccess = ProcessPayment(model);

        if (isSuccess)
        {
            payment.PayStatus = "Completed";
            payment.PayMethod = model.PaymentMethod;
            payment.PayDate = DateTime.Now;
            payment.TransactionRef = Guid.NewGuid().ToString();

            var booking = await _context.Bookings
                .Include(b => b.User)
                .Include(b => b.Flight)
                    .ThenInclude(f => f.DepartureAirport)
                .Include(b => b.Flight)
                    .ThenInclude(f => f.ArrivalAirport)
                .Include(b => b.Passengers)
                .FirstOrDefaultAsync(b => b.BookingId == model.BookingId);

            if (booking != null)
            {
                booking.Status = "Confirmed";
            }

            await _context.SaveChangesAsync();

            // Create tickets for each passenger (with duplicate check)
            var passengers = await _context.Passengers
                .Where(p => p.BookingId == model.BookingId)
                .ToListAsync();

            var tickets = new List<Ticket>();
            int seatCounter = 1;

            foreach (var passenger in passengers)
            {
                // ✅ التحقق من وجود تذكرة لنفس المسافر
                var existingTicket = await _context.Tickets
                    .FirstOrDefaultAsync(t => t.PassengerId == passenger.PassengerId);

                if (existingTicket == null)
                {
                    tickets.Add(new Ticket
                    {
                        BookingId = model.BookingId,
                        PassengerId = passenger.PassengerId,
                        IssueDate = DateTime.Now,
                        SeatNum = $"{seatCounter:D2}{GetRandomLetter()}",
                        QrCode = Guid.NewGuid().ToString()
                    });
                    seatCounter++;
                }
                // لو التذكرة موجودة، نتخطى (مش هنضيف تاني)
            }

            if (tickets.Any())
            {
                _context.Tickets.AddRange(tickets);
                await _context.SaveChangesAsync();
            }

            // ================================================================
            // 🔥 Send Booking Confirmation Email
            // ================================================================
            if (booking != null)
            {
                var confirmationModel = new BookingConfirmationVM
                {
                    BookingId = booking.BookingId,
                    FlightNumber = booking.Flight.FlightNum,
                    Route = $"{booking.Flight.DepartureAirport.City} ({booking.Flight.DepartureAirport.IataCode}) → {booking.Flight.ArrivalAirport.City} ({booking.Flight.ArrivalAirport.IataCode})",
                    DepartureTime = booking.Flight.DepartureTime,
                    ArrivalTime = booking.Flight.ArrivalTime,
                    DepartureCity = booking.Flight.DepartureAirport.City,
                    DepartureIata = booking.Flight.DepartureAirport.IataCode,
                    ArrivalCity = booking.Flight.ArrivalAirport.City,
                    ArrivalIata = booking.Flight.ArrivalAirport.IataCode,
                    PassengerCount = booking.Passengers.Count,
                    TotalPrice = booking.TotalPrice,
                    SeatClass = "Economy",
                    Status = booking.Status,
                    BookingDate = booking.BookingDate,
                    Passengers = booking.Passengers.Select(p => new PassengerDetailsVM
                    {
                        FullName = p.FullName,
                        PassportNumber = p.PassportNumber,
                        Age = p.Age
                    }).ToList()
                };

                await _emailService.SendBookingConfirmationEmailAsync(
                    booking.User.Email,
                    $"{booking.User.FName} {booking.User.LName}",
                    confirmationModel
                );
            }

            // Add reward points
            await AddRewardPoints(int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), payment.Amount);

            TempData["Success"] = "Payment successful! Your booking has been confirmed. ✈️";
            return RedirectToAction("Confirmation", new { bookingId = model.BookingId });
        }
        else
        {
            payment.PayStatus = "Failed";
            await _context.SaveChangesAsync();

            TempData["Error"] = "Payment failed! Please try again.";
            return RedirectToAction("Payment", new { bookingId = model.BookingId });
        }
    }

    [HttpGet]
    public async Task<IActionResult> PaymentSuccess(string paymentIntentId, int bookingId)
    {
        // Verify payment with Stripe
        var paymentIntent = await _stripeService.GetPaymentIntentAsync(paymentIntentId);

        if (paymentIntent.Status != "succeeded")
        {
            TempData["Error"] = "Payment was not successful. Please try again.";
            return RedirectToAction("Payment", new { bookingId });
        }

        // Update booking status
        var booking = await _context.Bookings
            .Include(b => b.Payment)
            .Include(b => b.User)
            .Include(b => b.Flight)
            .Include(b => b.Passengers)
            .FirstOrDefaultAsync(b => b.BookingId == bookingId);

        if (booking != null)
        {
            booking.Status = "Confirmed";

            if (booking.Payment != null)
            {
                booking.Payment.PayStatus = "Completed";
                booking.Payment.PayMethod = "CreditCard";
                booking.Payment.PayDate = DateTime.Now;
                booking.Payment.TransactionRef = paymentIntentId;
            }

            await _context.SaveChangesAsync();

            // ✅ Create tickets (بعد الحفظ عشان ياخد الـ BookingId)
            await CreateTicketsAsync(bookingId);

            // ✅ Send confirmation email (بعد الحفظ عشان ياخد البيانات كاملة)
            await SendConfirmationEmailAsync(booking);

            // Add reward points
            await AddRewardPoints(booking.UserId, booking.TotalPrice);
        }

        TempData["Success"] = "Payment successful! Your booking has been confirmed. ✈️";
        return RedirectToAction("Confirmation", new { bookingId });
    }

    // ================================================================
    // 5. CONFIRMATION - Booking Confirmation
    // ================================================================
    [HttpGet]
    public async Task<IActionResult> Confirmation(int bookingId)
    {
        var booking = await _context.Bookings
            .Include(b => b.User)
            .Include(b => b.Flight)
                .ThenInclude(f => f.DepartureAirport)
            .Include(b => b.Flight)
                .ThenInclude(f => f.ArrivalAirport)
            .Include(b => b.Passengers)
            .Include(b => b.Payment)
            .FirstOrDefaultAsync(b => b.BookingId == bookingId);

        if (booking == null)
        {
            TempData["Error"] = "Booking not found!";
            return RedirectToAction("Index", "Home");
        }

        var model = new BookingConfirmationVM
        {
            BookingId = booking.BookingId,
            FlightNumber = booking.Flight.FlightNum,
            Route = $"{booking.Flight.DepartureAirport.City} ({booking.Flight.DepartureAirport.IataCode}) → {booking.Flight.ArrivalAirport.City} ({booking.Flight.ArrivalAirport.IataCode})",
            DepartureTime = booking.Flight.DepartureTime,
            ArrivalTime = booking.Flight.ArrivalTime,
            DepartureCity = booking.Flight.DepartureAirport.City,
            DepartureIata = booking.Flight.DepartureAirport.IataCode,
            ArrivalCity = booking.Flight.ArrivalAirport.City,
            ArrivalIata = booking.Flight.ArrivalAirport.IataCode,
            PassengerCount = booking.Passengers.Count,
            TotalPrice = booking.TotalPrice,
            SeatClass = "Economy",
            Status = booking.Status,
            BookingDate = booking.BookingDate,
            Passengers = booking.Passengers.Select(p => new PassengerDetailsVM
            {
                FullName = p.FullName,
                PassportNumber = p.PassportNumber,
                Age = p.Age
            }).ToList()
        };

        return View(model);
    }

    // ================================================================
    // 6. MY BOOKINGS - User's booking history
    // ================================================================
    [HttpGet]
    public async Task<IActionResult> MyBookings()
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        var bookings = await _context.Bookings
            .Include(b => b.User)
            .Include(b => b.Flight)
                .ThenInclude(f => f.DepartureAirport)
            .Include(b => b.Flight)
                .ThenInclude(f => f.ArrivalAirport)
            .Include(b => b.Passengers)
            .Include(b => b.Payment)
            .Where(b => b.UserId == userId)
            .OrderByDescending(b => b.BookingDate)
            .Select(b => new BookingListVM
            {
                BookingId = b.BookingId,
                PassengerName = b.User.FName + " " + b.User.LName,
                Email = b.User.Email,
                FlightNumber = b.Flight.FlightNum,
                DepartureIata = b.Flight.DepartureAirport.IataCode,
                ArrivalIata = b.Flight.ArrivalAirport.IataCode,
                DepartureTime = b.Flight.DepartureTime,
                BookingDate = b.BookingDate,
                PassengerCount = b.Passengers.Count,
                TotalPrice = b.TotalPrice,
                Status = b.Status,
                PaymentStatus = b.Payment != null ? b.Payment.PayStatus : "Not Paid",
                PointsUsed = b.PointsUsed,
                DiscountApplied = b.DiscountApplied
            })
            .ToListAsync();

        return View(bookings);
    }

    // ================================================================
    // 7. CANCEL - Cancel booking
    // ================================================================
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id)
    {
        var booking = await _context.Bookings
            .Include(b => b.Payment)
            .Include(b => b.Tickets)
            .Include(b => b.Passengers)
            .Include(b => b.User)
                .ThenInclude(u => u.RewardAccount)
            .Include(b => b.Flight)
            .FirstOrDefaultAsync(b => b.BookingId == id);

        if (booking == null)
        {
            TempData["Error"] = "Booking not found!";
            return RedirectToAction("MyBookings");
        }

        // Check if booking can be cancelled
        if (booking.Status == "Cancelled")
        {
            TempData["Warning"] = "This booking is already cancelled.";
            return RedirectToAction("MyBookings");
        }

        if (booking.Status == "Completed")
        {
            TempData["Error"] = "Cannot cancel a completed booking.";
            return RedirectToAction("MyBookings");
        }

        // Check if flight already departed
        if (booking.Flight.DepartureTime < DateTime.Now)
        {
            TempData["Error"] = "Cannot cancel a booking for a flight that has already departed.";
            return RedirectToAction("MyBookings");
        }

        // Refund points if used
        if (booking.PointsUsed > 0 && booking.User.RewardAccount != null)
        {
            booking.User.RewardAccount.PointsBalance += booking.PointsUsed;
        }

        // Update payment status if exists
        if (booking.Payment != null && booking.Payment.PayStatus == "Completed")
        {
            booking.Payment.PayStatus = "Refunded";
            booking.Payment.PayDate = DateTime.Now;
        }

        // Cancel tickets
        if (booking.Tickets.Any())
        {
            _context.Tickets.RemoveRange(booking.Tickets);
        }

        // Update booking status
        booking.Status = "Cancelled";

        await _context.SaveChangesAsync();

        TempData["Success"] = $"Booking {booking.PNR} has been cancelled successfully!";
        return RedirectToAction("MyBookings");
    }

    // ================================================================
    // 8. DOWNLOAD TICKET - Generate PDF ticket
    // ================================================================
    public async Task<IActionResult> DownloadTicket(int id)
    {
        var booking = await _context.Bookings
            .Include(b => b.User)
            .Include(b => b.Flight)
                .ThenInclude(f => f.DepartureAirport)
            .Include(b => b.Flight)
                .ThenInclude(f => f.ArrivalAirport)
            .Include(b => b.Passengers)
            .Include(b => b.Payment)
            .FirstOrDefaultAsync(b => b.BookingId == id);

        if (booking == null)
        {
            TempData["Error"] = "Booking not found!";
            return RedirectToAction("MyBookings");
        }

        // ✅ Check if the booking belongs to the current user
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (booking.UserId != userId)
        {
            TempData["Error"] = "You do not have access to this booking.";
            return RedirectToAction("MyBookings");
        }

        // ✅ Check if booking is confirmed
        if (booking.Status != "Confirmed" && booking.Status != "Completed")
        {
            TempData["Error"] = "Ticket is only available for confirmed bookings.";
            return RedirectToAction("MyBookings");
        }

        var model = new BookingConfirmationVM
        {
            BookingId = booking.BookingId,
            FlightNumber = booking.Flight.FlightNum,
            Route = $"{booking.Flight.DepartureAirport.City} ({booking.Flight.DepartureAirport.IataCode}) → {booking.Flight.ArrivalAirport.City} ({booking.Flight.ArrivalAirport.IataCode})",
            DepartureTime = booking.Flight.DepartureTime,
            ArrivalTime = booking.Flight.ArrivalTime,
            DepartureCity = booking.Flight.DepartureAirport.City,
            DepartureIata = booking.Flight.DepartureAirport.IataCode,
            ArrivalCity = booking.Flight.ArrivalAirport.City,
            ArrivalIata = booking.Flight.ArrivalAirport.IataCode,
            PassengerCount = booking.Passengers.Count,
            TotalPrice = booking.TotalPrice,
            SeatClass = "Economy",
            Status = booking.Status,
            BookingDate = booking.BookingDate,
            Passengers = booking.Passengers.Select(p => new PassengerDetailsVM
            {
                FullName = p.FullName,
                PassportNumber = p.PassportNumber,
                Age = p.Age
            }).ToList()
        };

        return new ViewAsPdf("Ticket", model)
        {
            FileName = $"Ticket_{model.PNR}.pdf",
            PageSize = Rotativa.AspNetCore.Options.Size.A4,
            PageOrientation = Rotativa.AspNetCore.Options.Orientation.Portrait,
            CustomSwitches = "--margin-top 10 --margin-bottom 10 --margin-left 10 --margin-right 10"
        };
    }

    // ================================================================
    // Helper Methods
    // ================================================================
    private bool ProcessPayment(PaymentVM model)
    {
        // Simulate payment processing (always success for demo)
        return true;
    }

    private string GetRandomLetter()
    {
        var letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        var random = new Random();
        return letters[random.Next(letters.Length)].ToString();
    }

    private async Task AddRewardPoints(int userId, decimal amount)
    {
        var pointsToAdd = (int)Math.Floor(amount);

        // ✅ البحث عن RewardAccount
        var rewardAccount = await _context.RewardAccounts
            .FirstOrDefaultAsync(r => r.UserId == userId);

        if (rewardAccount == null)
        {
            rewardAccount = new RewardAccount
            {
                UserId = userId,
                PointsBalance = 0
            };
            _context.RewardAccounts.Add(rewardAccount);
            await _context.SaveChangesAsync(); // ✅ لازم نحفظ عشان ياخد AccountId
        }

        // ✅ إضافة النقاط
        rewardAccount.PointsBalance += pointsToAdd;

        // ✅ إضافة سجل النقاط
        var transaction = new PointsTransaction
        {
            AccountId = rewardAccount.AccountId, // ✅ AccountId موجود
            Points = pointsToAdd,
            Type = "Earned",
            Date = DateTime.Now,
            Description = $"Earned {pointsToAdd} points from booking"
        };

        _context.PointsTransactions.Add(transaction);
        await _context.SaveChangesAsync();
    }

    // ================================================================
    // Helper: Create Tickets
    // ================================================================
    private async Task CreateTicketsAsync(int bookingId)
    {
        // ✅ جلب المسافرين
        var passengers = await _context.Passengers
            .Where(p => p.BookingId == bookingId)
            .ToListAsync();

        if (!passengers.Any())
            return;

        // ✅ جلب التذاكر الموجودة لنفس الحجز
        var existingTickets = await _context.Tickets
            .Where(t => t.BookingId == bookingId)
            .ToListAsync();

        var tickets = new List<Ticket>();
        int seatCounter = existingTickets.Count + 1;

        foreach (var passenger in passengers)
        {
            // ✅ التحقق من وجود تذكرة لهذا المسافر
            var exists = existingTickets.Any(t => t.PassengerId == passenger.PassengerId);

            if (!exists)
            {
                tickets.Add(new Ticket
                {
                    BookingId = bookingId,
                    PassengerId = passenger.PassengerId,
                    IssueDate = DateTime.Now,
                    SeatNum = $"{seatCounter:D2}{GetRandomLetter()}",
                    QrCode = Guid.NewGuid().ToString()
                });
                seatCounter++;
            }
        }

        if (tickets.Any())
        {
            _context.Tickets.AddRange(tickets);
            await _context.SaveChangesAsync();
        }
    }
    // ================================================================
    // Helper: Send Confirmation Email
    // ================================================================
    private async Task SendConfirmationEmailAsync(Booking booking)
    {
        // ✅ إعادة تحميل البيانات كاملة قبل استخدامها
        var fullBooking = await _context.Bookings
            .Include(b => b.User)
            .Include(b => b.Flight)
                .ThenInclude(f => f.DepartureAirport)
            .Include(b => b.Flight)
                .ThenInclude(f => f.ArrivalAirport)
            .Include(b => b.Passengers)
            .FirstOrDefaultAsync(b => b.BookingId == booking.BookingId);

        if (fullBooking == null)
        {
            return;
        }

        var confirmationModel = new BookingConfirmationVM
        {
            BookingId = fullBooking.BookingId,
            FlightNumber = fullBooking.Flight.FlightNum,
            Route = $"{fullBooking.Flight.DepartureAirport.City} ({fullBooking.Flight.DepartureAirport.IataCode}) → {fullBooking.Flight.ArrivalAirport.City} ({fullBooking.Flight.ArrivalAirport.IataCode})",
            DepartureTime = fullBooking.Flight.DepartureTime,
            ArrivalTime = fullBooking.Flight.ArrivalTime,
            DepartureCity = fullBooking.Flight.DepartureAirport.City,
            DepartureIata = fullBooking.Flight.DepartureAirport.IataCode,
            ArrivalCity = fullBooking.Flight.ArrivalAirport.City,
            ArrivalIata = fullBooking.Flight.ArrivalAirport.IataCode,
            PassengerCount = fullBooking.Passengers.Count,
            TotalPrice = fullBooking.TotalPrice,
            SeatClass = "Economy",
            Status = fullBooking.Status,
            BookingDate = fullBooking.BookingDate,
            Passengers = fullBooking.Passengers.Select(p => new PassengerDetailsVM
            {
                FullName = p.FullName,
                PassportNumber = p.PassportNumber,
                Age = p.Age
            }).ToList()
        };

        await _emailService.SendBookingConfirmationEmailAsync(
            fullBooking.User.Email,
            $"{fullBooking.User.FName} {fullBooking.User.LName}",
            confirmationModel
        );
    }
}
