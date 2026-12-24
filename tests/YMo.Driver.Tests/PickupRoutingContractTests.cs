using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;
using YMo_BE.Dispatch;
using YMo_BE.Enums;
using YMo_BE.Helpers;

namespace YMo.Driver.Tests;

public sealed class PickupRoutingContractTests
{
    [Theory]
    [InlineData(VehicleType.Motorcycle, "TWO_WHEELER")]
    [InlineData(VehicleType.Car, "DRIVE")]
    public async Task MatrixRequestUsesDocumentedEndpointHeadersAndDriverToPickupCoordinates(VehicleType type, string mode)
    {
        var driver = new DriverPresence(Guid.NewGuid(), Guid.NewGuid(), 10.7769, 106.7009, 10,
            TestData.Now, TestData.Now, "89659831233ffff", true);
        var trip = DispatchDatabaseTests.Trip(); trip.VehicleType = type;
        trip.PickupLatitude = 10.7901; trip.PickupLongitude = 106.6809;
        using var client = new HttpClient(new Handler(async request => {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://routes.googleapis.com/distanceMatrix/v2:computeRouteMatrix", request.RequestUri!.AbsoluteUri);
            Assert.Equal("dispatch-only-test-key", Assert.Single(request.Headers.GetValues("X-Goog-Api-Key")));
            Assert.Equal("originIndex,destinationIndex,status,condition,distanceMeters,duration", Assert.Single(request.Headers.GetValues("X-Goog-FieldMask")));
            Assert.Equal("application/json", request.Content!.Headers.ContentType!.MediaType);
            using var json = JsonDocument.Parse(await request.Content.ReadAsStringAsync());
            var body = json.RootElement;
            Assert.Equal(mode, body.GetProperty("travelMode").GetString());
            Assert.Equal("TRAFFIC_AWARE", body.GetProperty("routingPreference").GetString());
            var origin = body.GetProperty("origins")[0].GetProperty("waypoint").GetProperty("location").GetProperty("latLng");
            var destination = body.GetProperty("destinations")[0].GetProperty("waypoint").GetProperty("location").GetProperty("latLng");
            Assert.Equal(driver.Latitude, origin.GetProperty("latitude").GetDouble());
            Assert.Equal(driver.Longitude, origin.GetProperty("longitude").GetDouble());
            Assert.Equal(trip.PickupLatitude, destination.GetProperty("latitude").GetDouble());
            Assert.Equal(trip.PickupLongitude, destination.GetProperty("longitude").GetDouble());
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""[{"status":{},"condition":"ROUTE_EXISTS","distanceMeters":700,"duration":"120s"}]""") };
        }));
        var routes = await new GooglePickupRouting(client, Options.Create(new DispatchOptions { GoogleRoutesApiKey = "dispatch-only-test-key" }))
            .RoutesAsync([driver], trip, default);
        var result = Assert.Single(routes);
        Assert.Equal(driver.DriverId, result.DriverId); Assert.Equal(120, result.Seconds); Assert.Equal(700, result.Meters);
    }

    [Fact] public void DispatchAndCustomerKeysBindIndependently()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Dispatch:GoogleRoutesApiKey"] = "dispatch-only-test-key", ["CustomerPlaces:ApiKey"] = "customer-only-test-key" }).Build();
        var services = new ServiceCollection().AddLogging();
        services.AddSingleton<IConfiguration>(config);
        services.AddOptions<DispatchOptions>().BindConfiguration("Dispatch");
        services.AddCustomerPlaces(config);
        using var provider = services.BuildServiceProvider();
        Assert.Equal("dispatch-only-test-key", provider.GetRequiredService<IOptions<DispatchOptions>>().Value.GoogleRoutesApiKey);
        Assert.Equal("customer-only-test-key", provider.GetRequiredService<IOptions<CustomerPlacesOptions>>().Value.ApiKey);
    }

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => respond(request);
    }
}
