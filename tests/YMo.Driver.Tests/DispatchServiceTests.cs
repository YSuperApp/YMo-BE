using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.Helpers;
using YMo_BE.Repositories;
using YMo_BE.Interfaces;
using YMo_BE.Enums;

namespace YMo.Driver.Tests;

public sealed class DispatchServiceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact] public async Task AcceptIsOwnerBoundAndConcurrentRetriesDoNotAssignTwice()
    {
        var h = new DispatchTestHarness(postgres); var d = await h.Online();
        var trip = await h.Book();
        var offer = await h.Run(s => s.TryOfferAsync(trip.Id, new(d.DriverId, 120, 700), default));
        Assert.NotNull(offer);
        var wrong = await Assert.ThrowsAsync<BusinessException>(() => h.Run(s => s.AcceptAsync(Guid.NewGuid(), offer.Id, default)));
        Assert.Equal(404, wrong.StatusCode);
        var accepted = await Task.WhenAll(h.Run(s => s.AcceptAsync(d.DriverId, offer.Id, default)), h.Run(s => s.AcceptAsync(d.DriverId, offer.Id, default)));
        Assert.All(accepted, x => Assert.Equal(d.DriverId, x.DriverId));
        var second = await h.Book();
        Assert.Null(await h.Run(s => s.TryOfferAsync(second.Id, new(d.DriverId, 80, 400), default)));
    }

    [Fact] public async Task OfflineFenceAndExpiredOrStaleGpsPreventAcceptance()
    {
        var h = new DispatchTestHarness(postgres); var d = await h.Online();
        var trip = await h.Book(); var offer = (await h.Run(s => s.TryOfferAsync(trip.Id, new(d.DriverId, 120, 700), default)))!;
        await using (var db = postgres.Context()) { await db.DriverProfiles.Where(x => x.Id == d.DriverId).ExecuteUpdateAsync(x => x.SetProperty(p => p.IsOnline, false)); }
        var error = await Assert.ThrowsAsync<BusinessException>(() => h.Run(s => s.AcceptAsync(d.DriverId, offer.Id, default)));
        Assert.Equal(409, error.StatusCode);
        await using (var db = postgres.Context()) { await db.DriverProfiles.Where(x => x.Id == d.DriverId).ExecuteUpdateAsync(x => x.SetProperty(p => p.IsOnline, true)); }
        h.Sessions.Clock.Now = TestData.Now.AddSeconds(21);
        error = await Assert.ThrowsAsync<BusinessException>(() => h.Run(s => s.AcceptAsync(d.DriverId, offer.Id, default)));
        Assert.Equal("OFFER_EXPIRED", error.Code);
    }

    [Fact] public async Task CompletionUsesAuthoritativeSessionCountersAndBookingIsIdempotent()
    {
        var h = new DispatchTestHarness(postgres); var d = await h.Online();
        var request = DispatchTestHarness.Request();
        var bookings = await Task.WhenAll(h.Book(request), h.Book(request)); Assert.Equal(bookings[0].Id, bookings[1].Id);
        var trip = bookings[0]; var offer = (await h.Run(s => s.TryOfferAsync(trip.Id, new(d.DriverId, 120, 700), default)))!;
        await h.Run(s => s.AcceptAsync(d.DriverId, offer.Id, default));
        await h.Run(s => s.TransitionAsync(d.DriverId, trip.Id, DispatchTripStatus.Arrived, default));
        await h.Run(s => s.TransitionAsync(d.DriverId, trip.Id, DispatchTripStatus.InProgress, default));
        await h.Run(s => s.TransitionAsync(d.DriverId, trip.Id, DispatchTripStatus.Completed, default));
        await using var db = postgres.Context(); var gateway = new DatabaseDriverTripGateway(db);
        h.Sessions.TripOverride = gateway;
        await h.Run(s => s.TransitionAsync(d.DriverId, trip.Id, DispatchTripStatus.Completed, default));
        var live = await h.Sessions.Run(s => s.CurrentAsync(d.DriverId, default));
        Assert.Equal(1, live!.CompletedTripCount);
        var online = await db.DriverSessions.AsNoTracking().SingleAsync(x => x.Id == d.SessionId);
        Assert.Equal(0, online.CompletedTripCount); Assert.Equal(0, online.TotalOnlineSeconds);
        var snapshot = await gateway.ReadSessionAsync(d.DriverId, d.SessionId, default);
        Assert.False(snapshot.HasInProgressTrip); Assert.Equal(1, snapshot.CompletedTripCount);
        Assert.Equal(1, await gateway.CountCompletedInPeriodAsync(d.DriverId, TestData.Now.AddDays(-1), TestData.Now.AddDays(1), default));
        var stopped = await h.Sessions.Run(s => s.StopAsync(d.DriverId, new(d.SessionId), default));
        Assert.Equal(1, stopped.CompletedTripCount);
        var saved = await db.DriverSessions.AsNoTracking().SingleAsync(x => x.Id == d.SessionId);
        Assert.Equal(1, saved.CompletedTripCount); Assert.NotNull(saved.EndedAt);
    }
    [Fact] public async Task NewPreferencesStaleGpsAndLeavingSearchAreaInvalidateAnOffer()
    {
        var h = new DispatchTestHarness(postgres); var d = await h.Online();
        var trip = await h.Book(); var offer = (await h.Run(s => s.TryOfferAsync(trip.Id, new(d.DriverId, 120, 700), default)))!;
        var original = h.Presence.Values[d.DriverId];
        foreach (var invalid in new[] {original with {ObservedAt = TestData.Now.AddSeconds(-31)}, original with {Latitude = 21.0285, Longitude = 105.8542}})
        {
            h.Presence.Values[d.DriverId] = invalid;
            var error = await Assert.ThrowsAsync<BusinessException>(() => h.Run(s => s.AcceptAsync(d.DriverId, offer.Id, default)));
            Assert.Equal("DRIVER_UNAVAILABLE", error.Code);
        }
        h.Presence.Values[d.DriverId] = original;
        await using (var db = postgres.Context()) {db.DriverTripPreferences.Add(new() {DriverId = d.DriverId, AcceptCash = false}); await db.SaveChangesAsync();}
        var changed = await Assert.ThrowsAsync<BusinessException>(() => h.Run(s => s.AcceptAsync(d.DriverId, offer.Id, default)));
        Assert.Equal("DRIVER_UNAVAILABLE", changed.Code);
    }
    [Fact] public async Task ParallelOffersForOneTripHaveOneWinner()
    {
        var h = new DispatchTestHarness(postgres); var first = await h.Online(); var other = await h.Online(); var trip = await h.Book();
        var offers = await Task.WhenAll(h.Run(s => s.TryOfferAsync(trip.Id, new(first.DriverId, 100, 600), default)), h.Run(s => s.TryOfferAsync(trip.Id, new(other.DriverId, 100, 600), default)));
        Assert.Single(offers, x => x is not null);
    }
    [Fact] public async Task StoppingDuringRideSettlesSessionOnlyAfterTripCompletes()
    {
        var h = new DispatchTestHarness(postgres); var d = await h.Online(); var trip = await h.Book();
        var offer = (await h.Run(s => s.TryOfferAsync(trip.Id, new(d.DriverId, 100, 600), default)))!;
        await h.Run(s => s.AcceptAsync(d.DriverId, offer.Id, default));
        await h.Run(s => s.TransitionAsync(d.DriverId, trip.Id, DispatchTripStatus.Arrived, default));
        await h.Run(s => s.TransitionAsync(d.DriverId, trip.Id, DispatchTripStatus.InProgress, default));
        await using var gatewayDb = postgres.Context(); h.Sessions.TripOverride = new DatabaseDriverTripGateway(gatewayDb);
        var stopped = await h.Sessions.Run(s => s.StopAsync(d.DriverId, new(d.SessionId), default));
        Assert.False(stopped.IsOnline); Assert.False(stopped.SummaryIsFinal);
        await h.Run(s => s.TransitionAsync(d.DriverId, trip.Id, DispatchTripStatus.Completed, default));
        var ended = await h.Sessions.Run(s => s.CurrentAsync(d.DriverId, default));
        Assert.Null(ended);
        var stored = await gatewayDb.DriverSessions.AsNoTracking().SingleAsync(x => x.Id == d.SessionId);
        Assert.NotNull(stored.EndedAt); Assert.Equal(1, stored.CompletedTripCount);
    }
    [Fact] public async Task CustomerCancellationAndOwnershipAreAuthoritative()
    {
        var h = new DispatchTestHarness(postgres); var d = await h.Online(); var trip = await h.Book();
        var offer = (await h.Run(s => s.TryOfferAsync(trip.Id, new(d.DriverId, 100, 600), default)))!;
        await using var db = postgres.Context(); var booking = new DispatchBookingService(db, new(), h.Sessions.Clock, Options.Create(h.Settings), h.Events, h.Inbox);
        var error = await Assert.ThrowsAsync<BusinessException>(() => booking.GetAsync(new("other-issuer", h.Owner.Subject), trip.Id, default));
        Assert.Equal(404, error.StatusCode);
        await booking.CancelAsync(h.Owner, trip.Id, default);
        Assert.Null((await h.Run(s => s.StateAsync(d.DriverId, default))).Offer);
        await Assert.ThrowsAsync<BusinessException>(() => h.Run(s => s.AcceptAsync(d.DriverId, offer.Id, default)));
    }
}

internal sealed class DispatchTestHarness(PostgresFixture postgres)
{
    public SessionHarness Sessions { get; } = new(postgres);
    public TestPresenceStore Presence { get; } = new();
    public TestDispatchEvents Events { get; } = new();
    private TestTripInbox? inbox;
    public TestTripInbox Inbox => inbox ??= new(Sessions.Clock);
    public DispatchOptions Settings { get; } = new() {Enabled = true};
    public bool HostNotifications {get;set;}
    public CustomerIdentity Owner { get; } = new("test-customer", "test-owner");
    public DriverDispatchService Service(AppDbContext db) => new(db, new DriverRepository(db), Presence, Inbox, new(), Sessions.Clock,
        Options.Create(Settings), Sessions.Connections, new(Options.Create(Sessions.Settings)), Events,
        Sessions.Service(db), new(db), NullLogger<DriverDispatchService>.Instance,hostTripOutbox:HostNotifications?new YMo_BE.Services.Customers.HostTripOutbox(db):null);
    public async Task<T> Run<T>(Func<DriverDispatchService, Task<T>> action) { await using var db = postgres.Context(); return await action(Service(db)); }
    public async Task<(Guid DriverId, Guid SessionId)> Online()
    {
        var d = await postgres.SeedAsync(); var session = await Sessions.Start(d);
        await Run(s => s.LocationAsync(d.Profile.Id, new(session.SessionId, 10.7769, 106.7009, 10, Sessions.Clock.Now), default));
        return (d.Profile.Id, session.SessionId);
    }
    public static CreateDispatchTripInput Request() => new(Guid.NewGuid(), 10.7769, 106.7009, 10.7901, 106.6809, "Điểm đón", "Điểm trả", VehicleType.Motorcycle, DispatchPayment.Cash);
    public async Task<DispatchTripResponse> Book(CreateDispatchTripInput? input = null)
    {
        await using var db = postgres.Context();
        var result = await new DispatchBookingService(db, new(), Sessions.Clock, Options.Create(Settings), Events, Inbox).CreateAsync(Owner, input ?? Request(), default);
        var fare = await db.TripFares.SingleAsync(x => x.TripId == result.Id);
        fare.FareAmount ??= 100000m; // Persist a quote for completion tests; production booking pricing is unchanged.
        await db.SaveChangesAsync();
        return result;
    }
}
internal sealed class TestPresenceStore : IDriverPresenceStore
{
    public System.Collections.Concurrent.ConcurrentDictionary<Guid, DriverPresence> Values { get; } = new();
    public Task<bool> PutAsync(DriverPresence p, CancellationToken ct) { Values[p.DriverId] = p; return Task.FromResult(true); }
    public Task<DriverPresence?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult(Values.GetValueOrDefault(id));
    public Task<IReadOnlyList<DriverPresence>> InCellsAsync(IReadOnlyList<string> cells, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<DriverPresence>>(Values.Values.Where(x => x.Available && cells.Contains(x.Cell)).ToArray());
    public Task RemoveAsync(Guid id, Guid sessionId, CancellationToken ct) { if (Values.TryGetValue(id, out var p) && p.SessionId == sessionId) Values.TryRemove(id, out _); return Task.CompletedTask; }
}
internal sealed class TestDispatchEvents : IDispatchEvents
{
    public Task ChangedAsync(Guid id, CancellationToken ct) => Task.CompletedTask;
}

internal sealed class TestTripInbox(TimeProvider clock) : IDriverTripInbox
{
    private readonly object gate = new();
    private readonly Dictionary<Guid, DriverTripNotice> pending = new();
    private readonly Dictionary<(Guid Trip, Guid Driver), DateTimeOffset> seen = new();
    private void Expire() { foreach (var key in pending.Where(x => x.Value.ExpiresAt <= clock.GetUtcNow()).Select(x => x.Key).ToArray()) pending.Remove(key); }
    public Task<IReadOnlySet<Guid>> AvailableAsync(IReadOnlyList<Guid> drivers, Guid tripId, CancellationToken ct)
    { lock(gate) { Expire(); return Task.FromResult<IReadOnlySet<Guid>>(drivers.Where(id => !pending.ContainsKey(id) && (!seen.TryGetValue((tripId,id),out var until) || until <= clock.GetUtcNow())).ToHashSet()); } }
    public Task<bool> HasPendingAsync(Guid tripId, CancellationToken ct)
    { lock(gate) { Expire(); return Task.FromResult(pending.Values.Any(x => x.TripId == tripId)); } }
    public Task<bool> PublishAsync(DriverTripNotice n, DateTimeOffset until, CancellationToken ct)
    { lock(gate) { Expire(); if(pending.ContainsKey(n.DriverId) || pending.Values.Any(x => x.TripId == n.TripId) || (seen.TryGetValue((n.TripId,n.DriverId),out var expiry) && expiry > clock.GetUtcNow())) return Task.FromResult(false); pending[n.DriverId]=n; seen[(n.TripId,n.DriverId)]=until; return Task.FromResult(true); } }
    public Task<DriverTripNotice?> ReadAsync(Guid id,CancellationToken ct)
    { lock(gate) { Expire(); return Task.FromResult(pending.GetValueOrDefault(id)); } }
    public Task DismissAsync(Guid id,Guid tripId,CancellationToken ct)
    { lock(gate) { if(pending.GetValueOrDefault(id)?.TripId == tripId) pending.Remove(id); return Task.CompletedTask; } }
    public Task<IReadOnlyList<Guid>> ClearTripAsync(Guid tripId,CancellationToken ct)
    { lock(gate) { var ids=pending.Where(x=>x.Value.TripId==tripId).Select(x=>x.Key).ToArray(); foreach(var id in ids) pending.Remove(id); return Task.FromResult<IReadOnlyList<Guid>>(ids); } }
}
