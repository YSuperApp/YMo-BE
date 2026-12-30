using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using YMo_BE.Data;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;
using YMo_BE.Services.Customers;

namespace YMo_BE.Dispatch;

public sealed class DispatchBookingService(AppDbContext db, DispatchGrid grid, TimeProvider clock,
    IOptions<DispatchOptions> settings, IDispatchEvents events, IDriverTripInbox inbox, IDriverSessionService? sessions = null, ICustomerTripEvents? customerEvents = null)
{
    public async Task<DispatchTripResponse> CreateAsync(CustomerIdentity owner, CreateDispatchTripInput input, CancellationToken ct)
    {
        if (!settings.Value.Enabled) throw new BusinessException("DISPATCH_DISABLED", "Điều phối chuyến chưa được bật.", 503);
        static bool Label(string? text) => !string.IsNullOrWhiteSpace(text) && text.Trim().Length <= 180 && !text.Any(char.IsControl);
        if (input.RequestId == Guid.Empty || !DispatchGrid.Valid(input.PickupLatitude, input.PickupLongitude) ||
            !DispatchGrid.Valid(input.DestinationLatitude, input.DestinationLongitude) || !Label(input.PickupLabel) || !Label(input.DestinationLabel) ||
            !Enum.IsDefined(input.VehicleType) || !Enum.IsDefined(input.Payment))
            throw new BusinessException("BOOKING_INVALID", "Điểm đón, điểm trả hoặc tùy chọn chuyến đi không hợp lệ.", 400);
        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Serialize only retries for this authenticated owner/request, including simultaneous first creates.
        var key = JsonSerializer.Serialize(new[] { owner.Issuer, owner.Subject, input.RequestId.ToString("D") });
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
        var existing = await db.DispatchTrips.AsNoTracking().Include(x => x.Assignments).SingleOrDefaultAsync(x => x.CustomerIssuer == owner.Issuer &&
            x.CustomerSubject == owner.Subject && x.RequestId == input.RequestId, ct);
        if (existing is not null)
        {
            if (existing.PickupLatitude != input.PickupLatitude || existing.PickupLongitude != input.PickupLongitude ||
                existing.DestinationLatitude != input.DestinationLatitude || existing.DestinationLongitude != input.DestinationLongitude ||
                existing.PickupLabel != input.PickupLabel.Trim() || existing.DestinationLabel != input.DestinationLabel.Trim() ||
                existing.VehicleType != input.VehicleType || existing.Payment != input.Payment || existing.ScheduledPickupAt != input.ScheduledPickupAt)
                throw new BusinessException("BOOKING_REQUEST_REUSED", "Mã yêu cầu đã được dùng cho một chuyến khác.", 409);
            await tx.CommitAsync(ct); return DriverDispatchService.Map(existing);
        }
        var now = clock.GetUtcNow();
        if (input.ScheduledPickupAt is { } scheduled && (scheduled < now || scheduled > now.AddDays(30)))
            throw new BusinessException("SCHEDULE_INVALID", "Thời gian đặt trước cần nằm trong 30 ngày tới.", 400);
        var dispatchAt = input.ScheduledPickupAt?.AddMinutes(-15) is { } start && start > now ? start : now;
        var trip = new DispatchTrip { RequestId = input.RequestId, CustomerIssuer = owner.Issuer, CustomerSubject = owner.Subject,
            PickupLatitude = input.PickupLatitude, PickupLongitude = input.PickupLongitude,
            DestinationLatitude = input.DestinationLatitude, DestinationLongitude = input.DestinationLongitude,
            PickupLabel = input.PickupLabel.Trim(), DestinationLabel = input.DestinationLabel.Trim(),
            VehicleType = input.VehicleType, Payment = input.Payment, ScheduledPickupAt = input.ScheduledPickupAt,
            PickupCell = grid.Cell(input.PickupLatitude, input.PickupLongitude, settings.Value.H3Resolution),
            CreatedAt = now, UpdatedAt = now, DispatchAt = dispatchAt, NextAttemptAt = dispatchAt, SearchUntil = dispatchAt.AddSeconds(settings.Value.SearchLifetimeSeconds) };
        await YMo_BE.Services.PlatformFeeService.SnapshotAsync(db, trip.Fare!, ct);
        db.DispatchTrips.Add(trip); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return DriverDispatchService.Map(trip);
    }
    public async Task<DispatchTripResponse> GetAsync(CustomerIdentity owner, Guid id, CancellationToken ct) =>
        DriverDispatchService.Map(await db.DispatchTrips.AsNoTracking().Include(x => x.Assignments).SingleOrDefaultAsync(x => x.Id == id &&
            x.CustomerIssuer == owner.Issuer && x.CustomerSubject == owner.Subject, ct) ?? throw DriverDispatchService.Missing());

    public async Task<DispatchTripResponse> CancelAsync(CustomerIdentity owner, Guid id, CancellationToken ct, bool quoteBoundOnly = false)
    {
        db.ChangeTracker.Clear(); await using var tx = await db.Database.BeginTransactionAsync(ct);
        var trip = await db.DispatchTrips.FromSqlInterpolated($"SELECT * FROM \"DispatchTrips\" WHERE \"Id\" = {id} FOR UPDATE").Include(x => x.Assignments).SingleOrDefaultAsync(ct)
            ?? throw DriverDispatchService.Missing();
        if (trip.CustomerIssuer != owner.Issuer || trip.CustomerSubject != owner.Subject ||
            (quoteBoundOnly && trip.BookingQuoteNonce is null)) throw DriverDispatchService.Missing();
        if (trip.Status == DispatchTripStatus.InProgress || trip.Status == DispatchTripStatus.Completed ||
            (quoteBoundOnly && trip.Status == DispatchTripStatus.Unmatched))
            throw new BusinessException("TRIP_CANNOT_CANCEL", "Chuyến đã bắt đầu hoặc hoàn tất nên không thể hủy tại đây.", 409);
        var now = clock.GetUtcNow();
        var wasPendingDispatch = trip.Status == DispatchTripStatus.PendingDispatch;
        var assignment = trip.Assignments.SingleOrDefault(x => x.EndedAt == null);
        if (trip.Status != DispatchTripStatus.Cancelled)
        {
            trip.Status = DispatchTripStatus.Cancelled; trip.CancelledBy = TripCancellationActor.Customer;
            trip.CancellationReason = "Khách hàng hủy chuyến."; trip.EndedAt = now; trip.UpdatedAt = now;
            CustomerBookingVersion.Advance(trip);
            if (assignment is not null) { assignment.Status = TripAssignmentStatus.Cancelled; assignment.CancelledBy = TripCancellationActor.Customer;
                assignment.CancellationReason = trip.CancellationReason; assignment.EndedAt = now; assignment.UpdatedAt = now; }
            if (trip.Fare is {PaymentStatus: TripPaymentStatus.Pending} fare) fare.PaymentStatus = TripPaymentStatus.Cancelled;
            if (assignment is not null)
            {
                var accountId = await db.DriverProfiles.Where(x => x.Id == assignment.DriverId).Select(x => x.AccountId).SingleAsync(ct);
                YMo_BE.Services.DriverNotificationFactory.TripChanged(db, accountId, assignment, now);
            }
        }
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        if (customerEvents is not null && trip.BookingQuoteNonce is not null) await customerEvents.ChangedAsync(id, ct);
        // PendingDispatch has never sent an offer. No Redis dependency in Phase06/off mode.
        if (wasPendingDispatch) return DriverDispatchService.Map(trip);
        IReadOnlyList<Guid> recipients = [];
        try { recipients = await inbox.ClearTripAsync(id, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { /* DB status prevents stale acceptance; cache TTL cleans up. */ }
        foreach (var driverId in recipients.Append(assignment?.DriverId ?? Guid.Empty).Where(x => x != Guid.Empty).Distinct())
        { try { await events.ChangedAsync(driverId, ct); } catch (Exception ex) when (ex is not OperationCanceledException) { /* REST recovers missed invalidations. */ } }
        if (assignment is not null && sessions is not null)
        { try { await sessions.TripSettledAsync(assignment.DriverId, assignment.DriverSessionId, ct); } catch (BusinessException) { /* Session monitor retries settlement. */ } }
        return DriverDispatchService.Map(trip);
    }
}
