using Xunit;
using YMo_BE.Enums;
using YMo_BE.Helpers;

namespace YMo.Driver.Tests;

public sealed class PersistentDriverSessionTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact] public async Task WaitingWithoutHeartbeatDoesNotCloseOrFinalizeSession()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var started = await h.Start(d);
        h.Clock.Now = h.Clock.Now.AddHours(4);
        await h.Run(s => s.SweepAsync(d.Profile.Id, started.SessionId, default));
        var current = await h.Run(s => s.CurrentAsync(d.Profile.Id, default));
        Assert.NotNull(current); Assert.True(current.IsOnline); Assert.Null(current.EndedAt);
        Assert.Equal(SessionStatus.Active, current.Status); Assert.False(current.SummaryIsFinal);
        var daily = await h.Run(s => s.DailyAsync(d.Profile.Id, DriverTime.LocalDate(started.StartedAt), default));
        Assert.Equal(14400, daily.TotalOnlineSeconds);
    }

    [Fact] public async Task HeartbeatCanResumeAfterLongDisconnectionAndStopCountsFullWaitingTime()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var started = await h.Start(d);
        h.Clock.Now = h.Clock.Now.AddHours(2);
        await h.Run(s => s.HeartbeatAsync(d.Profile.Id, default));
        var stopped = await h.Run(s => s.StopAsync(d.Profile.Id, new(started.SessionId), default));
        Assert.Equal(SessionStatus.Completed, stopped.Status); Assert.False(stopped.IsOnline);
        Assert.Equal(7200, stopped.TotalOnlineSeconds); Assert.Equal(h.Clock.Now, stopped.EndedAt);
        var error = await Assert.ThrowsAsync<BusinessException>(() => h.Run(s => s.HeartbeatAsync(d.Profile.Id, default)));
        Assert.Equal("SESSION_NOT_ACTIVE", error.Code);
    }

    [Fact] public async Task RestartWithoutHeartbeatCacheKeepsActiveSession()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var started = await h.Start(d);
        var restarted = new SessionHarness(postgres); restarted.Clock.Now = started.StartedAt.AddHours(3);
        await restarted.Run(s => s.SweepAsync(d.Profile.Id, started.SessionId, default));
        var current = await restarted.Run(s => s.CurrentAsync(d.Profile.Id, default));
        Assert.NotNull(current); Assert.True(current.IsOnline); Assert.Equal(started.SessionId, current.SessionId);
    }

    [Fact] public async Task SuspensionStillClosesAtActualTimeAfterLongWait()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var started = await h.Start(d);
        h.Clock.Now = h.Clock.Now.AddHours(2);
        await using (var db = postgres.Context())
            await h.Profiles(db).ReviewDriverAsync(d.Profile.Id, new(DriverStatus.Suspended), default);
        var ended = await h.Run(s => s.GetAsync(d.Profile.Id, started.SessionId, default));
        Assert.Equal(SessionStatus.Terminated, ended.Status); Assert.False(ended.IsOnline);
        Assert.Equal(7200, ended.TotalOnlineSeconds);
    }

    [Fact] public async Task FreshLocationCanResumeDispatchAfterLongWait()
    {
        var h = new DispatchTestHarness(postgres); var d = await h.Online();
        h.Sessions.Clock.Now = h.Sessions.Clock.Now.AddHours(2);
        var trip = await h.Book();
        Assert.Null(await h.Run(s => s.TryOfferAsync(trip.Id, new(d.DriverId, 120, 700), default)));
        await h.Run(s => s.LocationAsync(d.DriverId, new(d.SessionId, 10.7769, 106.7009, 10, h.Sessions.Clock.Now), default));
        Assert.NotNull(await h.Run(s => s.TryOfferAsync(trip.Id, new(d.DriverId, 120, 700), default)));
    }
}
