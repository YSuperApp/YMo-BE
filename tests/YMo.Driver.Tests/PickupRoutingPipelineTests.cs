using System.Net;
using Microsoft.Extensions.Options;
using Xunit;
using YMo_BE.Dispatch;
using YMo_BE.Helpers;

namespace YMo.Driver.Tests;

public sealed class PickupRoutingPipelineTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Theory]
    [InlineData(HttpStatusCode.OK, HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.Forbidden, HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.Forbidden, HttpStatusCode.OK)]
    public async Task ProviderResponseDeterminesWhetherEligibleDriverReceivesOffer(HttpStatusCode status, HttpStatusCode fallbackStatus)
    {
        var h = new DispatchTestHarness(postgres);
        var driver = await h.Online(); var trip = await h.Book();
        var handler = new Provider(status, fallbackStatus); using var http = new HttpClient(handler);
        var routing = new GooglePickupRouting(http, Options.Create(new DispatchOptions { GoogleRoutesApiKey = "test-only" }));
        await using (var db = postgres.Context())
        {
            var matcher = new DispatchMatcher(db, h.Service(db), new(), h.Presence, h.Inbox, routing,
                h.Sessions.Clock, Options.Create(h.Settings));
            if (status == HttpStatusCode.Forbidden && fallbackStatus == HttpStatusCode.Forbidden)
            {
                var error = await Assert.ThrowsAsync<BusinessException>(() => matcher.MatchAsync(trip.Id, default));
                Assert.Equal("ROUTING_UNAVAILABLE", error.Code);
            }
            else Assert.True(await matcher.MatchAsync(trip.Id, default));
        }
        Assert.Equal(status == HttpStatusCode.Forbidden ? 2 : 1, handler.Calls);
        var state = await h.Run(s => s.StateAsync(driver.DriverId, default));
        if (status == HttpStatusCode.OK || fallbackStatus == HttpStatusCode.OK) Assert.Equal(trip.Id, state.Offer?.Id);
        else Assert.Null(state.Offer);
        Assert.Null(state.Trip);
        Assert.True((await h.Sessions.Run(s => s.CurrentAsync(driver.DriverId, default)))!.IsOnline);
    }

    private sealed class Provider(HttpStatusCode status, HttpStatusCode fallbackStatus) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            var fallback = request.RequestUri!.AbsolutePath.Contains("directions");
            var responseStatus = fallback ? fallbackStatus : status;
            var body = responseStatus == HttpStatusCode.OK
                ? fallback ? """{"routes":[{"distanceMeters":700,"duration":"120s"}]}"""
                : """[{"status":{},"condition":"ROUTE_EXISTS","distanceMeters":700,"duration":"120s"}]"""
                : """[{"error":{"code":403,"status":"PERMISSION_DENIED","details":[{"reason":"ACCESS_DENIED"}]}}]""";
            return Task.FromResult(new HttpResponseMessage(responseStatus) { Content = new StringContent(body) });
        }
    }
}
