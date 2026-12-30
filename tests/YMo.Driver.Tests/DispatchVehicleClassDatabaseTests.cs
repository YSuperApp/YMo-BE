using Microsoft.EntityFrameworkCore;
using Xunit;
using YMo_BE.Dispatch;
using YMo_BE.Enums;
using YMo_BE.Helpers;

namespace YMo.Driver.Tests;

public sealed class DispatchVehicleClassDatabaseTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task ExactCarClassIsFilteredInsideTheCorrelatedPostgresShortlist()
    {
        var four = await postgres.SeedAsync(d => { d.Vehicle!.VehicleType = VehicleType.Car; d.Vehicle.SeatCount = 4; });
        var seven = await postgres.SeedAsync(d => { d.Vehicle!.VehicleType = VehicleType.Car; d.Vehicle.SeatCount = 7; });
        var five = await postgres.SeedAsync(d => { d.Vehicle!.VehicleType = VehicleType.Car; d.Vehicle.SeatCount = 5; });
        var bike = await postgres.SeedAsync();
        var ids = new[] { four.Profile.Id, seven.Profile.Id, five.Profile.Id, bike.Profile.Id };
        await using var db = postgres.Context();
        foreach (var (seat, expected) in new[] { (4, four.Profile.Id), (7, seven.Profile.Id) })
        {
            var trip = new DispatchTrip { VehicleType = VehicleType.Car, SeatCount = seat, BookingQuoteNonce = Guid.NewGuid() };
            var matchingVehicles = DispatchVehicleClass.Filter(db.DriverVehicles, trip);
            var matching = await db.DriverProfiles.AsNoTracking()
                .Where(d => ids.Contains(d.Id) && matchingVehicles.Any(v => v.DriverId == d.Id && v.Status == VehicleStatus.Approved))
                .Select(d => d.Id).ToArrayAsync();
            Assert.Equal(expected, Assert.Single(matching));
        }
    }

    [Fact]
    public async Task VehicleClassChangedAfterOfferCannotBeAssigned()
    {
        var h = new DispatchTestHarness(postgres);
        // Isolated test only: focus on vehicle class, not the inspection fixture.
        h.Sessions.Settings.RequireCarInspection = false;
        var driver = await postgres.SeedAsync(d => { d.Vehicle!.VehicleType = VehicleType.Car; d.Vehicle.SeatCount = 4; });
        var session = await h.Sessions.Start(driver);
        await h.Run(s => s.LocationAsync(driver.Profile.Id,
            new(session.SessionId, 10.7769, 106.7009, 10, h.Sessions.Clock.Now), default));

        var trip = DispatchDatabaseTests.Trip();
        trip.VehicleType = VehicleType.Car;
        trip.SeatCount = 4;
        trip.BookingQuoteNonce = Guid.NewGuid();
        trip.BookingRequestHash = new string('A', 64);
        trip.BookingTariffVersion = "test-only";
        trip.BookingVersion = 1;
        trip.DistanceMeters = 1000;
        trip.DurationSeconds = 300;
        trip.Fare = new TripFare { TripId = trip.Id, FareAmount = 28000, PaymentMethod = DispatchPayment.Cash };
        await using (var db = postgres.Context())
        {
            db.DispatchTrips.Add(trip);
            await db.SaveChangesAsync();
        }

        Assert.NotNull(await h.Run(s => s.TryOfferAsync(trip.Id, new(driver.Profile.Id, 100, 500), default)));
        await using (var db = postgres.Context())
        {
            await db.DriverVehicles.Where(v => v.DriverId == driver.Profile.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(v => v.SeatCount, (int?)7));
        }
        var error = await Assert.ThrowsAsync<BusinessException>(
            () => h.Run(s => s.AcceptAsync(driver.Profile.Id, trip.Id, default)));
        Assert.Equal("DRIVER_UNAVAILABLE", error.Code);
        await using (var db = postgres.Context())
        {
            Assert.False(await db.TripAssignments.AnyAsync(a => a.TripId == trip.Id));
            Assert.Equal(DispatchTripStatus.Searching, (await db.DispatchTrips.SingleAsync(t => t.Id == trip.Id)).Status);
        }
    }
}
