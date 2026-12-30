using Microsoft.EntityFrameworkCore;
using Xunit;
using YMo_BE.Data;
using YMo_BE.Dispatch;

namespace YMo.Driver.Tests;

public sealed class TripSchemaTests
{
    [Fact]
    public void Offer_includes_net_income_and_keeps_pickup_metrics_separate()
    {
        var trip = new DispatchTrip {
            Id = Guid.NewGuid(), DistanceMeters = 8500, DurationSeconds = 1320, PassengerNote = "Meet at gate",
            Fare = new TripFare { FareAmount = 60000, CommissionAmount = 12000, PlatformSubsidyAmount = 5000 }
        };
        var notice = new DriverTripNotice(Guid.NewGuid(), trip.Id, Guid.NewGuid(), DateTimeOffset.UtcNow.AddSeconds(20), 240, 1200);
        var offer = DriverDispatchService.Map(notice, trip);
        Assert.Equal(48000m, offer.DriverIncomeAmount);
        Assert.Equal(1200, offer.PickupDistanceMeters);
        Assert.Equal(8500, offer.DistanceMeters);
        Assert.Equal(1320, offer.DurationSeconds);
        Assert.Equal(trip.PassengerNote, offer.PassengerNote);
        Assert.Equal(notice.ExpiresAt, offer.ExpiresAt);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(60000, null)]
    [InlineData(null, 12000)]
    [InlineData(0, 0)]
    public void Offer_never_invents_missing_income(int? fare, int? commission)
    {
        var trip = new DispatchTrip {Fare = new TripFare {FareAmount = fare, CommissionAmount = commission}};
        var notice = new DriverTripNotice(Guid.NewGuid(), trip.Id, Guid.NewGuid(), DateTimeOffset.UtcNow.AddSeconds(20), 240, 1200);
        Assert.Equal(fare.HasValue && commission.HasValue ? (decimal?)(fare.Value - commission.Value) : null,
            DriverDispatchService.Map(notice, trip).DriverIncomeAmount);
    }

    private static AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseNpgsql("Host=127.0.0.1;Database=trip_schema_only;Username=unused").Options);

    [Fact]
    public void Normalized_tables_separate_customer_driver_and_money()
    {
        using var db = Context();
        var trip = db.Model.FindEntityType(typeof(DispatchTrip))!;
        foreach (var removed in new[] {"DriverId", "DriverSessionId", "AssignedAt", "CompletedAt", "Payment"})
            Assert.Null(trip.FindProperty(removed));
        Assert.NotNull(trip.FindProperty("TripCode"));
        Assert.NotNull(trip.FindProperty("DistanceMeters"));
        Assert.NotNull(trip.FindProperty("EndedAt"));
        foreach (var type in new[] {typeof(TripAssignment), typeof(TripFare), typeof(FareRateTier)})
            Assert.NotNull(db.Model.FindEntityType(type));
        var fare = db.Model.FindEntityType(typeof(TripFare))!;
        Assert.Equal("TripId", Assert.Single(fare.FindPrimaryKey()!.Properties).Name);
        Assert.Equal(18, fare.FindProperty("FareAmount")!.GetPrecision());
        Assert.Equal(0, fare.FindProperty("FareAmount")!.GetScale());
        foreach (var forbidden in new[] {"BaseFare", "DriverDiscount", "CustomerPayableAmount", "DriverEarningAmount", "PricingSnapshot"})
            Assert.Null(fare.FindProperty(forbidden));
    }

    [Fact]
    public void Assignments_have_active_trip_driver_and_completed_uniqueness()
    {
        using var db = Context();
        var assignment = db.Model.FindEntityType(typeof(TripAssignment))!;
        foreach (var field in new[] {"TripId", "DriverId"})
            Assert.Contains(assignment.GetIndexes(), index => index.IsUnique && index.Properties.Single().Name == field && index.GetFilter() == "\"EndedAt\" IS NULL");
        Assert.Contains(assignment.GetIndexes(), index => index.IsUnique && index.Properties.Single().Name == "TripId" && index.GetFilter() == "\"Status\" = 3");
        Assert.Null(assignment.FindProperty("FareAmount"));
        Assert.Null(assignment.FindProperty("PickupLabel"));
    }

    [Fact]
    public void Existing_wire_enum_numbers_are_preserved()
    {
        Assert.Equal(0, (int)DispatchTripStatus.Searching);
        Assert.Equal(2, (int)DispatchTripStatus.Arrived);
        Assert.Equal(4, (int)DispatchTripStatus.Completed);
        Assert.Equal(5, (int)DispatchTripStatus.Cancelled);
        Assert.Equal(6, (int)DispatchTripStatus.Unmatched);
        Assert.Equal(0, (int)DispatchPayment.Cash);
        Assert.Equal(1, (int)DispatchPayment.Online);
    }
}
