using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;
using YMo_BE.Dispatch;
using YMo_BE.Enums;

namespace YMo.Driver.Tests;

public sealed class TripSchemaDatabaseTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Driver_cancellation_keeps_booking_and_fare_then_another_driver_completes()
    {
        var h = new DispatchTestHarness(postgres);
        var first = await h.Online(); var second = await h.Online();
        var trip = await h.Book(DispatchTestHarness.Request() with {Payment = DispatchPayment.Online});
        await using (var paymentDb = postgres.Context())
        {
            var fare = await paymentDb.TripFares.SingleAsync(x => x.TripId == trip.Id);
            fare.PaymentStatus = TripPaymentStatus.Paid; fare.PaidAt = TestData.Now;
            await paymentDb.SaveChangesAsync();
        }
        Assert.NotNull(await h.Run(s => s.TryOfferAsync(trip.Id, new(first.DriverId, 60, 300), default)));
        await h.Run(s => s.AcceptAsync(first.DriverId, trip.Id, default));
        await h.Run(s => s.TransitionAsync(first.DriverId, trip.Id, DispatchTripStatus.Cancelled, default));
        await h.Run(s => s.TransitionAsync(first.DriverId, trip.Id, DispatchTripStatus.Cancelled, default));
        Assert.Null((await h.Run(s => s.StateAsync(first.DriverId, default))).Trip);
        Assert.Null(await h.Run(s => s.TryOfferAsync(trip.Id, new(first.DriverId, 60, 300), default)));
        Assert.NotNull(await h.Run(s => s.TryOfferAsync(trip.Id, new(second.DriverId, 90, 450), default)));
        await h.Run(s => s.AcceptAsync(second.DriverId, trip.Id, default));
        var arrived = await h.Run(s => s.TransitionAsync(second.DriverId, trip.Id, DispatchTripStatus.Arrived, default));
        Assert.Equal(DispatchTripStatus.Arrived, arrived.Status);
        await h.Run(s => s.TransitionAsync(second.DriverId, trip.Id, DispatchTripStatus.InProgress, default));
        await h.Run(s => s.TransitionAsync(second.DriverId, trip.Id, DispatchTripStatus.Completed, default));
        // Retried cancellation of an older assignment cannot undo the next driver's completion.
        await h.Run(s => s.TransitionAsync(first.DriverId, trip.Id, DispatchTripStatus.Cancelled, default));
        await using var db = postgres.Context();
        var stored = await db.DispatchTrips.Include(x => x.Assignments).SingleAsync(x => x.Id == trip.Id);
        Assert.Equal(DispatchTripStatus.Completed, stored.Status);
        Assert.Equal(2, stored.Assignments.Count);
        var cancelled = Assert.Single(stored.Assignments, x => x.DriverId == first.DriverId);
        Assert.Equal(TripAssignmentStatus.Cancelled, cancelled.Status);
        Assert.Equal(TripCancellationActor.Driver, cancelled.CancelledBy);
        Assert.NotNull(cancelled.EndedAt);
        var completed = Assert.Single(stored.Assignments, x => x.DriverId == second.DriverId);
        Assert.Equal(TripAssignmentStatus.Completed, completed.Status);
        Assert.NotNull(completed.VehicleId);
        Assert.Equal(TripAcceptanceType.Manual, completed.AcceptanceType);
        Assert.Equal(DispatchPayment.Online, stored.Fare!.PaymentMethod);
        Assert.Equal(TripPaymentStatus.Paid, stored.Fare.PaymentStatus);
        Assert.Equal(100000m, stored.Fare.FareAmount); Assert.NotNull(stored.Fare.SettledAt);
        Assert.Equal(1, await db.TripFares.CountAsync(x => x.TripId == trip.Id));
        var paidDriverWallet = await db.DriverWallets.SingleAsync(x => x.DriverId == second.DriverId);
        Assert.Equal(75000m, paidDriverWallet.Balance);
        Assert.All(await db.DriverWalletTransactions.Where(x => x.TripId == trip.Id).ToArrayAsync(),
            entry => Assert.Equal(paidDriverWallet.Id, entry.WalletId));
    }

    [Fact]
    public async Task Customer_cancellation_ends_accepted_assignment_and_pending_fare()
    {
        var h = new DispatchTestHarness(postgres); var driver = await h.Online(); var trip = await h.Book();
        await h.Run(s => s.TryOfferAsync(trip.Id, new(driver.DriverId, 60, 300), default));
        await h.Run(s => s.AcceptAsync(driver.DriverId, trip.Id, default));
        await using var db = postgres.Context();
        var booking = new DispatchBookingService(db, new(), h.Sessions.Clock, Options.Create(h.Settings), h.Events, h.Inbox);
        await booking.CancelAsync(h.Owner, trip.Id, default);
        await booking.CancelAsync(h.Owner, trip.Id, default);
        var assignment = await db.TripAssignments.SingleAsync(x => x.TripId == trip.Id);
        Assert.Equal(TripAssignmentStatus.Cancelled, assignment.Status);
        Assert.Equal(TripCancellationActor.Customer, assignment.CancelledBy);
        Assert.Equal(TripPaymentStatus.Cancelled, (await db.TripFares.SingleAsync(x => x.TripId == trip.Id)).PaymentStatus);
        Assert.Null((await h.Run(s => s.StateAsync(driver.DriverId, default))).Trip);
    }

    [Fact]
    public async Task Active_rate_chain_rejects_gaps_overlaps_and_a_finite_last_tier()
    {
        await using var db = postgres.Context();
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            db.FareRateTiers.AddRange(Tier(0, 1000), Tier(1000, null));
            await db.SaveChangesAsync(); await tx.CommitAsync();
        }
        var last = await db.FareRateTiers.SingleAsync(x => x.VehicleType == VehicleType.Car && x.FromDistanceMeters == 1000);
        foreach (var invalid in new[] {(From: 1200, To: (int?)null), (From: 800, To: (int?)null), (From: 1000, To: (int?)2000)})
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            last.FromDistanceMeters = invalid.From; last.ToDistanceMeters = invalid.To;
            await db.SaveChangesAsync();
            var error = await Assert.ThrowsAsync<PostgresException>(() => tx.CommitAsync());
            Assert.Equal("23514", error.SqlState);
            await tx.DisposeAsync(); db.ChangeTracker.Clear();
            last = await db.FareRateTiers.SingleAsync(x => x.Id == last.Id);
        }
        // Multiple edits are allowed if the final chain is continuous at commit.
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            var first = await db.FareRateTiers.SingleAsync(x => x.VehicleType == VehicleType.Car && x.FromDistanceMeters == 0);
            first.ToDistanceMeters = 1500; last.FromDistanceMeters = 1500;
            await db.SaveChangesAsync(); await tx.CommitAsync();
        }
    }

    private static FareRateTier Tier(int from, int? to) => new() {VehicleType = VehicleType.Car,
        FromDistanceMeters = from, ToDistanceMeters = to, PricePerKm = 10000, IsActive = true};

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Database_rejects_two_active_or_completed_assignments_for_one_trip(bool completed)
    {
        var h = new DispatchTestHarness(postgres); var first = await h.Online(); var second = await h.Online();
        var trip = DispatchDatabaseTests.Trip();
        trip.Status = completed ? DispatchTripStatus.Completed : DispatchTripStatus.Assigned;
        foreach (var driver in new[] {first, second})
            trip.Assignments.Add(new TripAssignment {TripId = trip.Id, DriverId = driver.DriverId,
                DriverSessionId = driver.SessionId, AcceptedAt = TestData.Now, UpdatedAt = TestData.Now,
                Status = completed ? TripAssignmentStatus.Completed : TripAssignmentStatus.Accepted,
                EndedAt = completed ? TestData.Now : null});
        await using var db = postgres.Context(); db.DispatchTrips.Add(trip);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var constraint = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(completed ? "UX_TripAssignments_CompletedTrip" : "UX_TripAssignments_ActiveTrip", constraint.ConstraintName);
    }
}

public sealed class TripLegacyMigrationTests
{
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task Migration_preserves_legacy_assignment_and_does_not_invent_money(int status)
    {
        var fixture = new PostgresFixture {TargetMigration = "20261223042412_AddDriverWallet"};
        await fixture.InitializeAsync();
        try
        {
            var driver = await fixture.SeedAsync();
            var session = await new SessionHarness(fixture).Start(driver);
            var id = Guid.NewGuid(); var request = Guid.NewGuid(); var now = TestData.Now;
            DateTimeOffset? ended = status == 4 ? now : null;
            await using var db = fixture.Context();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "DispatchTrips" ("Id", "RequestId", "CustomerIssuer", "CustomerSubject", "PickupLatitude", "PickupLongitude",
                    "DestinationLatitude", "DestinationLongitude", "PickupLabel", "DestinationLabel", "PickupCell", "VehicleType", "Payment",
                    "Status", "DriverId", "DriverSessionId", "AssignedAt", "CompletedAt", "CreatedAt", "DispatchAt", "SearchUntil", "NextAttemptAt")
                VALUES ({id}, {request}, 'legacy', 'owner', 10.7, 106.7, 10.8, 106.8, 'Pickup', 'Destination', 'testcell', 1, 1,
                    {status}, {driver.Profile.Id}, {session.SessionId}, {now}, {ended}, {now}, {now}, {now.AddMinutes(3)}, {now})
                """);
            if (status == 5)
            {
                // The old schema did not record a cancellation timestamp: refuse to invent one or drop the row.
                var error = await Assert.ThrowsAsync<PostgresException>(() => db.GetService<IMigrator>().MigrateAsync());
                Assert.Contains("needs reviewed assignment/end timestamps", error.MessageText);
                var preserved = await db.Database.SqlQuery<Guid>($"SELECT \"DriverId\" AS \"Value\" FROM \"DispatchTrips\" WHERE \"Id\" = {id}").SingleAsync();
                Assert.Equal(driver.Profile.Id, preserved);
                return;
            }
            await db.GetService<IMigrator>().MigrateAsync();
            var migrated = await db.DispatchTrips.Include(x => x.Assignments).SingleAsync(x => x.Id == id);
            Assert.Equal(request, migrated.RequestId); Assert.StartsWith("YMO-", migrated.TripCode);
            Assert.Equal(ended, migrated.EndedAt);
            Assert.Equal(status == 4 ? DispatchTripStatus.Completed : DispatchTripStatus.Assigned, migrated.Status);
            Assert.Equal((DispatchTripStatus)status, DriverDispatchService.Map(migrated).Status);
            var assignment = Assert.Single(migrated.Assignments);
            Assert.Equal(driver.Profile.Id, assignment.DriverId); Assert.Equal(session.SessionId, assignment.DriverSessionId);
            Assert.Equal(status == 4 ? TripAssignmentStatus.Completed : TripAssignmentStatus.Arrived, assignment.Status);
            Assert.Equal(now, assignment.AcceptedAt);
            Assert.Null(assignment.AcceptanceType); Assert.Null(assignment.VehicleId);
            Assert.Equal(DispatchPayment.Online, migrated.Fare!.PaymentMethod);
            Assert.Equal(TripPaymentStatus.Pending, migrated.Fare.PaymentStatus);
            Assert.Null(migrated.Fare.FareAmount); Assert.Null(migrated.Fare.PaidAt);
            var downgrade = await Assert.ThrowsAsync<PostgresException>(() => db.GetService<IMigrator>().MigrateAsync("20261223042412_AddDriverWallet"));
            Assert.Equal("23514", downgrade.SqlState);
        }
        finally { await fixture.DisposeAsync(); }
    }
}
