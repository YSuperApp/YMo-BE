using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;
using YMo_BE.Dispatch;
using YMo_BE.Data;
using YMo_BE.Enums;
using YMo_BE.Helpers;

namespace YMo.Driver.Tests;

public sealed class ActiveTripRouteTests
{
    [Theory]
    [InlineData(DispatchTripStatus.Assigned, TripAssignmentStatus.Accepted, "pickup")]
    [InlineData(DispatchTripStatus.Assigned, TripAssignmentStatus.Arrived, "destination")]
    [InlineData(DispatchTripStatus.InProgress, TripAssignmentStatus.InProgress, "destination")]
    public void Arrival_switches_the_active_drivers_route_to_destination(DispatchTripStatus status, TripAssignmentStatus stage, string target)
    {
        var assignment = Assignment(); assignment.Trip.Status = status; assignment.Status = stage;
        Assert.Equal(target, DriverTripRouteService.TargetFor(assignment, assignment.DriverId, assignment.TripId));
    }

    [Fact]
    public void Missing_foreign_ended_and_completed_assignments_have_no_route()
    {
        var a = Assignment();
        Assert.Null(DriverTripRouteService.TargetFor(null, a.DriverId, a.TripId));
        Assert.Null(DriverTripRouteService.TargetFor(a, Guid.NewGuid(), a.TripId));
        Assert.Null(DriverTripRouteService.TargetFor(a, a.DriverId, Guid.NewGuid()));
        a.EndedAt = DateTimeOffset.UtcNow;
        Assert.Null(DriverTripRouteService.TargetFor(a, a.DriverId, a.TripId));
        a.EndedAt = null; a.Trip.Status = DispatchTripStatus.Completed;
        Assert.Null(DriverTripRouteService.TargetFor(a, a.DriverId, a.TripId));
    }

    [Theory]
    [InlineData(VehicleType.Motorcycle, "TWO_WHEELER")]
    [InlineData(VehicleType.Car, "DRIVE")]
    public async Task Active_trip_uses_real_origin_target_and_vehicle(VehicleType vehicle, string travelMode)
    {
        using var http = new HttpClient(new Handler(async request => {
            Assert.Equal("https://routes.googleapis.com/directions/v2:computeRoutes", request.RequestUri!.AbsoluteUri);
            Assert.Equal("routes.distanceMeters,routes.duration,routes.polyline.encodedPolyline", Assert.Single(request.Headers.GetValues("X-Goog-FieldMask")));
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            var body = json.RootElement;
            Assert.Equal(travelMode, body.GetProperty("travelMode").GetString());
            Assert.Equal(10.8, body.GetProperty("origin").GetProperty("location").GetProperty("latLng").GetProperty("latitude").GetDouble());
            Assert.Equal(106.9, body.GetProperty("destination").GetProperty("location").GetProperty("latLng").GetProperty("longitude").GetDouble());
            return new(HttpStatusCode.OK) {Content = new StringContent("""{"routes":[{"distanceMeters":1200,"duration":"239.5s","polyline":{"encodedPolyline":"_p~iF~ps|U_ulLnnqC_mqNvxq`@"}}]}""")};
        }));
        var route = await new GooglePickupRouting(http, Options.Create(new DispatchOptions {GoogleRoutesApiKey = "test-only"}))
            .RouteAsync(10.8, 106.7, 10.9, 106.9, vehicle, default);
        Assert.Equal(1200, route!.DistanceMeters); Assert.Equal(240, route.DurationSeconds);
        Assert.Equal("_p~iF~ps|U_ulLnnqC_mqNvxq`@", route.EncodedPolyline);
    }

    [Theory]
    [InlineData("{\"routes\":[{\"distanceMeters\":1,\"duration\":\"NaNs\"}]}")]
    [InlineData("{\"routes\":[{\"distanceMeters\":-1,\"duration\":\"10s\"}]}")]
    [InlineData("not-json")]
    public async Task Invalid_metrics_are_never_returned(string body)
    {
        using var http = new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {Content = new StringContent(body)})));
        await Assert.ThrowsAsync<BusinessException>(() => new GooglePickupRouting(http, Options.Create(new DispatchOptions {GoogleRoutesApiKey = "test-only"}))
            .RouteAsync(10.8, 106.7, 10.9, 106.9, VehicleType.Car, default));
    }

    [Fact]
    public async Task Stale_or_invalid_gps_is_rejected_before_database_or_routing_work()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=unused;Username=unused").Options);
        using var http = new HttpClient(new Handler(_ => throw new InvalidOperationException("Must not route invalid GPS")));
        var router = new GooglePickupRouting(http, Options.Create(new DispatchOptions {GoogleRoutesApiKey = "test-only"}));
        var service = new DriverTripRouteService(db, router, TimeProvider.System);
        foreach (var input in new[] {
            new DriverTripRouteInput(10.8, 106.7, 10, DateTimeOffset.UtcNow.AddMinutes(-2)),
            new DriverTripRouteInput(10.8, 106.7, 101, DateTimeOffset.UtcNow),
            new DriverTripRouteInput(91, 106.7, 10, DateTimeOffset.UtcNow)}) {
            var error = await Assert.ThrowsAsync<BusinessException>(() => service.ReadAsync(Guid.NewGuid(), Guid.NewGuid(), input, default));
            Assert.Equal("LOCATION_INVALID", error.Code);
        }
    }

    [Fact]
    public async Task Missing_routes_and_upstream_failures_do_not_become_zero_estimates()
    {
        using var emptyHttp = new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {Content = new StringContent("{\"routes\":[]}")})));
        var options = Options.Create(new DispatchOptions {GoogleRoutesApiKey = "test-only"});
        Assert.Null(await new GooglePickupRouting(emptyHttp, options).RouteAsync(10.8, 106.7, 10.9, 106.9, VehicleType.Car, default));
        using var unavailableHttp = new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))));
        await Assert.ThrowsAsync<BusinessException>(() => new GooglePickupRouting(unavailableHttp, options).RouteAsync(10.8, 106.7, 10.9, 106.9, VehicleType.Car, default));
    }

    private static TripAssignment Assignment()
    {
        var trip = new DispatchTrip {Status = DispatchTripStatus.Assigned};
        return new() {TripId = trip.Id, Trip = trip, DriverId = Guid.NewGuid(), Status = TripAssignmentStatus.Accepted};
    }
    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => respond(request);
    }
}
