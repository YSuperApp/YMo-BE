using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Xunit;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;
using YMo_BE.Services.Customers;

namespace YMo.Driver.Tests;

public sealed class CustomerQuoteLifetimeTests
{
    [Theory]
    [InlineData("TWO_WHEELER", 1)]
    [InlineData("DRIVE", 2)]
    public async Task New_quotes_remain_valid_for_thirty_minutes_for_each_vehicle_mode(string mode, int count)
    {
        var now = DateTimeOffset.UtcNow;
        var clock = new QuoteClock(now);
        var settings = Options.Create(new CustomerPlacesOptions {Enabled = true, ApiKey = "test-only"});
        using var http = new HttpClient(new RouteHandler());
        var routes = new CustomerRouteService(http, settings, new CustomerPlacesBudget(settings, clock));
        var tokens = new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        var service = new CustomerQuoteService(routes, new Rates(), tokens, clock);
        var input = new CustomerRouteInput(new(10.7731, 106.698), new(10.7797, 106.699), mode);

        var result = await service.PreviewAsync(input, default);

        Assert.Equal("available", result.FareStatus);
        Assert.Equal(count, result.Quotes.Count);
        Assert.All(result.Quotes, quote => {
            Assert.Equal(now.AddMinutes(30), quote.ExpiresAt);
            Assert.True(quote.Amount > 0);
        });
    }

    private sealed class QuoteClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
    private sealed class Rates : ICustomerFareRates
    {
        public Task<CustomerFareSchedule> GetAsync(CancellationToken ct) =>
            Task.FromResult(CustomerFarePolicy.Resolve(CustomerFarePolicy.Approved, false));
    }
    private sealed class RouteHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {Content = JsonContent.Create(new {
                routes = new[] {new {distanceMeters = 8200, duration = "1200s", polyline = new {encodedPolyline = "_p~iF~ps|U_ulLnnqC_mqNvxq`@"}}}
            })});
    }
}
