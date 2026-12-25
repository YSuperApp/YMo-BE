using YMo_BE.Entities;
using YMo_BE.Enums;

namespace YMo_BE.Dispatch;

// A quote-bound customer booking requests an exact service class. Legacy trips
// retain their existing VehicleType-only behavior (no quote nonce/seat class).
public static class DispatchVehicleClass
{
    private static bool TryRequiredSeats(DispatchTrip trip, out int? seats)
    {
        seats = null;
        if (trip.VehicleType is not (VehicleType.Motorcycle or VehicleType.Car)) return false;
        if (trip.BookingQuoteNonce is null) return true;
        if (trip.VehicleType == VehicleType.Motorcycle) return trip.SeatCount == 0;
        if (trip.SeatCount is not (4 or 7)) return false;
        seats = trip.SeatCount;
        return true;
    }

    // Keep the H3 shortlist filtered before the bounded Google matrix request.
    public static IQueryable<DriverVehicle> Filter(IQueryable<DriverVehicle> vehicles, DispatchTrip trip)
    {
        if (!TryRequiredSeats(trip, out var seats)) return vehicles.Where(_ => false);
        var type = trip.VehicleType;
        var matching = vehicles.Where(v => v.VehicleType == type);
        return seats is int required ? matching.Where(v => v.SeatCount == required) : matching;
    }

    // Repeat inside the existing DriverProfiles -> DispatchTrips lock path,
    // because the approved vehicle/class may change after the shortlist/offer.
    public static bool Matches(DispatchTrip trip, DriverVehicle? vehicle) =>
        vehicle is not null && TryRequiredSeats(trip, out var seats) &&
        vehicle.VehicleType == trip.VehicleType &&
        (seats is null || vehicle.SeatCount == seats);
}
