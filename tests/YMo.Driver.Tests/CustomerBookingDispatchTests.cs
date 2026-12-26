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

    [Fact] public async Task CashConfirmationAndReceiptAreAtomicOwnerScopedAndIdempotent()
    {
        var h = new DispatchTestHarness(postgres);
        var driver = await h.Online();
        var owner = new CustomerIdentity("fixture-customer", Guid.NewGuid().ToString("N"));
        var stranger = new CustomerIdentity(owner.Issuer, Guid.NewGuid().ToString("N"));
        var tokens = new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        await using var db = postgres.Context();
        var service = Service(db, h, tokens, null);
        var initial = await service.CreateAsync(owner, Input(tokens,owner), default);
        Assert.Equal("pending", initial.PaymentStatus); Assert.Null(initial.Receipt);
        Assert.Null((await service.LatestCompletedAsync(owner,default)).Trip);
        Assert.NotNull(await h.Run(s => s.TryOfferAsync(initial.Id, new(driver.DriverId, 120, 700), default)));
        await h.Run(s => s.AcceptAsync(driver.DriverId, initial.Id, default));
        await h.Run(s => s.TransitionAsync(driver.DriverId,initial.Id,DispatchTripStatus.Arrived,default));
        await h.Run(s => s.TransitionAsync(driver.DriverId,initial.Id,DispatchTripStatus.InProgress,default));
        Assert.Equal("pending",(await service.GetAsync(owner,initial.Id,default)).PaymentStatus);
        var wrong=await Assert.ThrowsAsync<BusinessException>(()=>h.Run(s=>s.TransitionAsync(Guid.NewGuid(),initial.Id,DispatchTripStatus.Completed,default)));
        Assert.Equal(404,wrong.StatusCode);
        await Task.WhenAll(h.Run(s => s.TransitionAsync(driver.DriverId,initial.Id,DispatchTripStatus.Completed,default)),
            h.Run(s => s.TransitionAsync(driver.DriverId,initial.Id,DispatchTripStatus.Completed,default)));
        var completed=await service.GetAsync(owner,initial.Id,default);
        Assert.Equal("completed",completed.Status); Assert.Equal("paid",completed.PaymentStatus); Assert.Equal(12000,completed.Amount);
        Assert.NotNull(completed.Receipt); Assert.Equal(completed.Receipt.CompletedAt,completed.Receipt.PaidAt); Assert.NotNull(completed.Receipt.Driver);
        Assert.Null(completed.Driver); Assert.Null(completed.Tracking);
        Assert.Equal(completed.Id,(await service.LatestCompletedAsync(owner,default)).Trip!.Id);
        Assert.Null((await service.LatestCompletedAsync(stranger,default)).Trip);
        Assert.Equal(404,(await Assert.ThrowsAsync<BusinessException>(()=>service.GetAsync(stranger,initial.Id,default))).StatusCode);
        var ledger=await db.DriverWalletTransactions.AsNoTracking().Where(x=>x.TripId==initial.Id).ToListAsync();
        Assert.Single(ledger); Assert.Equal(YMo_BE.Entities.DriverWalletTransactionType.PlatformFee,ledger[0].Type);
        // A legacy completed row without recorded cash confirmation remains unpaid; reading never backfills.
        await db.TripFares.Where(x=>x.TripId==initial.Id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.PaymentStatus,TripPaymentStatus.Pending).SetProperty(x=>x.PaidAt,(DateTimeOffset?)null));
        var legacy=await service.GetAsync(owner,initial.Id,default); Assert.Equal("pending",legacy.PaymentStatus); Assert.Null(legacy.Receipt!.PaidAt);
        await h.Run(s=>s.TransitionAsync(driver.DriverId,initial.Id,DispatchTripStatus.Completed,default));
        Assert.Equal("pending",(await service.GetAsync(owner,initial.Id,default)).PaymentStatus);
    }

    [Fact] public async Task FailedWalletPostingRollsBackCashConfirmationAndAllowsRetry()
    {
        var h=new DispatchTestHarness(postgres); var driver=await h.Online();
        var owner=new CustomerIdentity("fixture-customer",Guid.NewGuid().ToString("N"));
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        await using var db=postgres.Context();
        var service=Service(db,h,tokens,null);
        var trip=await service.CreateAsync(owner,Input(tokens,owner),default);
        Assert.NotNull(await h.Run(s=>s.TryOfferAsync(trip.Id,new(driver.DriverId,120,700),default)));
        await h.Run(s=>s.AcceptAsync(driver.DriverId,trip.Id,default));
        await h.Run(s=>s.TransitionAsync(driver.DriverId,trip.Id,DispatchTripStatus.Arrived,default));
        await h.Run(s=>s.TransitionAsync(driver.DriverId,trip.Id,DispatchTripStatus.InProgress,default));
        await db.TripFares.Where(x=>x.TripId==trip.Id).ExecuteUpdateAsync(x=>x.SetProperty(f=>f.PlatformSubsidyAmount,1m));
        var conflict=await Assert.ThrowsAsync<BusinessException>(()=>h.Run(s=>s.TransitionAsync(driver.DriverId,trip.Id,DispatchTripStatus.Completed,default)));
        Assert.Equal("TRIP_SUBSIDY_NOT_SUPPORTED",conflict.Code);
        var state=await service.GetAsync(owner,trip.Id,default);
        Assert.Equal("in-progress",state.Status); Assert.Equal("pending",state.PaymentStatus); Assert.Null(state.Receipt);
        Assert.Empty(await db.DriverWalletTransactions.AsNoTracking().Where(x=>x.TripId==trip.Id).ToListAsync());
        await db.TripFares.Where(x=>x.TripId==trip.Id).ExecuteUpdateAsync(x=>x.SetProperty(f=>f.PlatformSubsidyAmount,(decimal?)null));
        await h.Run(s=>s.TransitionAsync(driver.DriverId,trip.Id,DispatchTripStatus.Completed,default));
        Assert.Equal("paid",(await service.GetAsync(owner,trip.Id,default)).PaymentStatus);
    }

    [Fact] public async Task CancelledCashBookingNeverProducesPaidReceipt()
    {
        var h=new DispatchTestHarness(postgres);
        var owner=new CustomerIdentity("fixture-customer",Guid.NewGuid().ToString("N"));
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        await using var db=postgres.Context();
        var service=Service(db,h,tokens,null);
        var trip=await service.CreateAsync(owner,Input(tokens,owner),default);
        var cancelled=await service.CancelAsync(owner,trip.Id,default);
        Assert.Equal("cancelled",cancelled.PaymentStatus); Assert.Null(cancelled.Receipt);
        Assert.Null((await service.LatestCompletedAsync(owner,default)).Trip);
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
