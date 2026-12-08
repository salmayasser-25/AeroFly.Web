using AeroFly.Web.Domain.Entities;

namespace AeroFly.Web.Application.Common;

public interface IPasswordHasher
{
    string Hash(string plainTextPassword);
    bool Verify(string plainTextPassword, string passwordHash);
}

public interface ITokenSecurityService
{
    string GenerateOpaqueToken(int numBytes = 48);
    string GenerateSixDigitOtp();
    string ComputeSha256Hex(string rawValue);
    bool FixedTimeEqualsHex(string rawInput, string expectedSha256Hex);
}

public interface IJwtTokenService
{
    (string AccessToken, DateTime ExpiresAtUtc) GenerateAccessToken(User user);
    string GenerateRefreshToken();
}

public interface IEmailDomainValidator
{
    Task<bool> HasValidMxRecordAsync(string email, CancellationToken cancellationToken = default);
}

public sealed record BookingConfirmationEmailModel(
    int BookingId,
    string Pnr,
    string FlightNumber,
    string Route,
    DateTime DepartureTimeUtc,
    DateTime ArrivalTimeUtc,
    string SeatClass,
    decimal TotalPrice,
    string Currency,
    IReadOnlyList<(string FullName, string MaskedPassport, string SeatNumber)> Passengers
);

public sealed record PaymentReceiptEmailModel(
    int BookingId,
    string Pnr,
    string TransactionRef,
    decimal Amount,
    string Currency,
    string PaymentMethod,
    DateTime PaidAtUtc
);

public interface IEmailService
{
    Task SendConfirmationEmailAsync(string toEmail, string userName, string confirmLink);
    Task SendOtpEmailAsync(string toEmail, string userName, string otpCode);
    Task SendResetPasswordEmailAsync(string toEmail, string userName, string resetLink);
    Task SendBookingConfirmationEmailAsync(string toEmail, string userName, BookingConfirmationEmailModel booking);
    Task SendPaymentReceiptEmailAsync(string toEmail, string userName, PaymentReceiptEmailModel receipt);
}

public interface IAuditService
{
    Task LogAsync(
        int? actorUserId,
        string? actorEmail,
        string action,
        string entityName,
        string? entityId,
        object? details,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken = default);
}

public interface IRedisCacheService
{
    Task<T?> GetAsync<T>(string key, CancellationToken ct = default);
    Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken ct = default);
    Task<T> GetOrCreateAsync<T>(string key, Func<Task<T>> factory, TimeSpan ttl, CancellationToken ct = default);
    Task RemoveAsync(string key, CancellationToken ct = default);
    Task RemoveByPrefixAsync(string prefix, CancellationToken ct = default);
    Task<IAsyncDisposable?> TryAcquireDistributedLockAsync(string lockKey, TimeSpan expiry, CancellationToken ct = default);
}

public interface ICurrencyService
{
    Task<bool> IsSupportedCurrencyAsync(string currencyCode, CancellationToken ct = default);
    Task<(decimal ConvertedAmount, decimal ExchangeRate)> ConvertFromUsdAsync(decimal usdAmount, string targetCurrency, CancellationToken ct = default);
    long ToStripeMinorUnits(decimal amount, string currency);
    decimal FromStripeMinorUnits(long minorUnits, string currency);
}

public sealed record PaymentIntentResult(
    string PaymentIntentId,
    string ClientSecret,
    decimal Amount,
    string Currency,
    bool ReusedFromIdempotency
);

public sealed record StripeRefundResult(
    string StripeRefundId,
    string Status,
    decimal Amount,
    string Currency
);

public interface IStripePaymentService
{
    Task<PaymentIntentResult> CreateOrGetPaymentIntentAsync(
        int bookingId,
        int requestingUserId,
        string idempotencyKey,
        CancellationToken ct = default);

    Task<StripeRefundResult> ProcessRefundAsync(
        int bookingId,
        int requestingUserId,
        bool isAdminOrAgent,
        string reason,
        string idempotencyKey,
        CancellationToken ct = default);

    Task<bool> HandleWebhookAsync(string rawJson, string stripeSignature, CancellationToken ct = default);
}

public interface IBookingFulfillmentService
{
    Task FulfillPaidBookingAsync(int bookingId, string paymentIntentId);
}

public interface IPdfTicketService
{
    Task<byte[]> GenerateBoardingPassPdfAsync(int bookingId, int requestingUserId, bool isAdminOrAgent, CancellationToken ct = default);
}
