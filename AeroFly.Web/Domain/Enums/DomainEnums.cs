namespace AeroFly.Web.Domain.Enums;

public enum UserRole
{
    Customer = 1,
    Agent = 2,
    Admin = 3,
    SuperAdmin = 4
}

public enum FlightStatus
{
    Scheduled = 1,
    Delayed = 2,
    Cancelled = 3,
    Completed = 4
}

public enum BookingStatus
{
    Pending = 1,
    Confirmed = 2,
    Cancelled = 3,
    Completed = 4,
    Refunded = 5
}

public enum PaymentStatus
{
    Pending = 1,
    Completed = 2,
    Failed = 3,
    Refunded = 4
}

public enum PaymentMethod
{
    CreditCard = 1,
    DebitCard = 2,
    RewardPoints = 3
}

public enum RefundStatus
{
    Requested = 1,
    Processing = 2,
    Succeeded = 3,
    Failed = 4,
    Rejected = 5
}

public enum SeatStatus
{
    Available = 1,
    Reserved = 2,
    Booked = 3,
    Blocked = 4
}

public enum CouponDiscountType
{
    Percentage = 1,
    FixedAmount = 2
}

public enum PointsTransactionType
{
    Earned = 1,
    Redeemed = 2,
    Refunded = 3,
    Expired = 4,
    AdminAdjustment = 5
}
