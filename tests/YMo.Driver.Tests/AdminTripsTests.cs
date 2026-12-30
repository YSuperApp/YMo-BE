using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Http.Json;
using Xunit;
using YMo_BE.Dispatch;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class AdminTripsTests(PostgresFixture postgres):IClassFixture<PostgresFixture>
{
    private static DispatchTrip Trip(DateTimeOffset at,string code,DispatchTripStatus status=DispatchTripStatus.Searching){
        var trip=DispatchDatabaseTests.Trip();trip.TripCode=code;trip.CreatedAt=trip.DispatchAt=trip.NextAttemptAt=trip.UpdatedAt=at;trip.SearchUntil=at.AddMinutes(3);trip.Status=status;return trip;
    }
    [Fact] public async Task DefaultListIncludesHistoricalTripsAndPaginatesBeyondOverviewLimit(){
        await using var db=postgres.Context();
        for(var i=0;i<25;i++)db.DispatchTrips.Add(Trip(TestData.Now.AddDays(-60).AddMinutes(i),"OLD-"+i));
        await db.SaveChangesAsync();var service=new AdminTripsService(db,new TestClock(TestData.Now));
        var first=await service.ListAsync(new(){Search="OLD-",PageSize=20},default);
        var second=await service.ListAsync(new(){Search="OLD-",PageSize=20,Page=2},default);
        Assert.Equal(25,first.TotalCount);Assert.Equal(20,first.Items.Count);Assert.Equal(5,second.Items.Count);
        Assert.Empty(first.Items.Select(t=>t.Id).Intersect(second.Items.Select(t=>t.Id)));
        Assert.True(first.Items[0].CreatedAt>second.Items[0].CreatedAt);
    }
    [Fact] public async Task FiltersUseVietnamDayBoundsAndNamedStatuses(){
        await using var db=postgres.Context();var day=DriverTime.LocalDate(TestData.Now).AddDays(-4);var start=DriverTime.DayBounds(day).Start;
        var code="DATE-"+Guid.NewGuid().ToString("N")[..8];
        db.AddRange(Trip(start.AddSeconds(-1),code+"-before"),Trip(start,code+"-start",DispatchTripStatus.Completed),Trip(start.AddHours(23),code+"-cancelled",DispatchTripStatus.Cancelled),Trip(start.AddDays(1),code+"-after"));
        await db.SaveChangesAsync();var service=new AdminTripsService(db,new TestClock(TestData.Now));
        var page=await service.ListAsync(new(){Search=code,FromDate=day,ToDate=day},default);Assert.Equal(2,page.TotalCount);
        Assert.Single((await service.ListAsync(new(){Search=code,Status="Completed",FromDate=day,ToDate=day},default)).Items);
        Assert.Empty((await service.ListAsync(new(){Search=code,Status="Assigned"},default)).Items);
    }
    [Fact] public async Task CustomerNameSearchAndUnassignedTripDisplayUsePersistedData(){
        await using var db=postgres.Context();var code="NAME-"+Guid.NewGuid().ToString("N")[..8];var trip=Trip(TestData.Now.AddDays(-30),code);
        var name="Customer "+Guid.NewGuid().ToString("N");
        db.Set<YMo_BE.Entities.CustomerProfile>().Add(new(){Issuer=trip.CustomerIssuer,Subject=trip.CustomerSubject,DisplayName=name});db.DispatchTrips.Add(trip);await db.SaveChangesAsync();
        var page=await new AdminTripsService(db,new TestClock(TestData.Now)).ListAsync(new(){Search=name.ToUpperInvariant()},default);
        var row=Assert.Single(page.Items);Assert.Equal(trip.Id,row.Id);Assert.Equal(name,row.Customer);Assert.Equal("Chưa có tài xế",row.Driver);Assert.Null(row.Fare);
    }
    [Fact] public async Task InvalidFiltersAreRejected(){
        await using var db=postgres.Context();var service=new AdminTripsService(db,new TestClock(TestData.Now));
        foreach(var query in new AdminTripListInput[]{new(){Page=0},new(){PageSize=51},new(){Status="1"},new(){Status="bad"},new(){Search=new string('x',151)},new(){FromDate=new(2026,12,2),ToDate=new(2026,12,1)}})
            Assert.Equal(400,(await Assert.ThrowsAsync<BusinessException>(()=>service.ListAsync(query,default))).StatusCode);
    }
    [Fact] public async Task ApiRequiresDatabaseSuperadminSessionAndValidatesFilters(){
        const string email="trips-admin@example.test",password="Synthetic-trips-only-123!";
        await using(var db=postgres.Context())await new AdminSeeder(db,Options.Create(new AdminSeedOptions{SuperAdminEmail=email,SuperAdminPassword=password}),TimeProvider.System).SeedAsync(default);
        await using var server=await ApiProcess.StartAsync(postgres.ConnectionString);
        using var client=new HttpClient(new HttpClientHandler{UseCookies=false}){BaseAddress=server.Client.BaseAddress};
        client.DefaultRequestHeaders.Add("Origin","http://localhost:8101");client.DefaultRequestHeaders.Add(AdminAuthentication.ClientHeader,"web");
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("api/admin/trips")).StatusCode);
        var login=await client.PostAsJsonAsync("api/admin/auth/login",new{email,password});login.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Add("Cookie",login.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        var response=await client.GetAsync("api/admin/trips?pageSize=20");response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl!.NoStore);Assert.Equal("true",response.Headers.GetValues("Access-Control-Allow-Credentials").Single());
        Assert.Equal(20,(await response.Content.ReadFromJsonAsync<AdminTripPage>())!.PageSize);
        Assert.Equal(HttpStatusCode.BadRequest,(await client.GetAsync("api/admin/trips?status=invalid")).StatusCode);
        await using(var db=postgres.Context()){var account=await db.AdminAccounts.SingleAsync(a=>a.Email==email);account.IsSuperAdmin=false;account.Role=await db.AdminRoles.SingleAsync(r=>r.Code=="DRIVER_MANAGER");await db.SaveChangesAsync();}
        Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync("api/admin/trips")).StatusCode);
        client.DefaultRequestHeaders.Remove("Cookie");client.DefaultRequestHeaders.Authorization=new("Bearer",server.AdminToken());
        Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync("api/admin/trips")).StatusCode);
    }
}
