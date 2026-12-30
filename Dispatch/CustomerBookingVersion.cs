namespace YMo_BE.Dispatch;

public static class CustomerBookingVersion
{
    // Call only on a committed customer-visible state transition, while holding the trip row lock.
    // Legacy bookings intentionally keep BookingVersion = 0.
    public static void Advance(DispatchTrip trip)
    {
        if (trip.BookingQuoteNonce is not null) trip.BookingVersion = checked(trip.BookingVersion + 1);
    }
}
