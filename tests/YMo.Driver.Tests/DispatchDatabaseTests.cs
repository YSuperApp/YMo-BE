using Microsoft.EntityFrameworkCore;
using Xunit;
using YMo_BE.Dispatch;

namespace YMo.Driver.Tests;

public sealed class DispatchDatabaseTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact] public async Task OneActiveTripPerDriverIsEnforcedWithoutOfferTable()
    {
        var driver = await postgres.SeedAsync(); var session = await new SessionHarness(postgres).Start(driver);
        await using var db = postgres.Context();
        Assert.Null(db.Model.FindEntityType("YMo_BE.Dispatch.DispatchOffer"));
        DispatchTrip Assigned() { var t=Trip(); t.Assignments.Add(new TripAssignment {TripId=t.Id, DriverId=driver.Profile.Id,
            VehicleId=driver.Vehicle!.Id, DriverSessionId=session.SessionId, AcceptanceType=TripAcceptanceType.Manual,
            AcceptedAt=TestData.Now, UpdatedAt=TestData.Now}); t.Status=DispatchTripStatus.Assigned; return t; }
        db.DispatchTrips.Add(Assigned()); await db.SaveChangesAsync();
        db.DispatchTrips.Add(Assigned());
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    internal static DispatchTrip Trip() => new() { CustomerIssuer = "test", CustomerSubject = Guid.NewGuid().ToString("N"), RequestId = Guid.NewGuid(),
        PickupLatitude = 10.7769, PickupLongitude = 106.7009, DestinationLatitude = 10.7901, DestinationLongitude = 106.6809,
        PickupLabel = "Điểm đón", DestinationLabel = "Điểm trả", PickupCell = new DispatchGrid().Cell(10.7769, 106.7009, 9),
        VehicleType = YMo_BE.Enums.VehicleType.Motorcycle, CreatedAt = TestData.Now, DispatchAt = TestData.Now, NextAttemptAt = TestData.Now, SearchUntil = TestData.Now.AddMinutes(3) };
}
