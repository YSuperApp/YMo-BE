using Microsoft.EntityFrameworkCore;
using Xunit;
using YMo_BE.DTOs;
using YMo_BE.Enums;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class DriverSessionTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact] public async Task ActiveSessionReadsAuthoritativeCountAcrossMidnight()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var session = await h.Start(d);
        h.Trips.Completed = 10; h.Clock.Now = h.Clock.Now.AddDays(1);
        var current = await h.Run(s => s.CurrentAsync(d.Profile.Id, default));
        Assert.Equal(session.SessionId, current!.SessionId);
        Assert.Equal(session.StartedAt, current.StartedAt);
        Assert.Equal(10, current.CompletedTripCount);
    }

    [Fact] public async Task LiveStatsStayUnpersistedUntilStopAndNewSessionStartsAtZero()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var session = await h.Start(d);
        h.Trips.Completed = 10;
        await h.Run(s => s.TripSettledAsync(d.Profile.Id, session.SessionId, default));
        await h.Run(s => s.TripSettledAsync(d.Profile.Id, session.SessionId, default));
        await using (var db = postgres.Context())
        {
            var stored = (await db.DriverSessions.FindAsync(session.SessionId))!;
            Assert.Equal(0, stored.CompletedTripCount); Assert.Equal(0, stored.TotalOnlineSeconds);
        }
        Assert.Equal(10, (await h.Run(s => s.CurrentAsync(d.Profile.Id, default)))!.CompletedTripCount);
        h.Clock.Now = h.Clock.Now.AddMinutes(30);
        var stopped = await h.Run(s => s.StopAsync(d.Profile.Id, new(session.SessionId), default));
        Assert.Equal(10, stopped.CompletedTripCount); Assert.Equal(1800, stopped.TotalOnlineSeconds);
        h.Trips.Completed = 0;
        var challenge = h.Verification.Begin(d.Profile.Id, d.Vehicle!.Id, h.Clock.Now);
        var proof = h.Verification.Verify(d.Profile.Id, challenge.RequestId,
            new(d.Profile.Id, challenge.RequestId, "new-session-" + Guid.NewGuid(), h.Clock.Now, true, true), h.Clock.Now);
        var next = await h.Run(s => s.StartAsync(d.Profile.Id, new(proof.RequestId, proof.VerificationToken), default));
        Assert.NotEqual(session.SessionId, next.SessionId);
        Assert.Equal(h.Clock.Now, next.StartedAt);
        Assert.Equal(0, next.CompletedTripCount); Assert.Equal(0, next.TotalOnlineSeconds);
        await h.Run(s => s.TripSettledAsync(d.Profile.Id, session.SessionId, default));
        Assert.Equal(0, (await h.Run(s => s.CurrentAsync(d.Profile.Id, default)))!.CompletedTripCount);
    }

    [Theory]
    [InlineData(DriverStatus.Draft, VehicleStatus.Approved)]
    [InlineData(DriverStatus.Suspended, VehicleStatus.Approved)]
    [InlineData(DriverStatus.Active, VehicleStatus.Pending)]
    public async Task IneligibleDriverCannotStart(DriverStatus status, VehicleStatus vehicleStatus)
    {
        var d = await postgres.SeedAsync(d => { d.Profile.Status = status; d.Vehicle!.Status = vehicleStatus; });
        var h = new SessionHarness(postgres);
        var eligible = await h.Run(s => s.EligibilityAsync(d.Profile.Id, new(d.Vehicle!.Id), default));
        Assert.False(eligible.Eligible); Assert.Null(eligible.RequestId);
        await Assert.ThrowsAsync<BusinessException>(() => h.Run(s => s.StartAsync(d.Profile.Id, new(Guid.NewGuid(), Guid.NewGuid()), default)));
    }
    [Fact] public async Task FailedLivenessDoesNotCreateSession()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres); h.Faces.Liveness = false;
        await Assert.ThrowsAsync<BusinessException>(() => h.Prepare(d));
        await using var db = postgres.Context();
        Assert.False(await db.DriverSessions.AnyAsync(x => x.DriverId == d.Profile.Id));
        Assert.False((await db.DriverProfiles.FindAsync(d.Profile.Id))!.IsOnline);
    }
    [Fact] public async Task SuccessfulStartRestoresSameSessionWithoutWritingAggregates()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var session = await h.Start(d);
        h.Clock.Now = h.Clock.Now.AddSeconds(30);
        await h.Run(s => s.HeartbeatAsync(d.Profile.Id, default));
        var restored = await h.Run(s => s.CurrentAsync(d.Profile.Id, default));
        Assert.Equal(session.SessionId, restored!.SessionId); Assert.Equal(session.StartedAt, restored.StartedAt);
        Assert.True(restored.IsOnline); Assert.False(restored.SummaryIsFinal);
        await using var db = postgres.Context(); var stored = await db.DriverSessions.SingleAsync(x => x.Id == session.SessionId);
        Assert.Equal(0, stored.TotalOnlineSeconds); Assert.Equal(0, stored.CompletedTripCount);
    }
    [Fact] public async Task ConcurrentStartCreatesExactlyOneOpenSession()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var request = await h.Prepare(d);
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 12).Select(async _ => {
            try { await h.Run(s => s.StartAsync(d.Profile.Id, request, default)); return true; }
            catch (BusinessException) { return false; }
        }));
        Assert.Single(outcomes, x => x);
        await using var db = postgres.Context(); Assert.Equal(1, await db.DriverSessions.CountAsync(x => x.DriverId == d.Profile.Id));
    }
    [Fact] public async Task StopUsesAuthoritativeCountsAndIsIdempotent()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var session = await h.Start(d);
        h.Clock.Now = h.Clock.Now.AddSeconds(60); h.Trips.Completed = 7;
        var result = await h.Run(s => s.StopAsync(d.Profile.Id, new(session.SessionId), default));
        Assert.Equal(SessionStatus.Completed, result.Status); Assert.Equal(60, result.TotalOnlineSeconds);
        Assert.Equal(7, result.CompletedTripCount); Assert.False(result.IsOnline); Assert.True(result.SummaryIsFinal);
        h.Clock.Now = h.Clock.Now.AddHours(3); h.Trips.Completed = 99;
        var duplicate = await h.Run(s => s.StopAsync(d.Profile.Id, new(session.SessionId), default));
        Assert.Equal(result, duplicate);
    }
    [Fact] public async Task StopDuringTripFencesDispatchAndDefersSummary()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var session = await h.Start(d);
        h.Trips.InProgress = true; h.Trips.Completed = 3; h.Clock.Now = h.Clock.Now.AddSeconds(50);
        var closing = await h.Run(s => s.StopAsync(d.Profile.Id, new(session.SessionId), default));
        Assert.Equal(SessionStatus.Closing, closing.Status); Assert.False(closing.IsOnline); Assert.Null(closing.EndedAt);
        Assert.Equal(0, closing.CompletedTripCount); Assert.Equal(0, closing.TotalOnlineSeconds);
        h.Clock.Now = h.Clock.Now.AddMinutes(5);
        var repeated = await h.Run(s => s.StopAsync(d.Profile.Id, new(session.SessionId), default));
        Assert.Equal(SessionStatus.Closing, repeated.Status);
        h.Trips.InProgress = false; h.Trips.Completed = 4;
        await h.Run(s => s.TripSettledAsync(d.Profile.Id, session.SessionId, default));
        var result = await h.Run(s => s.GetAsync(d.Profile.Id, session.SessionId, default));
        Assert.Equal(SessionStatus.Completed, result.Status); Assert.Equal(350, result.TotalOnlineSeconds); Assert.Equal(4, result.CompletedTripCount);
    }
    [Fact] public async Task EligibilityCannotReopenWhileTripsAreInProgressOrUnavailable()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var session = await h.Start(d);
        h.Trips.InProgress = true;
        await h.Run(s => s.StopAsync(d.Profile.Id, new(session.SessionId), default));
        var activeTrip = await h.Run(s => s.EligibilityAsync(d.Profile.Id, new(d.Vehicle!.Id), default));
        Assert.False(activeTrip.Eligible); Assert.Null(activeTrip.RequestId);
        h.TripOverride = new UnavailableDriverTripGateway();
        var unavailable = await h.Run(s => s.EligibilityAsync(d.Profile.Id, new(d.Vehicle!.Id), default));
        Assert.False(unavailable.Eligible); Assert.Null(unavailable.RequestId);
        var pending = await h.Run(s => s.GetAsync(d.Profile.Id, session.SessionId, default));
        Assert.Equal(SessionStatus.Closing, pending.Status); Assert.Null(pending.EndedAt);
        Assert.False(pending.IsOnline);
    }
    [Fact] public async Task WaitingBeyondLastHeartbeatKeepsSessionOnline()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var session = await h.Start(d);
        h.Clock.Now = h.Clock.Now.AddSeconds(30); await h.Run(s => s.HeartbeatAsync(d.Profile.Id, default));
        h.Clock.Now = h.Clock.Now.AddHours(2);
        await h.Run(s => s.SweepAsync(d.Profile.Id, session.SessionId, default));
        var result = await h.Run(s => s.GetAsync(d.Profile.Id, session.SessionId, default));
        Assert.Equal(SessionStatus.Active, result.Status); Assert.False(result.SummaryIsFinal);
        Assert.Null(result.EndedAt); Assert.True(result.IsOnline);
    }
    [Fact] public async Task HeartbeatAfterLongWaitKeepsExistingSession()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var session = await h.Start(d);
        h.Clock.Now = h.Clock.Now.AddMinutes(10);
        await h.Run(s => s.HeartbeatAsync(d.Profile.Id, default));
        var result = await h.Run(s => s.GetAsync(d.Profile.Id, session.SessionId, default));
        Assert.Equal(SessionStatus.Active, result.Status); Assert.True(result.IsOnline); Assert.Null(result.EndedAt);
    }
    [Fact] public async Task ExplicitStopDuringTripWaitsForTripSettlement()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var session = await h.Start(d);
        h.Trips.InProgress = true; h.Clock.Now = h.Clock.Now.AddMinutes(20);
        await h.Run(s => s.StopAsync(d.Profile.Id, new(session.SessionId), default));
        var closing = await h.Run(s => s.GetAsync(d.Profile.Id, session.SessionId, default));
        Assert.Equal(SessionStatus.Closing, closing.Status); Assert.False(closing.IsOnline); Assert.False(closing.SummaryIsFinal);
        h.Trips.InProgress = false; h.Trips.Completed = 1; h.Clock.Now = h.Clock.Now.AddHours(1);
        await h.Run(s => s.TripSettledAsync(d.Profile.Id, session.SessionId, default));
        var result = await h.Run(s => s.GetAsync(d.Profile.Id, session.SessionId, default));
        Assert.Equal(SessionStatus.Completed, result.Status); Assert.Equal(4800, result.TotalOnlineSeconds); Assert.Equal(1, result.CompletedTripCount);
    }
    [Fact] public async Task MidnightDoesNotResetOrRequireAnotherFaceCheckAndDailySplitsCorrectly()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres);
        // Test verification timestamp remains fresh at the chosen 21:00 local start.
        h.Clock.Now = DateTimeOffset.Parse("2026-12-21T14:00:00Z");
        h.Faces.Reference = "overnight-" + Guid.NewGuid();
        var challenge = h.Verification.Begin(d.Profile.Id, d.Vehicle!.Id, h.Clock.Now);
        var proof = h.Verification.Verify(d.Profile.Id, challenge.RequestId, new(d.Profile.Id, challenge.RequestId, h.Faces.Reference, h.Clock.Now, true, true), h.Clock.Now);
        var session = await h.Run(s => s.StartAsync(d.Profile.Id, new(proof.RequestId, proof.VerificationToken), default));
        h.Clock.Now = DateTimeOffset.Parse("2026-12-21T17:05:00Z");
        // Simulate application heartbeats maintained throughout the interval.
        h.Connections.Observe(session.SessionId, h.Clock.Now);
        var restored = await h.Run(s => s.CurrentAsync(d.Profile.Id, default));
        Assert.Equal(session.SessionId, restored!.SessionId); Assert.True(restored.IsOnline);
        h.Clock.Now = DateTimeOffset.Parse("2026-12-21T19:00:00Z"); h.Connections.Observe(session.SessionId, h.Clock.Now);
        var finished = await h.Run(s => s.StopAsync(d.Profile.Id, new(session.SessionId), default));
        Assert.Equal(18000, finished.TotalOnlineSeconds);
        h.Trips.DailyCompleted = 2;
        var first = await h.Run(s => s.DailyAsync(d.Profile.Id, new(2026, 12, 21), default));
        Assert.Equal(10800, first.TotalOnlineSeconds); Assert.Equal(2, first.CompletedTripCount);
        h.Trips.DailyCompleted = 1;
        var next = await h.Run(s => s.DailyAsync(d.Profile.Id, new(2026, 12, 22), default));
        Assert.Equal(7200, next.TotalOnlineSeconds); Assert.Equal(1, next.CompletedTripCount);
        Assert.Equal(DateTimeOffset.Parse("2026-12-21T17:00:00Z"), h.Trips.QueriedStart);
        Assert.Equal(DateTimeOffset.Parse("2026-12-22T17:00:00Z"), h.Trips.QueriedEnd);
    }
    [Fact] public async Task UnconfiguredProvidersFailClosedWithoutPretendingTripsAreZero()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres) { FaceOverride = new UnavailableDriverFaceVerifier() };
        var error = await Assert.ThrowsAsync<BusinessException>(() => h.Prepare(d)); Assert.Equal(503, error.StatusCode);
        h.FaceOverride = null; var session = await h.Start(d); h.TripOverride = new UnavailableDriverTripGateway();
        var result = await h.Run(s => s.StopAsync(d.Profile.Id, new(session.SessionId), default));
        Assert.False(result.IsOnline); Assert.Equal(SessionStatus.Closing, result.Status); Assert.False(result.SummaryIsFinal);
        Assert.Equal("TRIP_INTEGRATION_UNAVAILABLE", result.PendingReason);
        var summary = await h.Run(s => s.DailyAsync(d.Profile.Id, new(2026, 12, 21), default));
        Assert.False(summary.TripStatisticsAvailable); Assert.Null(summary.CompletedTripCount);
    }
    [Fact] public async Task AnotherDriverCannotReadOrStopSession()
    {
        var d = await postgres.SeedAsync(); var other = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var session = await h.Start(d);
        var error = await Assert.ThrowsAsync<BusinessException>(() => h.Run(s => s.GetAsync(other.Profile.Id, session.SessionId, default)));
        Assert.Equal(404, error.StatusCode);
        await Assert.ThrowsAsync<BusinessException>(() => h.Run(s => s.StopAsync(other.Profile.Id, new(session.SessionId), default)));
        Assert.True((await h.Run(s => s.CurrentAsync(d.Profile.Id, default)))!.IsOnline);
    }
    [Fact] public async Task UsedVerificationCannotStartAnotherSession()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var request = await h.Prepare(d);
        var session = await h.Run(s => s.StartAsync(d.Profile.Id, request, default));
        await h.Run(s => s.StopAsync(d.Profile.Id, new(session.SessionId), default));
        await Assert.ThrowsAsync<BusinessException>(() => h.Run(s => s.StartAsync(d.Profile.Id, request, default)));
    }
    [Fact] public async Task ClosingAfterCacheLossCannotFinalizeInTheFuture()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var request = await h.Prepare(d);
        var session = await h.Run(s => s.StartAsync(d.Profile.Id, request, default)); h.Trips.InProgress = true;
        h.Clock.Now = h.Clock.Now.AddSeconds(20);
        await h.Run(s => s.StopAsync(d.Profile.Id, new(session.SessionId), default));
        var restarted = new SessionHarness(postgres); restarted.Clock.Now = session.StartedAt.AddSeconds(40);
        await restarted.Run(s => s.SweepAsync(d.Profile.Id, session.SessionId, default));
        var closed = await restarted.Run(s => s.GetAsync(d.Profile.Id, session.SessionId, default));
        Assert.Equal(SessionStatus.Terminated, closed.Status); Assert.Equal(40, closed.TotalOnlineSeconds);
        Assert.True(closed.EndedAt <= restarted.Clock.Now);
    }
}
