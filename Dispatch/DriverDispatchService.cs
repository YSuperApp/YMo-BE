using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using YMo_BE.Data;
using YMo_BE.Enums;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;
using YMo_BE.Services;
using YMo_BE.Services.Customers;

namespace YMo_BE.Dispatch;

public sealed class DriverDispatchService(AppDbContext db, IDriverRepository drivers, IDriverPresenceStore presence, IDriverTripInbox inbox,
    DispatchGrid grid, TimeProvider clock, IOptions<DispatchOptions> settings,
    IDriverConnectionTracker connections, DriverEligibilityPolicy policy, IDispatchEvents events,
    IDriverSessionService sessions, DriverTripWalletSettlement wallet, ILogger<DriverDispatchService> logger, ICustomerTripEvents? customerEvents = null, HostTripOutbox? hostTripOutbox = null)
{
    private DispatchOptions Options => settings.Value;
    public static bool Active(DispatchTripStatus status) => status is DispatchTripStatus.Assigned or DispatchTripStatus.Arrived or DispatchTripStatus.InProgress;
    public bool Ready(DriverAggregate d, DateTimeOffset now) => d.Profile.IsOnline && d.Profile.Status == DriverStatus.Active &&
        d.Vehicle?.Status == VehicleStatus.Approved && d.OpenSession is { Status: SessionStatus.Active, EndedAt: null } &&
        policy.ForActivation(d, now).Count == 0;

    public Task<bool> LocationAsync(Guid driverId, DriverLocationInput input, CancellationToken ct)
    {
        if (!Options.Enabled) throw new BusinessException("DISPATCH_DISABLED", "Điều phối chuyến chưa được bật.", 503);
        DriverPresence.Validate(input.Latitude, input.Longitude, input.Accuracy, input.ObservedAt, clock.GetUtcNow());
        return drivers.WithDriverLockAsync(driverId, async d => {
            var now = clock.GetUtcNow();
            if (!Ready(d, now) || d.OpenSession!.Id != input.SessionId) throw Conflict("SESSION_NOT_ONLINE", "Phiên nhận chuyến không còn trực tuyến.");
            var available = !await BusyAsync(driverId, ct);
            var stored = await presence.PutAsync(new(driverId, input.SessionId, input.Latitude, input.Longitude, input.Accuracy,
                input.ObservedAt, now, grid.Cell(input.Latitude, input.Longitude, Options.H3Resolution), available), ct);
            if (!stored) throw Conflict("LOCATION_OUTDATED", "Đã có vị trí mới hơn. Vui lòng cập nhật lại GPS.");
            connections.Observe(input.SessionId, now);
            return true;
        }, ct);
    }
    public Task RemoveLocationAsync(Guid driverId, Guid sessionId, CancellationToken ct) => presence.RemoveAsync(driverId, sessionId, ct);

    public async Task<DriverDispatchState> StateAsync(Guid driverId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var assignment = await db.TripAssignments.AsNoTracking().Include(x => x.Trip)
            .SingleOrDefaultAsync(x => x.DriverId == driverId && x.EndedAt == null, ct);
        if (assignment is not null) return new(Options.Enabled, Options.H3Resolution, null, Map(assignment.Trip, assignment));
        if (!Options.Enabled) return new(false, Options.H3Resolution, null, null);
        var notice = await inbox.ReadAsync(driverId, ct);
        if (notice is not null)
        {
            var pending = await db.DispatchTrips.AsNoTracking().SingleOrDefaultAsync(x => x.Id == notice.TripId &&
                x.Status == DispatchTripStatus.Searching && x.SearchUntil > now, ct);
            if (pending is not null && await db.DriverSessions.AnyAsync(x => x.Id == notice.SessionId && x.DriverId == driverId &&
                x.Status == SessionStatus.Active && x.EndedAt == null && x.Driver.IsOnline, ct))
                return new(true, Options.H3Resolution, Map(notice, pending), null);
            await inbox.DismissAsync(driverId, notice.TripId, ct);
        }
        return new(true, Options.H3Resolution, null, null);
    }

    public async Task<DispatchOfferResponse?> TryOfferAsync(Guid tripId, PickupRoute route, CancellationToken ct)
    {
        if (!Options.Enabled || route.Seconds < 0 || route.Seconds > Options.MaxPickupSeconds || route.Meters < 0) return null;
        var result = await drivers.WithDriverLockAsync<(DispatchOfferResponse? Offer, bool AutoAccept)>(route.DriverId, async d => {
            var trip = await LockTripAsync(tripId, ct); var now = clock.GetUtcNow();
            if (trip.Status != DispatchTripStatus.Searching || trip.DispatchAt > now || trip.SearchUntil <= now ||
                !await EligibleAsync(d, trip, ct)) return (null, false);
            var notice = new DriverTripNotice(route.DriverId, trip.Id, d.OpenSession!.Id,
                new[] {now.AddSeconds(Options.OfferLifetimeSeconds), trip.SearchUntil}.Min(), route.Seconds, route.Meters);
            if (!await inbox.PublishAsync(notice, trip.SearchUntil, ct)) return (null, false);
            // A waiting trip must not occupy the worker's due queue until this driver's deadline.
            trip.NextAttemptAt = notice.ExpiresAt;
            var preferences = await db.DriverTripPreferences.AsNoTracking().SingleOrDefaultAsync(x => x.DriverId == route.DriverId, ct);
            return (Map(notice, trip), preferences?.AutoAcceptTrips == true);
        }, ct);
        if (result.Offer is null) return null;
        if (result.AutoAccept)
        {
            try { await AcceptAsync(route.DriverId, tripId, ct, automatic: true); return result.Offer; }
            catch (BusinessException ex) when (ex.StatusCode is 404 or 409) { /* Revalidate on manual acceptance. */ }
        }
        await NotifyAsync(route.DriverId, ct);
        return result.Offer;
    }

    public async Task<DispatchTripResponse> AcceptAsync(Guid driverId, Guid tripId, CancellationToken ct, bool automatic = false)
    {
        var result = await drivers.WithDriverLockAsync(driverId, async d => {
            var trip = await LockTripAsync(tripId, ct);
            var accepted = trip.Assignments.SingleOrDefault(x => x.DriverId == driverId && (x.EndedAt == null || x.Status == TripAssignmentStatus.Completed));
            if (accepted is not null) return Map(trip, accepted);
            if (trip.Status != DispatchTripStatus.Searching)
                throw Conflict("TRIP_TAKEN", "Chuy?n kh?ng c?n kh? d?ng ho?c ?? c? t?i x? nh?n.");
            if (!Options.Enabled) throw new BusinessException("DISPATCH_DISABLED", "?i?u ph?i chuy?n ch?a ???c b?t.", 503);
            var now = clock.GetUtcNow();
            var notice = await inbox.ReadAsync(driverId, ct);
            if (notice is null || notice.TripId != tripId || trip.SearchUntil <= now || trip.DispatchAt > now)
                throw Conflict("OFFER_EXPIRED", "Y?u c?u nh?n chuy?n ?? h?t h?n ho?c kh?ng c?n kh? d?ng.");
            if (d.OpenSession?.Id != notice.SessionId || !await EligibleAsync(d, trip, ct))
                throw Conflict("DRIVER_UNAVAILABLE", "B?n ch?a ?? ?i?u ki?n nh?n chuy?n n?y. H?y ki?m tra GPS v? tr?ng th?i tr?c tuy?n.");
            if (automatic && !await db.DriverTripPreferences.AnyAsync(x => x.DriverId == driverId && x.AutoAcceptTrips, ct))
                throw Conflict("AUTO_ACCEPT_DISABLED", "T? ??ng nh?n chuy?n ?? ???c t?t.");
            var assignment = new TripAssignment {TripId = trip.Id, DriverId = driverId, VehicleId = d.Vehicle!.Id,
                DriverSessionId = notice.SessionId, AcceptanceType = automatic ? TripAcceptanceType.Automatic : TripAcceptanceType.Manual,
                Status = TripAssignmentStatus.Accepted, AcceptedAt = now, UpdatedAt = now};
            trip.Assignments.Add(assignment); db.TripAssignments.Add(assignment);
            trip.Status = DispatchTripStatus.Assigned; trip.UpdatedAt = now;
            CustomerBookingVersion.Advance(trip);
            return Map(trip, assignment);
        }, ct);
        await ClearNotificationsAsync(tripId, driverId, ct);
        if (customerEvents is not null) await customerEvents.ChangedAsync(tripId, ct);
        return result;
    }

    public async Task DeclineAsync(Guid driverId, Guid tripId, CancellationToken ct)
    {
        await drivers.WithDriverLockAsync(driverId, async _ => {
            var trip = await LockTripAsync(tripId, ct);
            if (trip.Assignments.Any(x => x.DriverId == driverId && x.EndedAt == null)) throw Conflict("OFFER_ALREADY_ACCEPTED", "Bạn đã nhận chuyến này.");
            var notice = await inbox.ReadAsync(driverId, ct);
            if (notice?.TripId == tripId)
            {
                await inbox.DismissAsync(driverId, tripId, ct);
                if (trip.Status == DispatchTripStatus.Searching) trip.NextAttemptAt = clock.GetUtcNow();
            }
            return true;
        }, ct);
        await NotifyAsync(driverId, ct);
    }

    public async Task ClearNotificationsAsync(Guid tripId, Guid? assignedDriver, CancellationToken ct)
    {
        IReadOnlyList<Guid> recipients = [];
        try { recipients = await inbox.ClearTripAsync(tripId, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning("Trip saved; transient delivery cleanup will expire automatically."); }
        foreach (var id in recipients.Append(assignedDriver ?? Guid.Empty).Where(x => x != Guid.Empty).Distinct())
            await NotifyAsync(id, ct);
    }

    public async Task<DispatchTripResponse> TransitionAsync(Guid driverId, Guid tripId, DispatchTripStatus target, CancellationToken ct)
    {
        var result = await drivers.WithDriverLockAsync(driverId, async driver => {
            var trip = await LockTripAsync(tripId, ct);
            var assignment = trip.Assignments.Where(x => x.DriverId == driverId).OrderByDescending(x => x.AcceptedAt).FirstOrDefault();
            if (assignment is null) throw Missing();
            if (assignment.Status == TripAssignmentStatus.Cancelled && target == DispatchTripStatus.Cancelled)
                return (Response: Map(trip, assignment, DispatchTripStatus.Cancelled), SessionId: assignment.DriverSessionId);
            if (assignment.EndedAt is not null && !(target == DispatchTripStatus.Completed && assignment.Status == TripAssignmentStatus.Completed))
                throw Conflict("TRIP_STATE_INVALID", "Lần nhận chuyến này đã kết thúc.");
            if (Map(trip, assignment).Status == target) return (Response: Map(trip, assignment), SessionId: assignment.DriverSessionId);
            var valid = target switch {
                DispatchTripStatus.Arrived => trip.Status == DispatchTripStatus.Assigned,
                DispatchTripStatus.InProgress => assignment.Status == TripAssignmentStatus.Arrived,
                DispatchTripStatus.Completed => trip.Status == DispatchTripStatus.InProgress,
                DispatchTripStatus.Cancelled => Active(trip.Status),
                _ => false
            };
            if (!valid) throw Conflict("TRIP_STATE_INVALID", "Trạng thái chuyến đi đã thay đổi. Vui lòng tải lại.");
            var now = clock.GetUtcNow(); assignment.UpdatedAt = now; trip.UpdatedAt = now;
            CustomerBookingVersion.Advance(trip);
            if (target == DispatchTripStatus.Arrived) {assignment.Status = TripAssignmentStatus.Arrived; assignment.ArrivedAt = now;}
            if (target == DispatchTripStatus.InProgress) {assignment.Status = TripAssignmentStatus.InProgress; assignment.StartedAt = now; trip.Status = target;}
            if (target == DispatchTripStatus.Completed) {
                ApplyCompletionFee(trip.Fare);
                assignment.Status = TripAssignmentStatus.Completed; assignment.EndedAt = now; trip.Status = target; trip.EndedAt = now;
                CustomerCashPayment.ConfirmOnCompletion(trip, now);
                await wallet.PostAsync(driverId, trip, now, ct);
                if(hostTripOutbox is not null)await hostTripOutbox.EnqueueCompletionAsync(trip,now,ct);
            }
            if (target == DispatchTripStatus.Cancelled)
            {
                CancelAssignment(trip, assignment, now, Options.SearchLifetimeSeconds);
            }
            YMo_BE.Services.DriverNotificationFactory.TripChanged(db, driver.Profile.AccountId, assignment, now);
            return (Response: Map(trip, assignment, target == DispatchTripStatus.Cancelled ? target : null), SessionId: assignment.DriverSessionId);
        }, ct);
        await NotifyAsync(driverId, ct);
        if (customerEvents is not null) await customerEvents.ChangedAsync(tripId, ct);
        if (target is DispatchTripStatus.Completed or DispatchTripStatus.Cancelled)
        {
            try { await sessions.TripSettledAsync(driverId, result.SessionId, ct); }
            catch (BusinessException ex) { logger.LogWarning("Trip saved; session settlement pending: {Code}", ex.Code); }
        }
        return result.Response;
    }

    public async Task<bool> EligibleAsync(DriverAggregate d, DispatchTrip trip, CancellationToken ct)
    {
        if (!Ready(d, clock.GetUtcNow()) || !DispatchVehicleClass.Matches(trip, d.Vehicle) || await BusyAsync(d.Profile.Id, ct)) return false;
        if (trip.Assignments.Any(x => x.DriverId == d.Profile.Id && x.Status == TripAssignmentStatus.Cancelled)) return false;
        var p = await db.DriverTripPreferences.AsNoTracking().SingleOrDefaultAsync(x => x.DriverId == d.Profile.Id, ct);
        if ((trip.ScheduledPickupAt is not null && p?.AcceptScheduledTrips == false) ||
            (trip.Payment == DispatchPayment.Cash ? p?.AcceptCash == false : p?.AcceptOnlinePayment == false)) return false;
        var location = await presence.GetAsync(d.Profile.Id, ct);
        return location is not null && location.SessionId == d.OpenSession!.Id && DriverPresence.Fresh(location, clock.GetUtcNow(), Options.PresenceLifetimeSeconds) &&
            grid.Disk(grid.Cell(trip.PickupLatitude, trip.PickupLongitude, Options.H3Resolution), Options.MaxSearchRing)
                .Contains(grid.Cell(location.Latitude, location.Longitude, Options.H3Resolution));
    }
    private Task<bool> BusyAsync(Guid driverId, CancellationToken ct) =>
        db.TripAssignments.AnyAsync(x => x.DriverId == driverId && x.EndedAt == null, ct);
    public async Task<DispatchTrip> LockTripAsync(Guid id, CancellationToken ct) =>
        await db.DispatchTrips.FromSqlInterpolated($"SELECT * FROM \"DispatchTrips\" WHERE \"Id\" = {id} FOR UPDATE").Include(x => x.Assignments).SingleOrDefaultAsync(ct) ?? throw Missing();
    public async Task NotifyAsync(Guid driverId, CancellationToken ct)
    {
        try { await events.ChangedAsync(driverId, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning("Dispatch saved; notification deferred to polling."); }
    }
    public static void ApplyCompletionFee(TripFare? fare)
    {
        if (fare?.FareAmount is not decimal amount || fare.CommissionAmount is not null) return;
        // New bookings carry a policy snapshot. Preserve the historical rate for legacy fares without one.
        fare.CommissionRate ??= YMo_BE.Services.PlatformFeeService.LegacyRatePercent;
        fare.CommissionAmount = decimal.Round(amount * fare.CommissionRate.Value / 100m, 0, MidpointRounding.AwayFromZero);
    }
    public static void CancelAssignment(DispatchTrip trip, TripAssignment assignment, DateTimeOffset now, int searchLifetimeSeconds)
    {
        if (!Active(trip.Status) || assignment.TripId != trip.Id || assignment.EndedAt is not null ||
            assignment.Status is not (TripAssignmentStatus.Accepted or TripAssignmentStatus.Arrived or TripAssignmentStatus.InProgress))
            throw Conflict("TRIP_STATE_INVALID", "Lần nhận chuyến này đã kết thúc.");
        var started = trip.Status == DispatchTripStatus.InProgress;
        assignment.Status = TripAssignmentStatus.Cancelled; assignment.EndedAt = now; assignment.UpdatedAt = now;
        assignment.CancelledBy = TripCancellationActor.Driver;
        assignment.CancellationReason = started ? "Tài xế hủy chuyến đang thực hiện." : "Tài xế hủy nhận chuyến.";
        trip.UpdatedAt = now;
        if (started)
        {
            trip.Status = DispatchTripStatus.Cancelled; trip.EndedAt = now;
            trip.CancelledBy = TripCancellationActor.Driver; trip.CancellationReason = assignment.CancellationReason;
            if (trip.Fare is {PaymentStatus: TripPaymentStatus.Pending} fare) fare.PaymentStatus = TripPaymentStatus.Cancelled;
        }
        else
        {
            trip.Status = DispatchTripStatus.Searching; trip.DispatchAt = now; trip.NextAttemptAt = now;
            trip.SearchUntil = now.AddSeconds(searchLifetimeSeconds);
        }
    }
    public static DispatchTripResponse Map(DispatchTrip t, TripAssignment? assignment = null, DispatchTripStatus? status = null)
    {
        assignment ??= t.Assignments.SingleOrDefault(x => x.EndedAt == null) ?? t.Assignments.SingleOrDefault(x => x.Status == TripAssignmentStatus.Completed);
        var wireStatus = status ?? (t.Status == DispatchTripStatus.Assigned && assignment?.Status == TripAssignmentStatus.Arrived ? DispatchTripStatus.Arrived : t.Status);
        return new(t.Id, wireStatus, t.PickupLatitude, t.PickupLongitude, t.DestinationLatitude, t.DestinationLongitude,
            t.PickupLabel, t.DestinationLabel, t.VehicleType, t.Payment, t.CreatedAt, t.ScheduledPickupAt, assignment?.DriverId,
            t.Status == DispatchTripStatus.Completed ? t.EndedAt : null,
            t.Fare?.FareAmount?.ToString("0", System.Globalization.CultureInfo.InvariantCulture),
            t.Fare?.CommissionAmount?.ToString("0", System.Globalization.CultureInfo.InvariantCulture),
            t.Fare?.FareAmount is decimal fare && t.Fare.CommissionAmount is decimal commission
                ? (fare - commission).ToString("0", System.Globalization.CultureInfo.InvariantCulture) : null);
    }
    public static DispatchOfferResponse Map(DriverTripNotice n, DispatchTrip trip) => new(trip.Id, n.ExpiresAt, n.PickupEtaSeconds, n.PickupDistanceMeters, Map(trip),
        trip.Fare?.FareAmount is decimal fare && trip.Fare.CommissionAmount is decimal commission ? fare - commission : null,
        trip.DistanceMeters, trip.DurationSeconds, trip.PassengerNote);
    private static BusinessException Conflict(string code, string message) => new(code, message, 409);
    public static BusinessException Missing() => new("DISPATCH_NOT_FOUND", "Không tìm thấy chuyến đi hoặc lời mời của bạn.", 404);
}
