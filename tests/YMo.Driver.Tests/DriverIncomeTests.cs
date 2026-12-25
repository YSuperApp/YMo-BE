using Xunit;
using YMo_BE.Dispatch;
using YMo_BE.Interfaces;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class DriverIncomeTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset Midnight = DateTimeOffset.Parse("2026-12-21T17:00:00Z");

    private async Task AddTrip(DriverAggregate driver, Guid sessionId, DateTimeOffset completedAt,
        TripAssignmentStatus status = TripAssignmentStatus.Completed, decimal? fee = 25000m, decimal amount = 100000m)
    {
        var trip = DispatchDatabaseTests.Trip();
        trip.Status = status == TripAssignmentStatus.Completed ? DispatchTripStatus.Completed :
            status == TripAssignmentStatus.Cancelled ? DispatchTripStatus.Cancelled : DispatchTripStatus.InProgress;
        trip.EndedAt = status == TripAssignmentStatus.InProgress ? null : completedAt;
        trip.UpdatedAt = completedAt;
        trip.Fare = new() {TripId = trip.Id, FareAmount = amount, CommissionAmount = fee};
        trip.Assignments.Add(new() {TripId = trip.Id, DriverId = driver.Profile.Id, DriverSessionId = sessionId,
            VehicleId = driver.Vehicle!.Id, AcceptedAt = TestData.Now, UpdatedAt = completedAt, Status = status,
            EndedAt = trip.EndedAt});
        await using var db = postgres.Context(); db.DispatchTrips.Add(trip); await db.SaveChangesAsync();
    }

    [Fact] public async Task IncomeUsesCompletionDayVietnamMidnightAndDriverOwnership()
    {
        var driver = await postgres.SeedAsync(); var other = await postgres.SeedAsync();
        var session = await new SessionHarness(postgres).Start(driver);
        var otherSession = await new SessionHarness(postgres).Start(other);
        await AddTrip(driver, session.SessionId, Midnight.AddTicks(-10));
        await AddTrip(driver, session.SessionId, Midnight, fee: 20000m);
        await AddTrip(driver, session.SessionId, Midnight.AddHours(2));
        await AddTrip(driver, session.SessionId, Midnight.AddDays(1));
        await AddTrip(driver, session.SessionId, Midnight.AddHours(1), TripAssignmentStatus.Cancelled);
        await AddTrip(driver, session.SessionId, Midnight.AddHours(1), TripAssignmentStatus.InProgress);
        await AddTrip(other, otherSession.SessionId, Midnight.AddHours(1));
        await using var db = postgres.Context();
        var income = await new DriverIncomeService(db, new TestClock(Midnight.AddHours(3))).TodayAsync(driver.Profile.Id, default);
        Assert.Equal(new DateOnly(2026, 12, 22), income.Date);
        Assert.Equal("Asia/Ho_Chi_Minh", income.TimeZone);
        Assert.Equal("155000", income.DriverIncomeAmount);
        var tomorrow = await new DriverIncomeService(db, new TestClock(Midnight.AddDays(1))).TodayAsync(driver.Profile.Id, default);
        Assert.Equal("75000", tomorrow.DriverIncomeAmount);
    }

    [Fact] public async Task NoTripsReturnsZeroAndMissingHistoricalFeeReturnsUnavailable()
    {
        var driver = await postgres.SeedAsync(); var session = await new SessionHarness(postgres).Start(driver);
        await using var db = postgres.Context();
        var service = new DriverIncomeService(db, new TestClock(Midnight.AddHours(3)));
        Assert.Equal("0", (await service.TodayAsync(driver.Profile.Id, default)).DriverIncomeAmount);
        await AddTrip(driver, session.SessionId, Midnight.AddHours(1), fee: null);
        Assert.Null((await service.TodayAsync(driver.Profile.Id, default)).DriverIncomeAmount);
    }

    [Fact] public async Task IncomeAccumulatesAcrossReceivingSessionsWithExactMoney()
    {
        var driver = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var first = await h.Start(driver);
        await AddTrip(driver, first.SessionId, Midnight.AddHours(1), fee: 1m, amount: 999999999999999999m);
        await h.Run(s => s.StopAsync(driver.Profile.Id, new(first.SessionId), default));
        var next = await h.Start(driver);
        await AddTrip(driver, next.SessionId, Midnight.AddHours(2), fee: 0m, amount: 2m);
        await using var db = postgres.Context();
        var income = await new DriverIncomeService(db, new TestClock(Midnight.AddHours(3))).TodayAsync(driver.Profile.Id, default);
        Assert.Equal("1000000000000000000", income.DriverIncomeAmount);
    }
}
