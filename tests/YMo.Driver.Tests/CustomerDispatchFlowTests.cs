using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.DTOs.Customers;
using YMo_BE.Enums;
using YMo_BE.Helpers;
using YMo_BE.Repositories;
using YMo_BE.Services.Customers;

namespace YMo.Driver.Tests;

public sealed class CustomerDispatchFlowTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task RealRedisAndPostgresManualAssignmentCancelAndVersion()
    {
        await using var h=new Flow(postgres);
        var customer=h.Owner();
        var old=h.Owner();
        var oldInput=h.Input(old);
        var pending=await h.Customer(s=>s.CreateAsync(old,oldInput,default));
        // Recreate a historical DEV booking without dispatching it on retry.
        await using (var legacyDb=postgres.Context())
            await legacyDb.DispatchTrips.Where(x=>x.Id==pending.Id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,DispatchTripStatus.PendingDispatch));
        Assert.Equal("pending-dispatch",(await h.Customer(s=>s.CreateAsync(old,oldInput,default))).Status);
        var driver=await h.Online();
        var input=h.Input(customer);
        var results=await Task.WhenAll(h.Customer(s=>s.CreateAsync(customer,input,default)),h.Customer(s=>s.CreateAsync(customer,input,default)));
        var trip=results[0];Assert.Equal(trip.Id,results[1].Id);Assert.Equal("searching",trip.Status);Assert.Equal(1,trip.Version);Assert.NotNull(trip.SearchUntil);
        Assert.Null(trip.Driver);
        Assert.True(await h.Match(trip.Id,new PickupRoute(driver.DriverId,100,500)));
        var offer=await h.Driver(s=>s.StateAsync(driver.DriverId,default));Assert.Equal(trip.Id,offer.Offer?.Id);
        Assert.Null((await h.Customer(s=>s.GetAsync(customer,trip.Id,default))).Driver);
        var other=h.Owner();
        var denied=await Assert.ThrowsAsync<BusinessException>(()=>h.Customer(s=>s.GetAsync(other,trip.Id,default)));
        Assert.Equal(404,denied.StatusCode);
        var accepts=await Task.WhenAll(h.Driver(s=>s.AcceptAsync(driver.DriverId,trip.Id,default)),h.Driver(s=>s.AcceptAsync(driver.DriverId,trip.Id,default)));
        Assert.All(accepts,x=>Assert.Equal(driver.DriverId,x.DriverId));
        var assigned=await h.Customer(s=>s.GetAsync(customer,trip.Id,default));
        Assert.Equal("assigned",assigned.Status);Assert.Equal(2,assigned.Version);Assert.NotNull(assigned.Driver);
        Assert.Equal("pending",assigned.PaymentStatus);
        await h.Driver(s=>s.TransitionAsync(driver.DriverId,trip.Id,DispatchTripStatus.Arrived,default));
        var arrived=await h.Customer(s=>s.ActiveAsync(customer,default));
        Assert.Equal("arrived",arrived.Trip?.Status);Assert.Equal(3,arrived.Trip?.Version);
        var cancels=await Task.WhenAll(h.Customer(s=>s.CancelAsync(customer,trip.Id,default)),h.Customer(s=>s.CancelAsync(customer,trip.Id,default)));
        Assert.All(cancels,x=>{Assert.Equal("cancelled",x.Status);Assert.Equal(4,x.Version);Assert.Null(x.Driver);Assert.Equal("cancelled",x.PaymentStatus);});
        Assert.Null((await h.Customer(s=>s.ActiveAsync(customer,default))).Trip);
        Assert.Null((await h.Driver(s=>s.StateAsync(driver.DriverId,default))).Trip);
        await using var db=postgres.Context();
        var assignment=await db.TripAssignments.SingleAsync(x=>x.TripId==trip.Id);
        Assert.Equal(driver.SessionId,assignment.DriverSessionId);
        Assert.Equal(TripAssignmentStatus.Cancelled,assignment.Status);
        Assert.Equal(DispatchTripStatus.PendingDispatch,(await db.DispatchTrips.SingleAsync(x=>x.Id==pending.Id)).Status);
    }

    [Fact]
    public async Task RealRedisAutoAcceptRankingAndNoDriverTimeout()
    {
        await using var h=new Flow(postgres);
        var a=await h.Online(auto:true);var b=await h.Online(auto:true);
        // Authoritative completed assignment within the local day; do not read a session counter.
        await using(var db=postgres.Context()){
            var historical=DispatchDatabaseTests.Trip();
            var completed=h.Clock.GetUtcNow().AddMinutes(-1);
            historical.CreatedAt=completed.AddMinutes(-5);historical.DispatchAt=historical.CreatedAt;
            historical.NextAttemptAt=historical.CreatedAt;historical.SearchUntil=historical.CreatedAt.AddMinutes(3);
            historical.Status=DispatchTripStatus.Completed;historical.EndedAt=completed;historical.UpdatedAt=completed;
            historical.Assignments.Add(new TripAssignment{TripId=historical.Id,DriverId=a.DriverId,
                DriverSessionId=a.SessionId,AcceptanceType=TripAcceptanceType.Automatic,Status=TripAssignmentStatus.Completed,
                AcceptedAt=completed.AddMinutes(-4),EndedAt=completed,UpdatedAt=completed});
            db.DispatchTrips.Add(historical);await db.SaveChangesAsync();
        }
        var owner=h.Owner();var trip=await h.Customer(s=>s.CreateAsync(owner,h.Input(owner),default));
        Assert.True(await h.Match(trip.Id,new PickupRoute(a.DriverId,100,500),new(b.DriverId,130,600)));
        var assigned=await h.Customer(s=>s.GetAsync(owner,trip.Id,default));Assert.Equal("assigned",assigned.Status);
        await using(var db=postgres.Context()){
            var chosen=await db.TripAssignments.SingleAsync(x=>x.TripId==trip.Id);
            Assert.Equal(b.DriverId,chosen.DriverId);Assert.Equal(TripAcceptanceType.Automatic,chosen.AcceptanceType);
        }
        await h.Customer(s=>s.CancelAsync(owner,trip.Id,default));
        await h.Presence.RemoveAsync(a.DriverId,a.SessionId,default);await h.Presence.RemoveAsync(b.DriverId,b.SessionId,default);
        var noOwner=h.Owner();var no=await h.Customer(s=>s.CreateAsync(noOwner,h.Input(noOwner),default));
        Assert.False(await h.Match(no.Id));
        h.Clock.Now=h.Clock.Now.AddSeconds(h.Options.Value.SearchLifetimeSeconds+1);
        await h.Tick();
        var unmatched=await h.Customer(s=>s.GetAsync(noOwner,no.Id,default));
        Assert.Equal("unmatched",unmatched.Status);Assert.Equal(2,unmatched.Version);Assert.Null(unmatched.Driver);
        Assert.Null((await h.Customer(s=>s.ActiveAsync(noOwner,default))).Trip);
        var retry=await h.Customer(s=>s.CreateAsync(noOwner,h.Input(noOwner),default));Assert.NotEqual(no.Id,retry.Id);
        await h.Customer(s=>s.CancelAsync(noOwner,retry.Id,default));
    }

    [Fact]
    public async Task SearchingCancelRejectsStaleAcceptanceAndNeverAssigns()
    {
        await using var h=new Flow(postgres);
        var driver=await h.Online();var owner=h.Owner();var trip=await h.Customer(s=>s.CreateAsync(owner,h.Input(owner),default));
        Assert.True(await h.Match(trip.Id,new PickupRoute(driver.DriverId,100,500)));
        var cancelled=await h.Customer(s=>s.CancelAsync(owner,trip.Id,default));
        Assert.Equal("cancelled",cancelled.Status);Assert.Equal(2,cancelled.Version);
        Assert.Null((await h.Driver(s=>s.StateAsync(driver.DriverId,default))).Offer);
        await Assert.ThrowsAsync<BusinessException>(()=>h.Driver(s=>s.AcceptAsync(driver.DriverId,trip.Id,default)));
        await using var db=postgres.Context();Assert.False(await db.TripAssignments.AnyAsync(x=>x.TripId==trip.Id));
    }

    private sealed class Flow : IAsyncDisposable
    {
        private readonly PostgresFixture pg;
        private readonly SessionHarness sessions;
        private readonly IDriverTripInbox inbox;
        private readonly TestDispatchEvents events=new();
        private readonly DispatchGrid grid=new();
        private readonly CustomerQuoteTokens tokens=new(new EphemeralDataProtectionProvider());
        public IConfigurationRoot Config {get;}=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
            ["CustomerBookings:Enabled"]="true"}).Build();
        public TestClock Clock=>sessions.Clock;
        public IOptions<DispatchOptions> Options {get;}
        public RedisDriverPresenceStore Presence {get;}
        public Flow(PostgresFixture pg)
        {
            this.pg=pg;sessions=new(pg);
            var connection=Environment.GetEnvironmentVariable("YMO_TEST_REDIS");
            if(string.IsNullOrWhiteSpace(connection))throw new InvalidOperationException("Set YMO_TEST_REDIS to an isolated real Redis.");
            Options=Microsoft.Extensions.Options.Options.Create(new DispatchOptions{Enabled=true,RedisConnection=connection,
                RedisPrefix="ymo:test:{presence}:"+Guid.NewGuid().ToString("N")+":"});
            Presence=new(Options,Clock);inbox=new RedisDriverTripInbox(Presence,Options,Clock);
        }
        public CustomerIdentity Owner()=>new("fixture-customer",Guid.NewGuid().ToString("N"));
        public CreateCustomerBookingInput Input(CustomerIdentity owner){
            var route=new CustomerRouteInput(new(10.7769,106.7009),new(10.7901,106.6809),"TWO_WHEELER");
            var quote=tokens.Issue(route,new CustomerRoute("TWO_WHEELER",1500,300,"test"),"motorbike",12000,
                DateTimeOffset.UtcNow.AddMinutes(5),owner);
            return new(Guid.NewGuid(),quote.QuoteId,"motorbike",route,"Fixture pickup","Fixture destination","cash");
        }
        public async Task<(Guid DriverId,Guid SessionId)> Online(bool auto=false){
            var d=await pg.SeedAsync();var s=await sessions.Start(d);
            if(auto){await using var db=pg.Context();db.DriverTripPreferences.Add(new(){DriverId=d.Profile.Id,AutoAcceptTrips=true});await db.SaveChangesAsync();}
            await Driver(service=>service.LocationAsync(d.Profile.Id,new(s.SessionId,10.7769,106.7009,10,Clock.Now),default));
            return (d.Profile.Id,s.SessionId);
        }
        private DriverDispatchService Service(AppDbContext db)=>new(db,new DriverRepository(db),Presence,inbox,grid,Clock,Options,
            sessions.Connections,new(Microsoft.Extensions.Options.Options.Create(sessions.Settings)),events,
            sessions.Service(db),new(db),NullLogger<DriverDispatchService>.Instance);
        public async Task<T> Driver<T>(Func<DriverDispatchService,Task<T>> f){await using var db=pg.Context();return await f(Service(db));}
        public async Task<T> Customer<T>(Func<CustomerBookingService,Task<T>> f){await using var db=pg.Context();return await f(new(db,tokens,grid,Options,Clock,
            new DevEnvironment(),Config,new DispatchBookingService(db,grid,Clock,Options,events,inbox,sessions.Service(db))));}
        public async Task<bool> Match(Guid id,params PickupRoute[] routes){await using var db=pg.Context();return await new DispatchMatcher(db,Service(db),grid,Presence,inbox,new Routing(routes),Clock,Options).MatchAsync(id,default);}
        public async Task Tick(){await using var db=pg.Context();await new DispatchMatcher(db,Service(db),grid,Presence,inbox,new Routing([]),Clock,Options).TickAsync(default);}
        public ValueTask DisposeAsync()=>Presence.DisposeAsync();
    }
    private sealed class Routing(PickupRoute[] routes):IPickupRouting
    {
        public Task<IReadOnlyList<PickupRoute>> RoutesAsync(IReadOnlyList<DriverPresence> drivers,DispatchTrip trip,CancellationToken ct)=>
            Task.FromResult<IReadOnlyList<PickupRoute>>(routes.Where(r=>drivers.Any(d=>d.DriverId==r.DriverId)).ToArray());
    }
    private sealed class DevEnvironment:IHostEnvironment
    {
        public string EnvironmentName{get;set;}="Development";
        public string ApplicationName{get;set;}="Test";
        public string ContentRootPath{get;set;}=Path.GetTempPath();
        public IFileProvider ContentRootFileProvider{get;set;}=new NullFileProvider();
    }
}
