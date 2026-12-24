using Xunit;
using YMo_BE.Dispatch;
using YMo_BE.Entities;
using YMo_BE.Enums;

namespace YMo.Driver.Tests;

public sealed class DispatchVehicleClassTests
{
    [Theory]
    [InlineData(VehicleType.Car, 4, VehicleType.Car, 4, true)]
    [InlineData(VehicleType.Car, 4, VehicleType.Car, 7, false)]
    [InlineData(VehicleType.Car, 4, VehicleType.Car, 5, false)]
    [InlineData(VehicleType.Car, 4, VehicleType.Car, null, false)]
    [InlineData(VehicleType.Car, 7, VehicleType.Car, 7, true)]
    [InlineData(VehicleType.Car, 7, VehicleType.Car, 4, false)]
    [InlineData(VehicleType.Car, 7, VehicleType.Car, 8, false)]
    [InlineData(VehicleType.Car, 7, VehicleType.Motorcycle, 2, false)]
    [InlineData(VehicleType.Motorcycle, 0, VehicleType.Motorcycle, 2, true)]
    [InlineData(VehicleType.Motorcycle, 0, VehicleType.Motorcycle, 3, true)]
    [InlineData(VehicleType.Motorcycle, 0, VehicleType.Car, 4, false)]
    [InlineData(VehicleType.Car, null, VehicleType.Car, 4, false)]
    [InlineData(VehicleType.Car, 5, VehicleType.Car, 5, false)]
    [InlineData(VehicleType.Motorcycle, 4, VehicleType.Motorcycle, 2, false)]
    public void QuoteBoundSelectionAgreesBetweenShortlistAndLockedEligibility(
        VehicleType requested, int? requestedSeats, VehicleType actual, int? actualSeats, bool expected)
    {
        var trip = new DispatchTrip { VehicleType = requested, SeatCount = requestedSeats, BookingQuoteNonce = Guid.NewGuid() };
        var vehicle = new DriverVehicle { VehicleType = actual, SeatCount = actualSeats };
        Assert.Equal(expected, DispatchVehicleClass.Matches(trip, vehicle));
        Assert.Equal(expected, DispatchVehicleClass.Filter(new[] { vehicle }.AsQueryable(), trip).Any());
    }

    [Theory]
    [InlineData(VehicleType.Car, VehicleType.Car, 5, true)]
    [InlineData(VehicleType.Car, VehicleType.Car, 7, true)]
    [InlineData(VehicleType.Car, VehicleType.Motorcycle, 2, false)]
    [InlineData(VehicleType.Motorcycle, VehicleType.Motorcycle, 2, true)]
    public void LegacySelectionRemainsVehicleTypeOnly(VehicleType requested, VehicleType actual, int actualSeats, bool expected)
    {
        var trip = new DispatchTrip { VehicleType = requested };
        var vehicle = new DriverVehicle { VehicleType = actual, SeatCount = actualSeats };
        Assert.Equal(expected, DispatchVehicleClass.Matches(trip, vehicle));
        Assert.Equal(expected, DispatchVehicleClass.Filter(new[] { vehicle }.AsQueryable(), trip).Any());
    }

    [Fact]
    public void MissingVehicleCannotMatch() =>
        Assert.False(DispatchVehicleClass.Matches(new DispatchTrip { VehicleType = VehicleType.Car, SeatCount = 4, BookingQuoteNonce = Guid.NewGuid() }, null));
}
