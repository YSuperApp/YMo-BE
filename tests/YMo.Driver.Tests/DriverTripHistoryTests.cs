using Xunit;
using YMo_BE.Dispatch;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class DriverTripHistoryTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset Midnight = DateTimeOffset.Parse("2026-12-21T17:00:00Z");
    private async Task<TripAssignment> Add(DriverAggregate driver, Guid sessionId, DateTimeOffset end,
        TripAssignmentStatus status = TripAssignmentStatus.Completed, decimal? fare = 100000m)
    {
        var trip = DispatchDatabaseTests.Trip();
        trip.Status = status == TripAssignmentStatus.Cancelled ? DispatchTripStatus.Cancelled :
            status == TripAssignmentStatus.Completed ? DispatchTripStatus.Completed : DispatchTripStatus.InProgress;
        trip.EndedAt = status == TripAssignmentStatus.InProgress ? null : end; trip.UpdatedAt = end;
        trip.DistanceMeters = 1500;
        trip.Fare = new() {TripId = trip.Id, FareAmount = fare, CommissionAmount = fare is null ? null : 25000m};
        var assignment = new TripAssignment {TripId = trip.Id, DriverId = driver.Profile.Id, DriverSessionId = sessionId,
            VehicleId = driver.Vehicle!.Id, Status = status, AcceptedAt = TestData.Now, UpdatedAt = end,
            EndedAt = trip.EndedAt, CancellationReason = status == TripAssignmentStatus.Cancelled ? "Driver cancelled" : null};
        trip.Assignments.Add(assignment);
        await using var db = postgres.Context(); db.DispatchTrips.Add(trip); await db.SaveChangesAsync();
        return assignment;
    }

    [Fact] public async Task DriverOwnershipAssignmentStatusAndCustomerFareArePreserved()
    {
        var driver = await postgres.SeedAsync(); var other = await postgres.SeedAsync();
        var session = await new SessionHarness(postgres).Start(driver);
        var otherSession = await new SessionHarness(postgres).Start(other);
        var cancelled = await Add(driver, session.SessionId, Midnight, TripAssignmentStatus.Cancelled);
        await Add(driver, session.SessionId, Midnight.AddHours(2), TripAssignmentStatus.InProgress);
        await Add(other, otherSession.SessionId, Midnight.AddHours(1));
        await using var db = postgres.Context();
        // The same trip is later completed by somebody else; this driver's assignment stays cancelled.
        var trip = await db.DispatchTrips.FindAsync(cancelled.TripId); trip!.Status = DispatchTripStatus.Completed;
        db.TripAssignments.Add(new() {TripId = trip.Id, DriverId = other.Profile.Id, DriverSessionId = otherSession.SessionId,
            Status = TripAssignmentStatus.Completed, AcceptedAt = Midnight, EndedAt = Midnight.AddHours(1), UpdatedAt = Midnight.AddHours(1)});
        await db.SaveChangesAsync();
        var result = await new DriverTripHistoryService(db).ReadAsync(driver.Profile.Id, new(), default);
        var item = Assert.Single(result.Items);
        Assert.Equal(cancelled.Id, item.Id); Assert.Equal("cancelled", item.Status);
        Assert.Equal("Driver cancelled", item.CancellationReason);
        Assert.Equal("100000", item.FareAmount); Assert.Equal(1500, item.DistanceMeters);
        Assert.Equal(1, result.TotalCount); Assert.False(result.HasMore);
    }

    [Fact] public async Task DateAndStatusFilterBeforePaginationUseVietnamCompletionDay()
    {
        var driver = await postgres.SeedAsync(); var session = await new SessionHarness(postgres).Start(driver);
        await Add(driver, session.SessionId, Midnight.AddTicks(-10));
        var first = await Add(driver, session.SessionId, Midnight);
        await Add(driver, session.SessionId, Midnight.AddHours(1), TripAssignmentStatus.Cancelled);
        await Add(driver, session.SessionId, Midnight.AddDays(1));
        await using var db = postgres.Context(); var service = new DriverTripHistoryService(db);
        var filtered = await service.ReadAsync(driver.Profile.Id, new() {Date = "2026-12-22", Status = "completed", PageSize = 1}, default);
        Assert.Equal(first.Id, Assert.Single(filtered.Items).Id); Assert.Equal(1, filtered.TotalCount); Assert.False(filtered.HasMore);
        var all = await service.ReadAsync(driver.Profile.Id, new() {Date = "2026-12-22"}, default);
        Assert.Equal(2, all.Items.Count); Assert.Equal("cancelled", all.Items[0].Status);
        Assert.Equal(Midnight, all.Items[1].EndedAt);
    }

    [Fact] public async Task PagesHaveStableOrderingNoOverlapAndPreserveMissingFare()
    {
        var driver = await postgres.SeedAsync(); var session = await new SessionHarness(postgres).Start(driver);
        await Add(driver, session.SessionId, Midnight, fare: null);
        await Add(driver, session.SessionId, Midnight, fare: 999999999999999999m);
        await Add(driver, session.SessionId, Midnight.AddHours(1));
        await using var db = postgres.Context(); var service = new DriverTripHistoryService(db);
        var first = await service.ReadAsync(driver.Profile.Id, new() {PageSize = 2}, default);
        var second = await service.ReadAsync(driver.Profile.Id, new() {Page = 2, PageSize = 2}, default);
        Assert.True(first.HasMore); Assert.False(second.HasMore); Assert.Equal(3, first.TotalCount);
        var items = first.Items.Concat(second.Items).ToArray();
        Assert.Equal(3, items.Select(x => x.Id).Distinct().Count());
        Assert.Contains(items, x => x.FareAmount is null);
        Assert.Contains(items, x => x.FareAmount == "999999999999999999");
        Assert.Equal(first.Items.Select(x => x.Id), (await service.ReadAsync(driver.Profile.Id, new() {PageSize = 2}, default)).Items.Select(x => x.Id));
        Assert.Empty((await service.ReadAsync(driver.Profile.Id, new() {Page = 3, PageSize = 2}, default)).Items);
    }

    [Theory]
    [InlineData(0, 20, "all", null)]
    [InlineData(10001, 20, "all", null)]
    [InlineData(1, 51, "all", null)]
    [InlineData(1, 0, "all", null)]
    [InlineData(1, 20, "active", null)]
    [InlineData(1, 20, "all", "2026-02-30")]
    [InlineData(1, 20, "all", "2026-1-1")]
    public async Task InvalidFiltersAreRejected(int page, int size, string status, string? date)
    {
        await using var db = postgres.Context();
        var error = await Assert.ThrowsAsync<BusinessException>(() => new DriverTripHistoryService(db).ReadAsync(Guid.NewGuid(),
            new() {Page = page, PageSize = size, Status = status, Date = date}, default));
        Assert.Equal(400, error.StatusCode);
    }
}
