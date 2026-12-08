using System.Text.Json;
using AeroFly.Web.Application.Common;
using AeroFly.Web.Domain.Entities;
using AeroFly.Web.Domain.Enums;
using AeroFly.Web.Infrastructure.Data;
using AeroFly.Web.Infrastructure.Security;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Stripe;
using DomainPaymentMethod = AeroFly.Web.Domain.Enums.PaymentMethod;
using DomainRefund = AeroFly.Web.Domain.Entities.Refund;

namespace AeroFly.Web.Infrastructure.Services;

public sealed class StripeService : IStripePaymentService
{
    private const int RefundWindowDays = 30;

    private readonly ApplicationDbContext _db;
    private readonly IConfiguration _config;
    private readonly ICurrencyService _currencyService;
    private readonly ITokenSecurityService _tokenSecurity;
    private readonly IRedisCacheService _cache;
    private readonly IBackgroundJobClient _jobs;
    private readonly IAuditService _audit;
    private readonly ILogger<StripeService> _logger;

    public StripeService(
        ApplicationDbContext db,
        IConfiguration config,
        ICurrencyService currencyService,
        ITokenSecurityService tokenSecurity,
        IRedisCacheService cache,
        IBackgroundJobClient jobs,
        IAuditService audit,
        ILogger<StripeService> logger)
    {
        _db = db;
        _config = config;
        _currencyService = currencyService;
        _tokenSecurity = tokenSecurity;
        _cache = cache;
        _jobs = jobs;
        _audit = audit;
        _logger = logger;

        StripeConfiguration.ApiKey = _config["Stripe:SecretKey"];
    }

    public async Task<PaymentIntentResult> CreateOrGetPaymentIntentAsync(
        int bookingId,
        int requestingUserId,
        string idempotencyKey,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 128)
            throw new ValidationFailedException("A valid Idempotency-Key header is required.");

        var normalizedKey = $"pi:{requestingUserId}:{bookingId}:{idempotencyKey.Trim()}";
        var requestHash = _tokenSecurity.ComputeSha256Hex($"{requestingUserId}:{bookingId}");

        // 1. Check persisted idempotency record
        var existingRecord = await _db.PaymentIdempotencyRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.IdempotencyKey == normalizedKey, ct);

        if (existingRecord != null)
        {
            if (existingRecord.RequestHash != requestHash)
                throw new ConflictException("Idempotency-Key was already used with different request parameters.");

            var cachedResult = JsonSerializer.Deserialize<PaymentIntentResult>(existingRecord.ResponseBodyJson);
            if (cachedResult != null)
                return cachedResult with { ReusedFromIdempotency = true };
        }

        await using var distLock = await _cache.TryAcquireDistributedLockAsync(
            $"payment-intent:{bookingId}", TimeSpan.FromSeconds(15), ct);
        if (distLock == null)
            throw new ConflictException("Another payment attempt is currently in progress for this booking.");

        var booking = await _db.Bookings
            .Include(b => b.User)
            .Include(b => b.Payment)
            .FirstOrDefaultAsync(b => b.BookingId == bookingId, ct)
            ?? throw new NotFoundException("Booking not found.");

        if (booking.UserId != requestingUserId)
            throw new ForbiddenException("You do not have permission to pay for this booking.");

        if (!booking.User.EmailConfirmed)
            throw new ForbiddenException("Email verification is required before making a payment.");

        if (booking.Status != BookingStatus.Pending)
            throw new ConflictException($"Booking cannot be paid in status '{booking.Status}'.");

        if (booking.TotalPrice <= 0)
            throw new ValidationFailedException("Booking total amount must be greater than zero.");

        if (booking.Payment?.PayStatus == PaymentStatus.Completed)
            throw new ConflictException("This booking has already been paid.");

        // Reuse existing active Stripe PaymentIntent if already created for this booking
        var intentService = new PaymentIntentService();
        if (booking.Payment != null && !string.IsNullOrWhiteSpace(booking.Payment.StripePaymentIntentId))
        {
            var existingPi = await intentService.GetAsync(booking.Payment.StripePaymentIntentId, cancellationToken: ct);
            if (existingPi.Status is "requires_payment_method" or "requires_confirmation" or "requires_action")
            {
                var reusedResult = new PaymentIntentResult(
                    existingPi.Id,
                    existingPi.ClientSecret,
                    booking.TotalPrice,
                    booking.Currency,
                    true);
                return reusedResult;
            }
        }

        // Server-derived amount & currency (never trust client-supplied amounts)
        var minorAmount = _currencyService.ToStripeMinorUnits(booking.TotalPrice, booking.Currency);
        var currencyLower = booking.Currency.ToLowerInvariant();

        var options = new PaymentIntentCreateOptions
        {
            Amount = minorAmount,
            Currency = currencyLower,
            PaymentMethodTypes = new List<string> { "card" },
            Metadata = new Dictionary<string, string>
            {
                { "booking_id", booking.BookingId.ToString() },
                { "user_id", booking.UserId.ToString() },
                { "pnr", booking.PNR },
                { "expected_currency", currencyLower }
            }
        };

        var requestOptions = new RequestOptions
        {
            IdempotencyKey = normalizedKey
        };

        var intent = await intentService.CreateAsync(options, requestOptions, ct);

        if (booking.Payment == null)
        {
            booking.Payment = new Payment
            {
                BookingId = booking.BookingId,
                Amount = booking.TotalPrice,
                Currency = booking.Currency,
                PayMethod = DomainPaymentMethod.CreditCard,
                PayStatus = PaymentStatus.Pending,
                PayDateUtc = DateTime.UtcNow,
                StripePaymentIntentId = intent.Id,
                IdempotencyKey = normalizedKey
            };
            _db.Payments.Add(booking.Payment);
        }
        else
        {
            booking.Payment.Amount = booking.TotalPrice;
            booking.Payment.Currency = booking.Currency;
            booking.Payment.StripePaymentIntentId = intent.Id;
            booking.Payment.IdempotencyKey = normalizedKey;
            booking.Payment.PayStatus = PaymentStatus.Pending;
            booking.Payment.PayDateUtc = DateTime.UtcNow;
        }

        var response = new PaymentIntentResult(
            intent.Id,
            intent.ClientSecret,
            booking.TotalPrice,
            booking.Currency,
            false);

        _db.PaymentIdempotencyRecords.Add(new PaymentIdempotencyRecord
        {
            IdempotencyKey = normalizedKey,
            UserId = requestingUserId,
            BookingId = booking.BookingId,
            RequestHash = requestHash,
            ResponseStatusCode = 200,
            ResponseBodyJson = JsonSerializer.Serialize(response),
            CreatedAtUtc = DateTime.UtcNow,
            ExpiresAtUtc = DateTime.UtcNow.AddHours(24)
        });

        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(
            requestingUserId, booking.User.Email, "PAYMENT_INTENT_CREATED", nameof(Payment),
            booking.Payment.PayId.ToString(),
            new { bookingId = booking.BookingId, amount = booking.TotalPrice, currency = booking.Currency },
            null, null, ct);

        return response;
    }

    public async Task<bool> HandleWebhookAsync(string rawJson, string stripeSignature, CancellationToken ct = default)
    {
        var webhookSecret = _config["Stripe:WebhookSecret"]
            ?? throw new InvalidOperationException("Stripe:WebhookSecret is not configured.");

        Event stripeEvent;
        try
        {
            stripeEvent = EventUtility.ConstructEvent(rawJson, stripeSignature, webhookSecret);
        }
        catch (StripeException ex)
        {
            _logger.LogWarning(ex, "Stripe webhook signature verification failed.");
            return false;
        }

        // Replay protection: ensure each Stripe Event ID is processed once
        await using var distLock = await _cache.TryAcquireDistributedLockAsync(
            $"stripe-event:{stripeEvent.Id}", TimeSpan.FromSeconds(30), ct);
        if (distLock == null)
            return true; // Concurrent delivery already in progress

        var alreadyProcessed = await _db.ProcessedWebhookEvents
            .AsNoTracking()
            .AnyAsync(e => e.StripeEventId == stripeEvent.Id, ct);

        if (alreadyProcessed)
        {
            _logger.LogInformation("Duplicate Stripe webhook event {EventId} ignored (replay protection).", stripeEvent.Id);
            return true;
        }

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        _db.ProcessedWebhookEvents.Add(new ProcessedWebhookEvent
        {
            StripeEventId = stripeEvent.Id,
            EventType = stripeEvent.Type,
            ProcessedAtUtc = DateTime.UtcNow,
            ProcessingStatus = "Processed"
        });

        switch (stripeEvent.Type)
        {
            case "payment_intent.succeeded":
                if (stripeEvent.Data.Object is PaymentIntent succeededIntent)
                {
                    await HandlePaymentIntentSucceededAsync(succeededIntent, ct);
                }
                break;

            case "payment_intent.payment_failed":
                if (stripeEvent.Data.Object is PaymentIntent failedIntent)
                {
                    await HandlePaymentIntentFailedAsync(failedIntent, ct);
                }
                break;

            case "charge.refunded":
                if (stripeEvent.Data.Object is Charge refundedCharge)
                {
                    await HandleChargeRefundedAsync(refundedCharge, ct);
                }
                break;
        }

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return true;
    }

    public async Task<StripeRefundResult> ProcessRefundAsync(
        int bookingId,
        int requestingUserId,
        bool isAdminOrAgent,
        string reason,
        string idempotencyKey,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new ValidationFailedException("Idempotency-Key header is required for refunds.");

        // Distributed lock prevents concurrent double-refunds
        await using var distLock = await _cache.TryAcquireDistributedLockAsync(
            $"refund:{bookingId}", TimeSpan.FromSeconds(20), ct);
        if (distLock == null)
            throw new ConflictException("A refund is already being processed for this booking.");

        var booking = await _db.Bookings
            .Include(b => b.User)
            .Include(b => b.Flight)
            .Include(b => b.Payment)
            .Include(b => b.Refunds)
            .Include(b => b.Tickets)
            .Include(b => b.Passengers)
                .ThenInclude(p => p.FlightSeat)
            .FirstOrDefaultAsync(b => b.BookingId == bookingId, ct)
            ?? throw new NotFoundException("Booking not found.");

        if (!isAdminOrAgent && booking.UserId != requestingUserId)
            throw new ForbiddenException("You do not have permission to refund this booking.");

        if (booking.Payment == null || booking.Payment.PayStatus != PaymentStatus.Completed)
            throw new ConflictException("Only completed payments can be refunded.");

        if (booking.Payment.PayStatus == PaymentStatus.Refunded ||
            booking.Refunds.Any(r => r.Status is RefundStatus.Succeeded or RefundStatus.Processing))
        {
            throw new ConflictException("This booking has already been refunded or has a refund in progress.");
        }

        if (booking.Flight.DepartureTimeUtc <= DateTime.UtcNow)
            throw new DomainException("Cannot refund a booking for a flight that has already departed.");

        if ((DateTime.UtcNow - booking.Payment.PayDateUtc).TotalDays > RefundWindowDays && !isAdminOrAgent)
            throw new DomainException($"Refund window of {RefundWindowDays} days has expired.");

        var refundEntity = new DomainRefund
        {
            BookingId = booking.BookingId,
            PaymentId = booking.Payment.PayId,
            RequestedByUserId = requestingUserId,
            Amount = booking.Payment.Amount,
            Currency = booking.Payment.Currency,
            Reason = reason.Trim(),
            Status = RefundStatus.Processing,
            RequestedAtUtc = DateTime.UtcNow
        };

        _db.Refunds.Add(refundEntity);
        await _db.SaveChangesAsync(ct);

        try
        {
            string stripeRefundId;
            if (!string.IsNullOrWhiteSpace(booking.Payment.StripePaymentIntentId))
            {
                var refundService = new RefundService();
                var stripeRefund = await refundService.CreateAsync(
                    new RefundCreateOptions
                    {
                        PaymentIntent = booking.Payment.StripePaymentIntentId,
                        Amount = _currencyService.ToStripeMinorUnits(booking.Payment.Amount, booking.Payment.Currency),
                        Reason = "requested_by_customer",
                        Metadata = new Dictionary<string, string>
                        {
                            { "booking_id", booking.BookingId.ToString() },
                            { "refund_id", refundEntity.RefundId.ToString() }
                        }
                    },
                    new RequestOptions { IdempotencyKey = $"refund:{bookingId}:{idempotencyKey}" },
                    ct);
                stripeRefundId = stripeRefund.Id;
            }
            else
            {
                stripeRefundId = $"internal_ref_{Guid.NewGuid():N}";
            }

            refundEntity.StripeRefundId = stripeRefundId;
            refundEntity.Status = RefundStatus.Succeeded;
            refundEntity.ProcessedAtUtc = DateTime.UtcNow;

            booking.Payment.PayStatus = PaymentStatus.Refunded;
            booking.Status = BookingStatus.Refunded;
            booking.CancelledAtUtc = DateTime.UtcNow;

            // Release seats & soft-delete tickets atomically
            await ReleaseSeatsAndRefundPointsAsync(booking, ct);
            await _db.SaveChangesAsync(ct);

            await _cache.RemoveByPrefixAsync("flights:", ct);

            await _audit.LogAsync(
                requestingUserId, booking.User.Email, "REFUND_SUCCEEDED", nameof(DomainRefund),
                refundEntity.RefundId.ToString(),
                new { bookingId = booking.BookingId, amount = refundEntity.Amount, currency = refundEntity.Currency },
                null, null, ct);

            return new StripeRefundResult(stripeRefundId, refundEntity.Status.ToString(), refundEntity.Amount, refundEntity.Currency);
        }
        catch (StripeException ex)
        {
            refundEntity.Status = RefundStatus.Failed;
            refundEntity.FailureReason = ex.Message;
            await _db.SaveChangesAsync(ct);
            throw new DomainException("Refund processing failed with the payment provider.");
        }
    }

    private async Task HandlePaymentIntentSucceededAsync(PaymentIntent intent, CancellationToken ct)
    {
        if (!intent.Metadata.TryGetValue("booking_id", out var bookingIdStr) ||
            !int.TryParse(bookingIdStr, out var bookingId))
        {
            _logger.LogWarning("Stripe PaymentIntent {IntentId} missing booking_id metadata.", intent.Id);
            return;
        }

        var booking = await _db.Bookings
            .Include(b => b.Payment)
            .FirstOrDefaultAsync(b => b.BookingId == bookingId, ct);

        if (booking == null || booking.Payment == null) return;

        // Tampering check: compare minor units & currency against server-stored booking total
        var expectedMinor = _currencyService.ToStripeMinorUnits(booking.TotalPrice, booking.Currency);
        if (intent.AmountReceived != expectedMinor ||
            !string.Equals(intent.Currency, booking.Currency, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogCritical(
                "Payment tampering/mismatch detected for Booking {BookingId}. Expected {Expected} {Currency}, received {Received} {IntentCurrency}",
                bookingId, expectedMinor, booking.Currency, intent.AmountReceived, intent.Currency);

            booking.Payment.PayStatus = PaymentStatus.Failed;
            await _audit.LogAsync(booking.UserId, null, "PAYMENT_TAMPERING_DETECTED", nameof(Booking),
                booking.BookingId.ToString(), new { intentId = intent.Id }, null, null, ct);
            return;
        }

        if (booking.Payment.PayStatus == PaymentStatus.Completed)
            return;

        booking.Payment.PayStatus = PaymentStatus.Completed;
        booking.Payment.PayMethod = DomainPaymentMethod.CreditCard;
        booking.Payment.PayDateUtc = DateTime.UtcNow;
        booking.Payment.TransactionRef = intent.Id;
        booking.Payment.StripePaymentIntentId = intent.Id;

        if (booking.Status == BookingStatus.Pending)
        {
            booking.Status = BookingStatus.Confirmed;
            booking.ConfirmedAtUtc = DateTime.UtcNow;
        }

        // Confirm physical FlightSeats
        var seats = await _db.FlightSeats
            .Where(s => s.BookingId == booking.BookingId && s.Status == SeatStatus.Reserved)
            .ToListAsync(ct);
        foreach (var seat in seats)
        {
            seat.Status = SeatStatus.Booked;
            seat.ReservedUntilUtc = null;
        }

        // Enqueue asynchronous fulfillment (tickets + reward points + emails) via Hangfire
        _jobs.Enqueue<IBookingFulfillmentService>(svc => svc.FulfillPaidBookingAsync(booking.BookingId, intent.Id));
    }

    private async Task HandlePaymentIntentFailedAsync(PaymentIntent intent, CancellationToken ct)
    {
        if (!intent.Metadata.TryGetValue("booking_id", out var bookingIdStr) ||
            !int.TryParse(bookingIdStr, out var bookingId))
        {
            return;
        }

        var payment = await _db.Payments.FirstOrDefaultAsync(p => p.BookingId == bookingId, ct);
        if (payment != null && payment.PayStatus == PaymentStatus.Pending)
        {
            payment.PayStatus = PaymentStatus.Failed;
            payment.PayDateUtc = DateTime.UtcNow;
        }
    }

    private async Task HandleChargeRefundedAsync(Charge charge, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(charge.PaymentIntentId)) return;

        var payment = await _db.Payments
            .Include(p => p.Booking)
            .FirstOrDefaultAsync(p => p.StripePaymentIntentId == charge.PaymentIntentId, ct);

        if (payment != null && payment.PayStatus != PaymentStatus.Refunded)
        {
            payment.PayStatus = PaymentStatus.Refunded;
            payment.Booking.Status = BookingStatus.Refunded;
            payment.Booking.CancelledAtUtc = DateTime.UtcNow;
        }
    }

    private async Task ReleaseSeatsAndRefundPointsAsync(Booking booking, CancellationToken ct)
    {
        var flight = booking.Flight;
        var seatCount = booking.Passengers.Count;
        flight.AvailableSeats += seatCount;

        foreach (var group in booking.Passengers.GroupBy(p => p.ClassId))
        {
            var fsc = await _db.FlightSeatClasses
                .FirstOrDefaultAsync(x => x.FlightId == booking.FlightId && x.ClassId == group.Key, ct);
            if (fsc != null)
            {
                fsc.AvailableSeats += group.Count();
            }
        }

        foreach (var p in booking.Passengers)
        {
            if (p.FlightSeat != null)
            {
                p.FlightSeat.Status = SeatStatus.Available;
                p.FlightSeat.PassengerId = null;
                p.FlightSeat.BookingId = null;
                p.FlightSeat.ReservedUntilUtc = null;
            }
        }

        foreach (var ticket in booking.Tickets)
        {
            _db.Tickets.Remove(ticket); // Soft-deleted via ApplicationDbContext
        }

        if (booking.PointsUsed > 0)
        {
            var reward = await _db.RewardAccounts.FirstOrDefaultAsync(r => r.UserId == booking.UserId, ct);
            if (reward != null)
            {
                reward.PointsBalance += booking.PointsUsed;
                _db.PointsTransactions.Add(new PointsTransaction
                {
                    AccountId = reward.AccountId,
                    Points = booking.PointsUsed,
                    Type = PointsTransactionType.Refunded,
                    DateUtc = DateTime.UtcNow,
                    BookingId = booking.BookingId,
                    Description = $"Refunded {booking.PointsUsed} points for cancelled/refunded booking {booking.PNR}"
                });
            }
        }
    }
}