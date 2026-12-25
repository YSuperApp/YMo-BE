using System.ComponentModel.DataAnnotations;

namespace YMo_BE.DTOs.Customers;

// Exactly one endpoint representation is allowed: a confirmed coordinate or a manual address.
public sealed record CustomerRouteWaypoint(double? Latitude = null, double? Longitude = null, string? Address = null);
public sealed record CustomerRouteInput([Required] CustomerRouteWaypoint Origin, [Required] CustomerRouteWaypoint Destination,
    [Required] string TravelMode);
public sealed record CustomerRoutePoint(double Latitude, double Longitude);
public sealed record CustomerRoute(string TravelMode, int DistanceMeters, int DurationSeconds, string EncodedPolyline,
    CustomerRoutePoint? ResolvedOrigin = null, CustomerRoutePoint? ResolvedDestination = null);
public sealed record CustomerRouteResponse(CustomerRoute? Route);
