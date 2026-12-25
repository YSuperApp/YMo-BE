using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;
using YMo_BE.Dispatch;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;
using YMo_BE.Services.Customers;

namespace YMo.Driver.Tests;

public sealed class CustomerBookingDispatchTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Theory]
    [InlineData(null)]
    [InlineData("false")]
    public async Task NewBookingEntersDispatchAndReachesOnlineDriver(string? legacySetting)
    {
        var h = new DispatchTestHarness(postgres); var driver = await h.Online();
        var owner = new CustomerIdentity("fixture-customer", Guid.NewGuid().ToString("N"));
        var tokens = new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        var input = Input(tokens, owner);
        await using var db = postgres.Context();
        var service = Service(db, h, tokens, legacySetting);
        var trip = await service.CreateAsync(owner, input, default);
        Assert.Equal("searching", trip.Status); Assert.NotNull(trip.SearchUntil);
        var retried = await service.CreateAsync(owner, input, default);
        Assert.Equal(trip.Id, retried.Id);
        Assert.NotNull(await h.Run(s => s.TryOfferAsync(trip.Id, new(driver.DriverId, 120, 700), default)));
        Assert.Equal(trip.Id, (await h.Run(s => s.StateAsync(driver.DriverId, default))).Offer?.Id);
    }

    [Fact] public async Task DisabledDispatchRejectsBookingWithoutPersistingPendingRequest()
    {
        var h = new DispatchTestHarness(postgres); h.Settings.Enabled = false;
        var owner = new CustomerIdentity("fixture-customer", Guid.NewGuid().ToString("N"));
        var tokens = new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        await using var db = postgres.Context();
        var service = Service(db, h, tokens, null);
        var input = Input(tokens, owner);
        var error = await Assert.ThrowsAsync<BusinessException>(() => service.CreateAsync(owner, input, default));
        Assert.Equal("DISPATCH_UNAVAILABLE", error.Code); Assert.Equal(503, error.StatusCode);
        Assert.False(await db.DispatchTrips.AnyAsync(t => t.RequestId == input.RequestId));
    }

    [Fact] public async Task RetryingHistoricalPendingBookingDoesNotDispatchIt()
    {
        var h = new DispatchTestHarness(postgres);
        var owner = new CustomerIdentity("fixture-customer", Guid.NewGuid().ToString("N"));
        var tokens = new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        var input = Input(tokens, owner);
        await using (var db = postgres.Context())
        {
            var trip = await Service(db, h, tokens, null).CreateAsync(owner, input, default);
            await db.DispatchTrips.Where(t => t.Id == trip.Id).ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, DispatchTripStatus.PendingDispatch));
        }
        await using var retryDb = postgres.Context();
        Assert.Equal("pending-dispatch", (await Service(retryDb, h, tokens, null).CreateAsync(owner, input, default)).Status);
    }

    private static CreateCustomerBookingInput Input(CustomerQuoteTokens tokens, CustomerIdentity owner)
    {
        var route = new CustomerRouteInput(new(10.7769, 106.7009), new(10.7901, 106.6809), "TWO_WHEELER");
        var quote = tokens.Issue(route, new CustomerRoute("TWO_WHEELER", 1500, 300, "test"), "motorbike", 12000,
            DateTimeOffset.UtcNow.AddMinutes(5), owner);
        return new(Guid.NewGuid(), quote.QuoteId, "motorbike", route, "Fixture pickup", "Fixture destination", "cash");
    }

    private static CustomerBookingService Service(YMo_BE.Data.AppDbContext db, DispatchTestHarness h, CustomerQuoteTokens tokens, string? legacySetting)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["CustomerBookings:Enabled"] = "true", ["CustomerBookings:DispatchEnabled"] = legacySetting }).Build();
        return new(db, tokens, new(), Options.Create(h.Settings), h.Sessions.Clock, new DevEnvironment(), config,
            new DispatchBookingService(db, new(), h.Sessions.Clock, Options.Create(h.Settings), h.Events, h.Inbox, h.Sessions.Service(db)));
    }

    private sealed class DevEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "Test";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
