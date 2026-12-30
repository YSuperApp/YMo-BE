using YMo_BE.Dispatch;
using YMo_BE.Helpers;

namespace YMo_BE.Services.Customers;

/// <summary>Cash is collected by the assigned driver before completing a YMo User booking.
/// This transition is part of the existing authoritative completion transaction.</summary>
public static class CustomerCashPayment
{
    public static void ConfirmOnCompletion(DispatchTrip trip, DateTimeOffset completedAt)
    {
        // Legacy driver-side bookings and future online methods retain their existing rules.
        if (trip.BookingQuoteNonce is null || trip.Fare is not { PaymentMethod: DispatchPayment.Cash } fare)
            return;
        if (trip.Status != DispatchTripStatus.Completed)
            throw new InvalidOperationException("Cash confirmation requires completion.");
        if (fare.PaymentStatus == TripPaymentStatus.Paid && fare.PaidAt is not null)
            return;
        if (fare.PaymentStatus != TripPaymentStatus.Pending || fare.PaidAt is not null)
            throw new BusinessException("TRIP_PAYMENT_STATE_INVALID", "Trạng thái thu tiền mặt không hợp lệ.", 409);
        fare.PaymentStatus = TripPaymentStatus.Paid;
        fare.PaidAt = completedAt;
    }
}
