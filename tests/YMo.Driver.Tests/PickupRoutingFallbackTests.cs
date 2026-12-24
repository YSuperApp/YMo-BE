using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Xunit;
using YMo_BE.Dispatch;
using YMo_BE.Enums;
using YMo_BE.Helpers;

namespace YMo.Driver.Tests;

public sealed class PickupRoutingFallbackTests
{
    private const string Denied = """[{"error":{"code":403,"status":"PERMISSION_DENIED","details":[{"reason":"ACCESS_DENIED"}]}}]""";
    private const string Route = """{"routes":[{"distanceMeters":700,"duration":"120.5s"}]}""";

    [Theory]
    [InlineData(VehicleType.Motorcycle, "TWO_WHEELER")]
    [InlineData(VehicleType.Car, "DRIVE")]
    public async Task MatrixAccessDeniedCanUseActualGoogleRouteWithSameKey(VehicleType type, string mode)
    {
        var driver = Presence(); var trip = DispatchDatabaseTests.Trip(); trip.VehicleType = type;
        trip.PickupLatitude = 10.7901; trip.PickupLongitude = 106.6809;
        var handler = new Handler(async request => {
            if (request.RequestUri!.AbsolutePath.Contains("distanceMatrix")) return Reply(HttpStatusCode.Forbidden, Denied);
            Assert.Equal("https://routes.googleapis.com/directions/v2:computeRoutes", request.RequestUri.AbsoluteUri);
            Assert.Equal("test-key", Assert.Single(request.Headers.GetValues("X-Goog-Api-Key")));
            Assert.Equal("routes.distanceMeters,routes.duration", Assert.Single(request.Headers.GetValues("X-Goog-FieldMask")));
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            var body = json.RootElement;
            Assert.Equal(mode, body.GetProperty("travelMode").GetString());
            Assert.Equal("TRAFFIC_UNAWARE", body.GetProperty("routingPreference").GetString());
            Assert.False(body.GetProperty("computeAlternativeRoutes").GetBoolean());
            var origin = body.GetProperty("origin").GetProperty("location").GetProperty("latLng");
            var destination = body.GetProperty("destination").GetProperty("location").GetProperty("latLng");
            Assert.Equal(driver.Latitude, origin.GetProperty("latitude").GetDouble());
            Assert.Equal(driver.Longitude, origin.GetProperty("longitude").GetDouble());
            Assert.Equal(trip.PickupLatitude, destination.GetProperty("latitude").GetDouble());
            Assert.Equal(trip.PickupLongitude, destination.GetProperty("longitude").GetDouble());
            return Reply(HttpStatusCode.OK, Route);
        });
        using var client = new HttpClient(handler);
        var routes = await Service(client).RoutesAsync([driver], trip, default);
        var route = Assert.Single(routes);
        Assert.Equal(driver.DriverId, route.DriverId); Assert.Equal(121, route.Seconds); Assert.Equal(700, route.Meters);
        Assert.Equal(2, handler.Calls);
    }

    [Fact] public async Task DenialOfBothMethodsStopsBeforeRequestingOtherDrivers()
    {
        var handler = new Handler(_ => Task.FromResult(Reply(HttpStatusCode.Forbidden, Denied)));
        using var client = new HttpClient(handler);
        var error = await Assert.ThrowsAsync<BusinessException>(() => Service(client).RoutesAsync([Presence(), Presence(), Presence()], DispatchDatabaseTests.Trip(), default));
        Assert.Equal("ROUTING_UNAVAILABLE", error.Code); Assert.Equal(2, handler.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task OtherMatrixFailuresDoNotTriggerFallback(HttpStatusCode status)
    {
        var handler = new Handler(_ => Task.FromResult(Reply(status, Denied)));
        using var client = new HttpClient(handler);
        await Assert.ThrowsAsync<BusinessException>(() => Service(client).RoutesAsync([Presence()], DispatchDatabaseTests.Trip(), default));
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("bad-json")]
    [InlineData("{\"routes\":[{\"distanceMeters\":-1,\"duration\":\"120s\"}]}")]
    [InlineData("{\"routes\":[{\"distanceMeters\":700,\"duration\":\"NaNs\"}]}")]
    [InlineData("{\"routes\":[{\"distanceMeters\":700,\"duration\":\"86401s\"}]}")]
    [InlineData("{\"routes\":[{},{}]}")]
    public async Task InvalidFallbackResponseNeverInventsRoute(string body)
    {
        var handler = new Handler(request => Task.FromResult(request.RequestUri!.AbsolutePath.Contains("distanceMatrix")
            ? Reply(HttpStatusCode.Forbidden, Denied) : Reply(HttpStatusCode.OK, body)));
        using var client = new HttpClient(handler);
        await Assert.ThrowsAsync<BusinessException>(() => Service(client).RoutesAsync([Presence()], DispatchDatabaseTests.Trip(), default));
    }

    [Fact] public async Task NoRoadRouteExcludesDriver()
    {
        var handler = new Handler(request => Task.FromResult(request.RequestUri!.AbsolutePath.Contains("distanceMatrix")
            ? Reply(HttpStatusCode.Forbidden, Denied) : Reply(HttpStatusCode.OK, "{\"routes\":[]}")));
        using var client = new HttpClient(handler);
        Assert.Empty(await Service(client).RoutesAsync([Presence()], DispatchDatabaseTests.Trip(), default));
    }

    [Fact] public async Task CandidateBatchUsesAtMostThreeParallelFallbackRequests()
    {
        var active = 0; var maximum = 0;
        var handler = new Handler(async request => {
            if (request.RequestUri!.AbsolutePath.Contains("distanceMatrix")) return Reply(HttpStatusCode.Forbidden, Denied);
            var running = Interlocked.Increment(ref active);
            int observed;
            do { observed = Volatile.Read(ref maximum); if (observed >= running) break; }
            while (Interlocked.CompareExchange(ref maximum, running, observed) != observed);
            await Task.Yield();
            Interlocked.Decrement(ref active);
            return Reply(HttpStatusCode.OK, Route);
        });
        using var client = new HttpClient(handler);
        var drivers = Enumerable.Range(0, 10).Select(_ => Presence()).ToArray();
        var routes = await Service(client).RoutesAsync(drivers, DispatchDatabaseTests.Trip(), default);
        Assert.Equal(drivers.Length, routes.Count); Assert.InRange(maximum, 1, 3); Assert.Equal(11, handler.Calls);
        Assert.Equal(drivers.Select(d => d.DriverId).Order(), routes.Select(r => r.DriverId).Order());
    }

    private static GooglePickupRouting Service(HttpClient client) => new(client, Options.Create(new DispatchOptions { GoogleRoutesApiKey = "test-key" }));
    [Fact] public async Task CallerCancellationStopsBeforeOtherFallbackRequests()
    {
        using var cancellation = new CancellationTokenSource();
        var handler = new Handler(request => {
            if (request.RequestUri!.AbsolutePath.Contains("distanceMatrix")) return Task.FromResult(Reply(HttpStatusCode.Forbidden, Denied));
            cancellation.Cancel();
            return Task.FromCanceled<HttpResponseMessage>(cancellation.Token);
        });
        using var client = new HttpClient(handler);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Service(client).RoutesAsync([Presence(), Presence()], DispatchDatabaseTests.Trip(), cancellation.Token));
        Assert.Equal(2, handler.Calls);
    }

    [Fact] public async Task CandidateLimitRejectsBatchBeforeAnyProviderCall()
    {
        var handler = new Handler(_ => Task.FromResult(Reply(HttpStatusCode.OK, Route)));
        using var client = new HttpClient(handler);
        var service = new GooglePickupRouting(client, Options.Create(new DispatchOptions { GoogleRoutesApiKey = "test-key", MaxCandidates = 1 }));
        await Assert.ThrowsAsync<BusinessException>(() => service.RoutesAsync([Presence(), Presence()], DispatchDatabaseTests.Trip(), default));
        Assert.Equal(0, handler.Calls);
    }

    [Fact] public async Task OversizedFallbackResponseIsRejected()
    {
        var handler = new Handler(request => Task.FromResult(request.RequestUri!.AbsolutePath.Contains("distanceMatrix")
            ? Reply(HttpStatusCode.Forbidden, Denied) : Reply(HttpStatusCode.OK, new string('x', 262145))));
        using var client = new HttpClient(handler);
        await Assert.ThrowsAsync<BusinessException>(() => Service(client).RoutesAsync([Presence()], DispatchDatabaseTests.Trip(), default));
        Assert.Equal(2, handler.Calls);
    }

    private static DriverPresence Presence() => new(Guid.NewGuid(), Guid.NewGuid(), 10.7769, 106.7009, 10, TestData.Now, TestData.Now, "89659831233ffff", true);
    private static HttpResponseMessage Reply(HttpStatusCode status, string body) => new(status) { Content = new StringContent(body) };
    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        private int calls;
        public int Calls => calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        { Interlocked.Increment(ref calls); return respond(request); }
    }
}
