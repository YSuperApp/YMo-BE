using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;

namespace YMo_BE.Services.Customers;

/// <summary>Read only the accepted driver's fresh, session-matched location for the customer's own trip.</summary>
public sealed class CustomerTripTrackingReader(AppDbContext db, IDriverPresenceStore presence,
    IOptions<DispatchOptions> options, TimeProvider clock)
{
    public async Task<CustomerTripTracking?> ReadAsync(DispatchTrip trip, TripAssignment? assignment, CancellationToken ct)
    {
        if (!DriverDispatchService.Active(trip.Status) || trip.BookingQuoteNonce is null || assignment is null ||
            assignment.TripId != trip.Id || assignment.EndedAt is not null ||
            assignment.Status is not (TripAssignmentStatus.Accepted or TripAssignmentStatus.Arrived or TripAssignmentStatus.InProgress))
            return null;

        CustomerDriverPosition? location = null;
        // Redis outage must not hide the authoritative trip status or invent a position.
        try
        {
            if (options.Value.Enabled)
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(TimeSpan.FromSeconds(2));
                var sample = await presence.GetAsync(assignment.DriverId, deadline.Token);
                var now = clock.GetUtcNow();
                if (sample is not null && sample.DriverId == assignment.DriverId && sample.SessionId == assignment.DriverSessionId &&
                    DriverPresence.Fresh(sample, now, options.Value.PresenceLifetimeSeconds))
                {
                    // Never expose a previous driver's location after a cancellation or reassignment.
                    var stillAssigned = await db.TripAssignments.AsNoTracking().AnyAsync(a => a.Id == assignment.Id &&
                        a.TripId == trip.Id && a.DriverId == assignment.DriverId && a.DriverSessionId == assignment.DriverSessionId &&
                        a.EndedAt == null && a.Trip.BookingVersion == trip.BookingVersion &&
                        a.Trip.CustomerIssuer == trip.CustomerIssuer && a.Trip.CustomerSubject == trip.CustomerSubject &&
                        a.Trip.BookingQuoteNonce != null &&
                        (a.Trip.Status == DispatchTripStatus.Assigned || a.Trip.Status == DispatchTripStatus.Arrived ||
                         a.Trip.Status == DispatchTripStatus.InProgress), deadline.Token);
                    var checkedAt = clock.GetUtcNow();
                    if (stillAssigned && DriverPresence.Fresh(sample, checkedAt, options.Value.PresenceLifetimeSeconds))
                    {
                        var expires = new[] { sample.ObservedAt, sample.ReceivedAt }.Min().AddSeconds(options.Value.PresenceLifetimeSeconds);
                        location = new(sample.Latitude, sample.Longitude, sample.ObservedAt, expires);
                    }
                }
            }
        }
        catch (BusinessException ex) when (ex.Code == "DISPATCH_UNAVAILABLE") { }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }

        return new(new(trip.PickupLatitude, trip.PickupLongitude), new(trip.DestinationLatitude, trip.DestinationLongitude),
            clock.GetUtcNow(), location);
    }
}
