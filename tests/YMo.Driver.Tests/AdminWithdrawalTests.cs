using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Http.Json;
using Xunit;
using YMo_BE.Data;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class AdminWithdrawalTests(PostgresFixture postgres):IClassFixture<PostgresFixture>
{
    [Fact]public async Task ListsPersistedRequestsWithExactAmountsFiltersAndNoWalletChanges()
    {
        var driver=await postgres.SeedAsync();await using var db=postgres.Context();
        driver.Profile.FullName="Withdraw "+Guid.NewGuid().ToString("N");
        await db.DriverProfiles.Where(x=>x.Id==driver.Profile.Id).ExecuteUpdateAsync(set=>set.SetProperty(x=>x.FullName,driver.Profile.FullName).SetProperty(x=>x.PhoneNumber,"0912345678"));
        var wallet=new DriverWallet{DriverId=driver.Profile.Id,Balance=1000000,HeldBalance=50000,CreatedAt=TestData.Now,UpdatedAt=TestData.Now};db.DriverWallets.Add(wallet);
        for(var i=0;i<3;i++)db.DriverWithdrawals.Add(new(){WalletId=wallet.Id,DriverId=driver.Profile.Id,Amount=i==0?999999999999999999m:100000,Status=i==2?DriverWithdrawalStatus.Processing:DriverWithdrawalStatus.Pending,CreatedAt=TestData.Now.AddMinutes(i),UpdatedAt=TestData.Now.AddMinutes(i)});
        await db.SaveChangesAsync();var service=new AdminWithdrawalService(db);
        var page=await service.ListAsync(new(){Search=driver.Profile.FullName,PageSize=2},default);Assert.Equal(3,page.TotalCount);Assert.Equal(2,page.Items.Count);
        var next=await service.ListAsync(new(){Search=driver.Profile.FullName,PageSize=2,Page=2},default);Assert.Equal("999999999999999999",Assert.Single(next.Items).Amount);
        Assert.Single((await service.ListAsync(new(){Search=driver.Profile.FullName,Status="Processing"},default)).Items);
        Assert.Single((await service.ListAsync(new(){Search=page.Items[0].Id.ToString()},default)).Items);
        Assert.Equal(1000000,(await db.DriverWallets.AsNoTracking().SingleAsync(x=>x.Id==wallet.Id)).Balance);Assert.False(await db.DriverWalletTransactions.AnyAsync());
    }
    [Fact]public async Task InvalidFiltersAreRejected()
    {
        await using var db=postgres.Context();var service=new AdminWithdrawalService(db);
        foreach(var input in new AdminWithdrawalQuery[]{new(){Page=0},new(){PageSize=51},new(){Status="0"},new(){Status="Unknown"},new(){Search=new string('x',101)}})
            Assert.Equal(400,(await Assert.ThrowsAsync<BusinessException>(()=>service.ListAsync(input,default))).StatusCode);
    }
    [Fact]public async Task OnlyDatabaseSuperAdminCanReadFinanceRequests()
    {
        const string email="withdrawals-admin@example.test",password="Synthetic-withdrawals-123!";
        await using(var db=postgres.Context())await new AdminSeeder(db,Options.Create(new AdminSeedOptions{SuperAdminEmail=email,SuperAdminPassword=password}),TimeProvider.System).SeedAsync(default);
        await using var server=await ApiProcess.StartAsync(postgres.ConnectionString);
        using var client=new HttpClient(new HttpClientHandler{UseCookies=false}){BaseAddress=server.Client.BaseAddress};client.DefaultRequestHeaders.Add("Origin","http://localhost:8101");client.DefaultRequestHeaders.Add(AdminAuthentication.ClientHeader,"web");
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("api/admin/withdrawals")).StatusCode);
        var login=await client.PostAsJsonAsync("api/admin/auth/login",new{email,password});login.EnsureSuccessStatusCode();client.DefaultRequestHeaders.Add("Cookie",login.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        var list=await client.GetAsync("api/admin/withdrawals");list.EnsureSuccessStatusCode();Assert.True(list.Headers.CacheControl!.NoStore);
        Assert.Equal(HttpStatusCode.BadRequest,(await client.GetAsync("api/admin/withdrawals?status=0")).StatusCode);
        await using(var db=postgres.Context()){var actor=await db.AdminAccounts.SingleAsync(x=>x.Email==email);actor.IsSuperAdmin=false;actor.Role=await db.AdminRoles.SingleAsync(x=>x.Code=="DRIVER_MANAGER");await db.SaveChangesAsync();}
        Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync("api/admin/withdrawals")).StatusCode);
        client.DefaultRequestHeaders.Remove("Cookie");client.DefaultRequestHeaders.Authorization=new("Bearer",server.AdminToken());Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync("api/admin/withdrawals")).StatusCode);
    }
}
