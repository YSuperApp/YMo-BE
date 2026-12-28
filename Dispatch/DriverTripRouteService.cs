using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.Enums;
using YMo_BE.Helpers;

namespace YMo_BE.Dispatch;

public sealed record DriverTripRouteInput([property: JsonRequired] double Latitude, [property: JsonRequired] double Longitude,
    [property: JsonRequired] double Accuracy, [property: JsonRequired] DateTimeOffset ObservedAt);
public sealed record RouteMetrics(int DistanceMeters, int DurationSeconds, string? EncodedPolyline = null);
public sealed record DriverTripRouteResponse(Guid TripId, string Target, int DistanceMeters, int DurationSeconds, DateTimeOffset GeneratedAt,
    string? EncodedPolyline = null);
public interface IActiveTripRouting
{
    Task<RouteMetrics?> RouteAsync(double originLatitude, double originLongitude, double destinationLatitude,
        double destinationLongitude, VehicleType vehicle, CancellationToken ct);
}

public sealed class DriverTripRouteService(AppDbContext db, IActiveTripRouting routing, TimeProvider clock)
{
    public async Task<DriverTripRouteResponse> ReadAsync(Guid driverId, Guid tripId, DriverTripRouteInput input, CancellationToken ct)
    {
        DriverPresence.Validate(input.Latitude, input.Longitude, input.Accuracy, input.ObservedAt, clock.GetUtcNow());
        var assignment = await db.TripAssignments.AsNoTracking().Include(x => x.Trip)
            .SingleOrDefaultAsync(x => x.DriverId == driverId && x.TripId == tripId && x.EndedAt == null, ct);
        var target = TargetFor(assignment, driverId, tripId) ?? throw DriverDispatchService.Missing();
        var trip = assignment!.Trip;
        var latitude = target == "pickup" ? trip.PickupLatitude : trip.DestinationLatitude;
        var longitude = target == "pickup" ? trip.PickupLongitude : trip.DestinationLongitude;
        var route = await routing.RouteAsync(input.Latitude, input.Longitude, latitude, longitude, trip.VehicleType, ct)
            ?? throw new BusinessException("ROUTE_NOT_FOUND", "Chưa tìm được đường đi đến điểm hẹn.", 503);
        return new(tripId, target, route.DistanceMeters, route.DurationSeconds, clock.GetUtcNow(), route.EncodedPolyline);
    }

    public static string? TargetFor(TripAssignment? assignment, Guid driverId, Guid tripId)
    {
        if (assignment is null || assignment.DriverId != driverId || assignment.TripId != tripId || assignment.EndedAt is not null ||
            assignment.Status is not (TripAssignmentStatus.Accepted or TripAssignmentStatus.Arrived or TripAssignmentStatus.InProgress) ||
            !DriverDispatchService.Active(assignment.Trip.Status)) return null;
        return assignment.Trip.Status == DispatchTripStatus.Assigned && assignment.Status == TripAssignmentStatus.Accepted ? "pickup" : "destination";
    }
}
