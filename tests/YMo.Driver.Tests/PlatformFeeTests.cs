using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Http.Json;
using Npgsql;
using Xunit;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.Helpers;
using YMo_BE.Services;
using YMo_BE.DTOs;

namespace YMo.Driver.Tests;

public sealed class PlatformFeeTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private async Task<Guid> Actor()
    {
        await using var db=postgres.Context(); var id=Guid.NewGuid();
        db.AdminAccounts.Add(new(){Id=id,Email=$"{id:N}@example.test",PasswordHash=BCrypt.Net.BCrypt.HashPassword("Synthetic-only-password!",4),IsSuperAdmin=true,Status=YMo_BE.Enums.AdminAccountStatus.Active,CreatedAt=TestData.Now,UpdatedAt=TestData.Now});
        await db.SaveChangesAsync();return id;
    }
    [Fact] public async Task ChangeKeepsHistoryAndRejectsStaleVersion()
    {
        var actor=await Actor();await using var db=postgres.Context();var service=new PlatformFeeService(db,new TestClock(TestData.Now));
        var initial=await service.GetAsync(default);var changed=await service.ChangeAsync(actor,new(){ExpectedVersion=initial.Current.Version,RatePercent=18.75m,Note="Updated policy"},default);
        Assert.Equal(18.75m,changed.Current.RatePercent);Assert.Equal(actor,changed.Current.CreatedByAdminId);Assert.Contains(changed.History,x=>x.Version==initial.Current.Version);
        Assert.Equal(409,(await Assert.ThrowsAsync<BusinessException>(()=>service.ChangeAsync(actor,new(){ExpectedVersion=initial.Current.Version,RatePercent=20},default))).StatusCode);
    }
    [Fact] public async Task InvalidRatesAndNotesAreRejected()
    {
        var actor=await Actor();await using var db=postgres.Context();var service=new PlatformFeeService(db,new TestClock(TestData.Now));var version=(await service.GetAsync(default)).Current.Version;
        foreach(var rate in new[]{-1m,100.01m,25.123m})Assert.Equal(400,(await Assert.ThrowsAsync<BusinessException>(()=>service.ChangeAsync(actor,new(){ExpectedVersion=version,RatePercent=rate},default))).StatusCode);
        Assert.Equal(400,(await Assert.ThrowsAsync<BusinessException>(()=>service.ChangeAsync(actor,new(){ExpectedVersion=version,RatePercent=25,Note=new string('x',501)},default))).StatusCode);
    }
    [Fact] public async Task ExistingTripRetainsSnapshotAndNewTripUsesChangedRate()
    {
        var actor=await Actor();await using var db=postgres.Context();var service=new PlatformFeeService(db,new TestClock(TestData.Now));
        var first=new TripFare{FareAmount=60002};await using(var tx=await db.Database.BeginTransactionAsync()){await PlatformFeeService.SnapshotAsync(db,first,default);await tx.CommitAsync();}
        var current=await service.GetAsync(default);await service.ChangeAsync(actor,new(){ExpectedVersion=current.Current.Version,RatePercent=12.5m},default);
        var second=new TripFare{FareAmount=60002};await using(var tx=await db.Database.BeginTransactionAsync()){await PlatformFeeService.SnapshotAsync(db,second,default);await tx.CommitAsync();}
        Assert.NotEqual(first.PlatformFeePolicyId,second.PlatformFeePolicyId);Assert.Equal(12.5m,second.CommissionRate);
        var old=first.CommissionRate;DriverDispatchService.ApplyCompletionFee(first);DriverDispatchService.ApplyCompletionFee(second);
        Assert.Equal(decimal.Round(60002*old!.Value/100,0,MidpointRounding.AwayFromZero),first.CommissionAmount);Assert.Equal(7500m,second.CommissionAmount);
    }
    [Fact] public async Task ConcurrentUpdatesHaveOneWinner()
    {
        var actor=await Actor();string version;await using(var db=postgres.Context())version=(await new PlatformFeeService(db,new TestClock(TestData.Now)).GetAsync(default)).Current.Version;
        async Task<bool> Change(decimal rate){await using var db=postgres.Context();try{await new PlatformFeeService(db,new TestClock(TestData.Now)).ChangeAsync(actor,new(){ExpectedVersion=version,RatePercent=rate},default);return true;}catch(BusinessException e)when(e.StatusCode==409){return false;}}
        Assert.Single(await Task.WhenAll(Change(20),Change(30)),x=>x);
    }
    [Fact] public async Task BookingRetriesKeepOriginalPolicyAndNewBookingsCaptureNewPolicy()
    {
        var actor=await Actor();var h=new DispatchTestHarness(postgres);var request=DispatchTestHarness.Request();var booked=await h.Book(request);
        await using var db=postgres.Context();var before=await db.TripFares.AsNoTracking().SingleAsync(x=>x.TripId==booked.Id);
        var service=new PlatformFeeService(db,h.Sessions.Clock);var current=await service.GetAsync(default);
        await service.ChangeAsync(actor,new(){ExpectedVersion=current.Current.Version,RatePercent=7.5m},default);
        Assert.Equal(booked.Id,(await h.Book(request)).Id);var next=await h.Book();
        var after=await db.TripFares.AsNoTracking().SingleAsync(x=>x.TripId==booked.Id);var fresh=await db.TripFares.AsNoTracking().SingleAsync(x=>x.TripId==next.Id);
        Assert.Equal(before.CommissionRate,after.CommissionRate);Assert.Equal(before.PlatformFeePolicyId,after.PlatformFeePolicyId);
        Assert.Equal(7.5m,fresh.CommissionRate);Assert.NotNull(fresh.PlatformFeePolicyId);Assert.Null(fresh.CommissionAmount);
    }
    [Fact] public async Task PolicyHistoryCannotBeOverwrittenOrDeleted()
    {
        await using var db=postgres.Context();
        foreach(var sql in new[]{"UPDATE \"PlatformFeePolicies\" SET \"RatePercent\"=99 WHERE \"Id\"=1","DELETE FROM \"PlatformFeePolicies\" WHERE \"Id\"=1"})
            Assert.Equal(PostgresErrorCodes.CheckViolation,(await Assert.ThrowsAsync<PostgresException>(()=>db.Database.ExecuteSqlRawAsync(sql))).SqlState);
    }
    [Fact] public async Task ApiAllowsOnlyDatabaseSuperAdminAndRejectsStaleSaves()
    {
        var pg=new PostgresFixture();await pg.InitializeAsync();
        try{
            const string email="fee-admin@example.test",password="Synthetic-platform-fee-123!";
            await using(var db=pg.Context())await new AdminSeeder(db,Options.Create(new AdminSeedOptions{SuperAdminEmail=email,SuperAdminPassword=password}),TimeProvider.System).SeedAsync(default);
            await using var server=await ApiProcess.StartAsync(pg.ConnectionString);
            using var client=new HttpClient(new HttpClientHandler{UseCookies=false}){BaseAddress=server.Client.BaseAddress};
            client.DefaultRequestHeaders.Add("Origin","http://localhost:8101");client.DefaultRequestHeaders.Add(AdminAuthentication.ClientHeader,"web");
            Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("api/admin/platform-fee")).StatusCode);
            var login=await client.PostAsJsonAsync("api/admin/auth/login",new{email,password});login.EnsureSuccessStatusCode();client.DefaultRequestHeaders.Add("Cookie",login.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
            var initialResponse=await client.GetAsync("api/admin/platform-fee");initialResponse.EnsureSuccessStatusCode();Assert.True(initialResponse.Headers.CacheControl!.NoStore);
            var initial=(await initialResponse.Content.ReadFromJsonAsync<PlatformFeeSettingsView>())!;Assert.Equal(25m,initial.Current.RatePercent);
            var input=new{expectedVersion=initial.Current.Version,ratePercent=18.75m,note="New policy"};
            var updated=await client.PostAsJsonAsync("api/admin/platform-fee",input);updated.EnsureSuccessStatusCode();Assert.Equal(18.75m,(await updated.Content.ReadFromJsonAsync<PlatformFeeSettingsView>())!.Current.RatePercent);
            Assert.Equal(HttpStatusCode.Conflict,(await client.PostAsJsonAsync("api/admin/platform-fee",input)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,(await client.PostAsJsonAsync("api/admin/platform-fee",new{expectedVersion="2",ratePercent=101,note=""})).StatusCode);
            await using(var db=pg.Context()){var account=await db.AdminAccounts.SingleAsync(a=>a.Email==email);account.IsSuperAdmin=false;account.Role=await db.AdminRoles.SingleAsync(r=>r.Code=="DRIVER_MANAGER");await db.SaveChangesAsync();}
            Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync("api/admin/platform-fee")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,(await client.PostAsJsonAsync("api/admin/platform-fee",input)).StatusCode);
            client.DefaultRequestHeaders.Remove("Cookie");client.DefaultRequestHeaders.Authorization=new("Bearer",server.AdminToken());Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync("api/admin/platform-fee")).StatusCode);
        }finally{await pg.DisposeAsync();}
    }
}
