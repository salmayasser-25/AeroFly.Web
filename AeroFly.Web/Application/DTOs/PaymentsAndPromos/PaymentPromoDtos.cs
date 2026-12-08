namespace AeroFly.Web.Application.DTOs.PaymentsAndPromos;

public sealed record CreatePaymentIntentRequest(
    int BookingId
);

public sealed record RefundRequest(
    string Reason
);

public sealed record RefundDto(
    int RefundId,
    int BookingId,
    string Pnr,
    decimal Amount,
    string Currency,
    string Reason,
    string Status,
    string? StripeRefundId,
    DateTime RequestedAtUtc,
    DateTime? ProcessedAtUtc
);

public sealed record ValidateCouponRequest(
    string Code,
    decimal OrderSubtotalUsd
);

public sealed record CouponValidationResponse(
    string Code,
    string DiscountType,
    decimal DiscountValue,
    decimal EstimatedDiscountUsd,
    DateTime ValidUntilUtc
);

public sealed record RedeemPointsRequest(
    int BookingId,
    int PointsToUse
);

public sealed record PointsTransactionDto(
    int TransId,
    int Points,
    string Type,
    DateTime DateUtc,
    string Description
);

public sealed record RewardAccountDto(
    int PointsBalance,
    decimal EquivalentUsdValue,
    IReadOnlyList<PointsTransactionDto> Transactions
);
