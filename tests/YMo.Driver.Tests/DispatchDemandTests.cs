using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.Enums;
using YMo_BE.Helpers;

namespace YMo.Driver.Tests;

public sealed class DispatchDemandTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-23T08:00:00Z");
    private const string Cell = "8965b566347ffff";

    private static DispatchTrip Trip(int minutesAgo, DispatchTripStatus status = DispatchTripStatus.Searching,
        VehicleType vehicle = VehicleType.Motorcycle, string cell = Cell) => new() {
        PickupCell = cell, VehicleType = vehicle, CreatedAt = Now.AddMinutes(-minutesAgo),
        DispatchAt = Now.AddMinutes(-minutesAgo), SearchUntil = Now.AddMinutes(1), Status = status
    };

    [Fact]
    public void Counts_only_recent_matching_pickups_and_live_searches()
    {
        var completed = Trip(10, DispatchTripStatus.Completed);
        var expired = Trip(15); expired.SearchUntil = Now;
        var scheduledDue = Trip(120); scheduledDue.DispatchAt = Now;
        var scheduledFuture = Trip(5); scheduledFuture.DispatchAt = Now.AddMinutes(10);
        var trips = new[] { Trip(1), completed, expired, scheduledDue, scheduledFuture,
            Trip(31, DispatchTripStatus.Completed), Trip(1, DispatchTripStatus.Cancelled),
            Trip(1, vehicle: VehicleType.Car), Trip(1, cell: "elsewhere"), Trip(-1) };
        var result = Assert.Single(DispatchDemandService.Counts(trips.AsQueryable(), [Cell], VehicleType.Motorcycle, Now));
        Assert.Equal(4, result.TripCount);
        Assert.Equal(2, result.WaitingCount);
        Assert.Equal(Cell, result.Id);
    }

    [Fact]
    public void Empty_demand_does_not_invent_cells_and_thirty_minute_boundary_is_inclusive()
    {
        Assert.Empty(DispatchDemandService.Counts(Array.Empty<DispatchTrip>().AsQueryable(), [Cell], VehicleType.Car, Now));
        var result = Assert.Single(DispatchDemandService.Counts(new[] {Trip(30, DispatchTripStatus.Unmatched)}.AsQueryable(), [Cell], VehicleType.Motorcycle, Now));
        Assert.Equal(1, result.TripCount);
        Assert.Equal(0, result.WaitingCount);
    }

    [Fact]
    public void Aggregation_translates_to_postgres_and_does_not_select_customer_coordinates_or_identity()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=demand_translation_only;Username=unused").Options);
        var sql = DispatchDemandService.Counts(db.DispatchTrips, [Cell], VehicleType.Motorcycle, Now).ToQueryString();
        Assert.Contains("GROUP BY", sql);
        Assert.Contains("count(*)", sql);
        Assert.DoesNotContain("CustomerSubject", sql);
        Assert.DoesNotContain("PickupLatitude", sql);
        Assert.DoesNotContain("DestinationLatitude", sql);
    }

    [Theory]
    [InlineData(double.NaN, 0)]
    [InlineData(91, 0)]
    [InlineData(0, 181)]
    public async Task Invalid_coordinates_are_rejected_before_database_access(double latitude, double longitude)
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().Options);
        var service = new DispatchDemandService(db, new DispatchGrid(), TimeProvider.System, Options.Create(new DispatchOptions {Enabled = true}));
        var error = await Assert.ThrowsAsync<BusinessException>(() => service.ReadAsync(Guid.NewGuid(), latitude, longitude, default));
        Assert.Equal(400, error.StatusCode);
    }
}
