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

public sealed class CustomerTripTrackingTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task OnlyFreshAssignedSessionLocationAndNoLocationAfterReassignment()
    {
        var h = new DispatchTestHarness(postgres);
        var driver = await h.Online();
        var owner = new CustomerIdentity("fixture-customer", Guid.NewGuid().ToString("N"));
        var tokens = new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        var route = new CustomerRouteInput(new(10.7769,106.7009),new(10.7901,106.6809),"TWO_WHEELER");
        var quote = tokens.Issue(route,new CustomerRoute("TWO_WHEELER",1500,300,"test"),"motorbike",12000,DateTimeOffset.UtcNow.AddMinutes(5),owner);
        var input = new CreateCustomerBookingInput(Guid.NewGuid(),quote.QuoteId,"motorbike",route,"Fixture pickup","Fixture destination","cash");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {["CustomerBookings:Enabled"]="true"}).Build();
        await using var db = postgres.Context();
        var reader = new CustomerTripTrackingReader(db,h.Presence,Options.Create(h.Settings),h.Sessions.Clock);
        var service = new CustomerBookingService(db,tokens,new(),Options.Create(h.Settings),h.Sessions.Clock,new DevEnvironment(),config,
            new DispatchBookingService(db,new(),h.Sessions.Clock,Options.Create(h.Settings),h.Events,h.Inbox,h.Sessions.Service(db)),reader);
        var trip = await service.CreateAsync(owner,input,default);
        Assert.Null(trip.Tracking);
        Assert.NotNull(await h.Run(s=>s.TryOfferAsync(trip.Id,new(driver.DriverId,100,500),default)));
        Assert.Null((await service.GetAsync(owner,trip.Id,default)).Tracking);
        await h.Run(s=>s.AcceptAsync(driver.DriverId,trip.Id,default));
        var old = await db.DispatchTrips.AsNoTracking().Include(t=>t.Assignments).SingleAsync(t=>t.Id==trip.Id);
        var assignment = Assert.Single(old.Assignments);
        var sample = h.Presence.Values[driver.DriverId];
        h.Presence.Values[driver.DriverId]=sample with {Available=false};
        var current=await service.GetAsync(owner,trip.Id,default);
        Assert.Equal("assigned",current.Status);
        Assert.Equal(sample.Latitude,current.Tracking!.DriverPosition!.Latitude);
        Assert.Equal(sample.ObservedAt,current.Tracking.DriverPosition.ObservedAt);
        var error=await Assert.ThrowsAsync<BusinessException>(()=>service.GetAsync(new(owner.Issuer,"different-owner"),trip.Id,default));
        Assert.Equal(404,error.StatusCode);

        h.Presence.Values[driver.DriverId]=sample with {SessionId=Guid.NewGuid()};
        Assert.Null((await service.GetAsync(owner,trip.Id,default)).Tracking!.DriverPosition);
        h.Presence.Values[driver.DriverId]=sample;
        h.Sessions.Clock.Now=h.Sessions.Clock.Now.AddSeconds(h.Settings.PresenceLifetimeSeconds+1);
        Assert.Null((await service.GetAsync(owner,trip.Id,default)).Tracking!.DriverPosition);
        h.Sessions.Clock.Now=sample.ReceivedAt;
        await h.Run(s=>s.TransitionAsync(driver.DriverId,trip.Id,DispatchTripStatus.Cancelled,default));
        Assert.Null((await service.GetAsync(owner,trip.Id,default)).Tracking);
        // A stale snapshot obtained before cancellation cannot leak the former driver's live position.
        Assert.Null((await reader.ReadAsync(old,assignment,default))!.DriverPosition);
    }

    private sealed class DevEnvironment : IHostEnvironment
    {
        public string EnvironmentName {get;set;}="Development";
        public string ApplicationName {get;set;}="Test";
        public string ContentRootPath {get;set;}=Path.GetTempPath();
        public IFileProvider ContentRootFileProvider {get;set;}=new NullFileProvider();
    }
}
