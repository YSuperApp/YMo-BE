using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using YMo_BE.Data;
using YMo_BE.Enums;
using YMo_BE.Interfaces;

namespace YMo_BE.Dispatch;

public sealed class DispatchMatcher(AppDbContext db, DriverDispatchService service, DispatchGrid grid,
    IDriverPresenceStore presence, IDriverTripInbox inbox, IPickupRouting routing, TimeProvider clock, IOptions<DispatchOptions> settings)
{
    public async Task TickAsync(CancellationToken ct)
    {
        if (!settings.Value.Enabled) return;
        var now = clock.GetUtcNow();
        var expired = await db.DispatchTrips.AsNoTracking().Where(x => x.Status == DispatchTripStatus.Searching && x.SearchUntil <= now).Take(50).Select(x => x.Id).ToListAsync(ct);
        foreach (var id in expired) await ExpireTripAsync(id, ct);
        var due = await db.DispatchTrips.AsNoTracking().Where(x => x.Status == DispatchTripStatus.Searching && x.DispatchAt <= now &&
            x.NextAttemptAt <= now && x.SearchUntil > now)
            .OrderBy(x => x.CreatedAt).Take(5).Select(x => x.Id).ToListAsync(ct);
        foreach (var id in due) await MatchAsync(id, ct);
    }

    public async Task<bool> MatchAsync(Guid tripId, CancellationToken ct)
    {
        if (!settings.Value.Enabled) return false;
        DispatchTrip trip;
        db.ChangeTracker.Clear();
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            trip = await service.LockTripAsync(tripId, ct); var now = clock.GetUtcNow();
            if (trip.Status != DispatchTripStatus.Searching || trip.DispatchAt > now || trip.SearchUntil <= now || trip.NextAttemptAt > now ||
                await inbox.HasPendingAsync(tripId, ct)) return false;
            trip.NextAttemptAt = now.AddSeconds(Math.Min(5, settings.Value.OfferLifetimeSeconds));
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        }
        var seen = new HashSet<string>(); var candidates = new Dictionary<Guid, DriverPresence>();
        var matchingVehicles = DispatchVehicleClass.Filter(db.DriverVehicles, trip);
        // Recompute pickup cell at the configured resolution; old stored requests remain valid after a config change.
        var pickup = grid.Cell(trip.PickupLatitude, trip.PickupLongitude, settings.Value.H3Resolution);
        for (var ring = 0; ring <= settings.Value.MaxSearchRing && candidates.Count < settings.Value.MaxCandidates; ring++)
        {
            var cells = grid.Disk(pickup, ring).Where(seen.Add).ToArray();
            var locations = await presence.InCellsAsync(cells, ct);
            var fresh = locations.Where(p => p.Available && DriverPresence.Fresh(p, clock.GetUtcNow(), settings.Value.PresenceLifetimeSeconds)).ToArray();
            if (fresh.Length == 0) continue;
            var available = await inbox.AvailableAsync(fresh.Select(p => p.DriverId).ToArray(), tripId, ct);
            var ids = available.ToArray();
            var eligible = await db.DriverProfiles.AsNoTracking().Where(d => ids.Contains(d.Id) && d.IsOnline && d.Status == DriverStatus.Active &&
                matchingVehicles.Any(v => v.DriverId == d.Id && v.Status == VehicleStatus.Approved) &&
                !db.TripAssignments.Any(t => t.DriverId == d.Id && t.EndedAt == null) &&
                !db.TripAssignments.Any(t => t.TripId == tripId && t.DriverId == d.Id && t.Status == TripAssignmentStatus.Cancelled) &&
                !db.DriverTripPreferences.Any(p => p.DriverId == d.Id &&
                    ((trip.Payment == DispatchPayment.Cash && !p.AcceptCash) || (trip.Payment == DispatchPayment.Online && !p.AcceptOnlinePayment) || (trip.ScheduledPickupAt != null && !p.AcceptScheduledTrips))))
                .Select(d => d.Id).ToArrayAsync(ct);
            var profiles = await db.DriverProfiles.AsNoTracking().Include(x => x.Vehicle).Where(x => eligible.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
            var documents = await db.DriverDocuments.AsNoTracking().Where(x => eligible.Contains(x.DriverId)).ToDictionaryAsync(x => x.DriverId, ct);
            var sessions = await db.DriverSessions.AsNoTracking().Where(x => eligible.Contains(x.DriverId) && x.EndedAt == null && x.Status == SessionStatus.Active).ToDictionaryAsync(x => x.DriverId, ct);
            foreach (var p in fresh.Where(p => eligible.Contains(p.DriverId)))
            {
                if (!profiles.TryGetValue(p.DriverId, out var profile) || !sessions.TryGetValue(p.DriverId, out var session) || session.Id != p.SessionId ||
                    !service.Ready(new DriverAggregate(profile, profile.Vehicle, documents.GetValueOrDefault(p.DriverId), session), clock.GetUtcNow())) continue;
                candidates.TryAdd(p.DriverId, p); if (candidates.Count == settings.Value.MaxCandidates) break;
            }
        }
        if (candidates.Count == 0) return false;
        var routes = await routing.RoutesAsync(candidates.Values.ToArray(), trip, ct);
        foreach (var route in routes.Where(x => candidates.ContainsKey(x.DriverId)).OrderBy(x => x.Seconds).ThenBy(x => x.Meters).ThenBy(x => x.DriverId))
            if (await service.TryOfferAsync(tripId, route, ct) is not null) return true;
        return false;
    }

    private async Task ExpireTripAsync(Guid tripId, CancellationToken ct)
    {
        db.ChangeTracker.Clear(); await using var tx = await db.Database.BeginTransactionAsync(ct);
        var trip = await service.LockTripAsync(tripId, ct);
        if (trip.Status != DispatchTripStatus.Searching || trip.SearchUntil > clock.GetUtcNow()) return;
        trip.Status = DispatchTripStatus.Unmatched;
        trip.EndedAt = clock.GetUtcNow(); trip.UpdatedAt = trip.EndedAt.Value;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        await service.ClearNotificationsAsync(tripId, null, ct);
    }
}
