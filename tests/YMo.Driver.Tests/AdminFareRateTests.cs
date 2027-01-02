using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Http.Json;
using Xunit;
using YMo_BE.DTOs;
using YMo_BE.Data;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;
using YMo_BE.Services;
using YMo_BE.Services.Customers;

namespace YMo.Driver.Tests;

public sealed class AdminFareRateTests(PostgresFixture postgres):IClassFixture<PostgresFixture>
{
    private static CustomerFareTier[] Custom()=>CustomerFarePolicy.Approved.Select(x=>x with {PricePerKm=x.PricePerKm+1000}).ToArray();

    [Fact]
    public void ValidCustomTariffsAreProgressiveAndKeepMinimumDistance()
    {
        var schedule=CustomerFarePolicy.Resolve(Custom(),false);
        Assert.Equal("available",schedule.Status);
        Assert.Equal(41500,CustomerFarePolicy.Calculate("motorbike",6000,schedule));
        Assert.Equal(14000,CustomerFarePolicy.Calculate("motorbike",1000,schedule));
        Assert.Equal("unavailable",CustomerFarePolicy.Resolve(CustomerFarePolicy.Previous,false).Status);
    }

    private async Task<Guid> Actor()
    {
        await using var db=postgres.Context();var id=Guid.NewGuid();
        db.AdminAccounts.Add(new(){Id=id,Email=$"{id:N}@example.test",PasswordHash=BCrypt.Net.BCrypt.HashPassword("Synthetic-fare-test-password!",4),IsSuperAdmin=true,
            Status=YMo_BE.Enums.AdminAccountStatus.Active,CreatedAt=TestData.Now,UpdatedAt=TestData.Now});
        await db.SaveChangesAsync();return id;
    }

    [Fact]
    public async Task SavesAreAtomicKeepOldPricesAndRecordActorAndRevision()
    {
        var actor=await Actor();await using var db=postgres.Context();var service=new AdminFareRateService(db,new TestClock(TestData.Now));
        var before=await service.GetAsync(default);
        var old=await db.FareRateTiers.AsNoTracking().Where(x=>x.IsActive).ToArrayAsync();
        var saved=await service.ChangeAsync(actor,new(){ExpectedVersion=before.Version,Tiers=Custom().ToList(),Note="Updated tariff"},default);
        Assert.Equal("active",saved.Status);Assert.NotEqual(before.Version,saved.Version);Assert.Equal(9,saved.Tiers.Count);
        Assert.Equal(41500,CustomerFarePolicy.Calculate("motorbike",6000,CustomerFarePolicy.Resolve(saved.Tiers,false)));
        foreach(var row in old){var preserved=await db.FareRateTiers.AsNoTracking().SingleAsync(x=>x.Id==row.Id);Assert.False(preserved.IsActive);Assert.Equal(row.PricePerKm,preserved.PricePerKm);}
        var audit=await db.AdminAuditLogs.AsNoTracking().SingleAsync(x=>x.AdminAccountId==actor&&x.Action=="fare-rates.update");
        Assert.Equal("Updated tariff",audit.Description);Assert.NotNull(audit.OldData);Assert.NotNull(audit.NewData);
        Assert.Equal(409,(await Assert.ThrowsAsync<BusinessException>(()=>service.ChangeAsync(actor,new(){ExpectedVersion=before.Version,Tiers=Custom().ToList()},default))).StatusCode);
        Assert.Equal(saved.Version,(await service.GetAsync(default)).Version);
        Assert.Equal(1,await db.AdminAuditLogs.CountAsync(x=>x.AdminAccountId==actor));
    }

    [Fact]
    public async Task InvalidSchedulesNeverChangeActivePrices()
    {
        var actor=await Actor();await using var db=postgres.Context();var service=new AdminFareRateService(db,TimeProvider.System);
        var before=await service.GetAsync(default);
        var invalid=new[]{Custom().Where(x=>x.Vehicle!="car7").ToArray(),
            Custom().Select((x,i)=>i==1?x with {FromDistanceMeters=6000}:x).ToArray(),
            Custom().Select((x,i)=>i==0?x with {PricePerKm=0}:x).ToArray(),
            Custom().Select((x,i)=>i==0?x with {PricePerKm=1.5m}:x).ToArray(),
            Custom().Select((x,i)=>i==2?x with {ToDistanceMeters=20000}:x).ToArray(),
            Custom().Select((x,i)=>i==0?x with {Vehicle="car"}:x).ToArray()};
        foreach(var tiers in invalid)Assert.Equal(400,(await Assert.ThrowsAsync<BusinessException>(()=>service.ChangeAsync(actor,new(){ExpectedVersion=before.Version,Tiers=tiers.ToList()},default))).StatusCode);
        Assert.Equal(before.Version,(await service.GetAsync(default)).Version);
        Assert.False(await db.AdminAuditLogs.AnyAsync(x=>x.AdminAccountId==actor));
    }

    [Fact]
    public async Task ConcurrentSavesAllowOneWriterAndRejectTheStaleEditor()
    {
        var actor=await Actor();await using var db=postgres.Context();var service=new AdminFareRateService(db,TimeProvider.System);
        var before=await service.GetAsync(default);
        async Task<string> Save(decimal extra){await using var context=postgres.Context();try{
            await new AdminFareRateService(context,TimeProvider.System).ChangeAsync(actor,new(){ExpectedVersion=before.Version,Tiers=Custom().Select(x=>x with {PricePerKm=x.PricePerKm+extra}).ToList()},default);return "saved";
        }catch(BusinessException ex){return ex.Code;}}
        var results=await Task.WhenAll(Save(1),Save(2));
        Assert.Single(results,x=>x=="saved");Assert.Single(results,x=>x=="FARE_RATES_CONFLICT");
        Assert.Equal(9,await db.FareRateTiers.CountAsync(x=>x.IsActive));
    }

    [Fact]
    public async Task UpdatingTariffsChangesNewQuotesWithoutChangingAnIssuedQuote()
    {
        var actor=await Actor();await using var db=postgres.Context();var service=new AdminFareRateService(db,TimeProvider.System);
        var before=await service.GetAsync(default);
        var oldAmount=CustomerFarePolicy.Calculate("motorbike",6000,CustomerFarePolicy.Resolve(before.Tiers,false));
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        var owner=new CustomerIdentity("tariff-fixture",Guid.NewGuid().ToString("N"));
        var input=new CustomerRouteInput(new(10.77,106.70),new(10.80,106.72),"TWO_WHEELER");
        var quote=tokens.Issue(input,new CustomerRoute("TWO_WHEELER",6000,600,"fixture"),"motorbike",oldAmount,DateTimeOffset.UtcNow.AddMinutes(30),owner);
        var after=await service.ChangeAsync(actor,new(){ExpectedVersion=before.Version,Tiers=before.Tiers.Select(x=>x with {PricePerKm=x.PricePerKm+500}).ToList()},default);
        var newAmount=CustomerFarePolicy.Calculate("motorbike",6000,CustomerFarePolicy.Resolve(after.Tiers,false));
        Assert.Equal(oldAmount+3000,newAmount);
        Assert.Equal(oldAmount,tokens.Verify(quote.QuoteId,input,"motorbike",owner).Amount);
        Assert.Equal(newAmount,tokens.Verify(tokens.Issue(input,new CustomerRoute("TWO_WHEELER",6000,600,"fixture"),"motorbike",newAmount,DateTimeOffset.UtcNow.AddMinutes(30),owner).QuoteId,input,"motorbike",owner).Amount);
    }

    [Fact]
    public async Task ApiRequiresDatabaseSuperAdminAndRejectsStaleOrInvalidChanges()
    {
        var pg=new PostgresFixture();await pg.InitializeAsync();
        try {
            const string email="tariff-admin@example.test",password="Synthetic-fare-only-123!";
            await using(var db=pg.Context())await new AdminSeeder(db,Options.Create(new AdminSeedOptions{SuperAdminEmail=email,SuperAdminPassword=password}),TimeProvider.System).SeedAsync(default);
            await using var server=await ApiProcess.StartAsync(pg.ConnectionString);
            using var client=new HttpClient(new HttpClientHandler{UseCookies=false}){BaseAddress=server.Client.BaseAddress};
            client.DefaultRequestHeaders.Add("Origin","http://localhost:8101");client.DefaultRequestHeaders.Add(AdminAuthentication.ClientHeader,"web");
            const string path="api/admin/fare-rates";
            Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync(path)).StatusCode);
            using var login=await client.PostAsJsonAsync("api/admin/auth/login",new{email,password});login.EnsureSuccessStatusCode();
            client.DefaultRequestHeaders.Add("Cookie",login.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
            using var initialResponse=await client.GetAsync(path);initialResponse.EnsureSuccessStatusCode();Assert.True(initialResponse.Headers.CacheControl!.NoStore);
            var initial=(await initialResponse.Content.ReadFromJsonAsync<AdminFareRateSettings>())!;
            var input=new{expectedVersion=initial.Version,tiers=Custom(),note="HTTP tariff update"};
            using var saved=await client.PutAsJsonAsync(path,input);saved.EnsureSuccessStatusCode();
            Assert.Equal("active",(await saved.Content.ReadFromJsonAsync<AdminFareRateSettings>())!.Status);
            Assert.Equal(HttpStatusCode.Conflict,(await client.PutAsJsonAsync(path,input)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,(await client.PutAsJsonAsync(path,new{expectedVersion=initial.Version,tiers=Array.Empty<CustomerFareTier>()})).StatusCode);
            await using(var db=pg.Context()){var account=await db.AdminAccounts.SingleAsync(x=>x.Email==email);account.IsSuperAdmin=false;account.Role=await db.AdminRoles.SingleAsync(x=>x.Code=="DRIVER_MANAGER");await db.SaveChangesAsync();}
            Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,(await client.PutAsJsonAsync(path,input)).StatusCode);
            client.DefaultRequestHeaders.Remove("Cookie");client.DefaultRequestHeaders.Authorization=new("Bearer",server.AdminToken());
            Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync(path)).StatusCode);
        }finally{await pg.DisposeAsync();}
    }
}
