namespace AeroFly.Web.Application.DTOs.Bookings;

public sealed record BookingPassengerInput(
    int? SavedTravelerId,
    string FullName,
    string PassportNumber,
    DateOnly DateOfBirth,
    string? PhoneNumber,
    string SeatNumber
);

public sealed record CreateBookingRequest(
    int FlightId,
    int ClassId,
    string Currency,
    string? CouponCode,
    int PointsToRedeem,
    IReadOnlyList<BookingPassengerInput> Passengers
);

public sealed record ModifyBookingPassengerSeat(
    int PassengerId,
    string NewSeatNumber
);

public sealed record ModifyBookingRequest(
    IReadOnlyList<ModifyBookingPassengerSeat> SeatChanges
);

public sealed record BookingPassengerDto(
    int PassengerId,
    string FullName,
    string MaskedPassport,
    DateOnly DateOfBirth,
    string SeatClass,
    string? SeatNumber,
    string? TicketNumber
);

public sealed record BookingSummaryDto(
    int BookingId,
    string Pnr,
    string FlightNumber,
    string DepartureIata,
    string ArrivalIata,
    DateTime DepartureTimeUtc,
    DateTime BookingDateUtc,
    int PassengerCount,
    decimal TotalPrice,
    string Currency,
    string Status,
    string PaymentStatus
);

public sealed record BookingDetailsDto(
    int BookingId,
    string Pnr,
    DateTime BookingDateUtc,
    string Status,
    decimal SubtotalPrice,
    decimal CouponDiscountAmount,
    decimal PointsDiscountAmount,
    decimal TotalPrice,
    string Currency,
    int PointsUsed,
    string FlightNumber,
    string DepartureAirport,
    string DepartureIata,
    string ArrivalAirport,
    string ArrivalIata,
    DateTime DepartureTimeUtc,
    DateTime ArrivalTimeUtc,
    string PaymentStatus,
    DateTime? ConfirmedAtUtc,
    DateTime? CancelledAtUtc,
    IReadOnlyList<BookingPassengerDto> Passengers
);

public sealed record BookingReceiptDto(
    int BookingId,
    string Pnr,
    string TransactionRef,
    decimal SubtotalPrice,
    decimal CouponDiscountAmount,
    decimal PointsDiscountAmount,
    decimal AmountPaid,
    string Currency,
    string PaymentMethod,
    string PaymentStatus,
    DateTime PaidAtUtc,
    string FlightNumber,
    string Route,
    DateTime DepartureTimeUtc,
    IReadOnlyList<BookingPassengerDto> Passengers
);
