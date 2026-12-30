using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Net.Http.Json;
using Xunit;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class DriverWithdrawalRequestTests(PostgresFixture postgres):IClassFixture<PostgresFixture>
{
    private async Task<(Guid Driver,DriverBank Bank)> Seed(decimal balance=500000)
    {
        var driver=await postgres.SeedAsync();await using var db=postgres.Context();
        var bank=new DriverBank{DriverId=driver.Profile.Id,BankCode="VCB",BankName="Vietcombank",AccountNumber="1234567890",AccountHolderName="NGUYEN VAN AN",CreatedAt=TestData.Now,UpdatedAt=TestData.Now};
        db.DriverBanks.Add(bank);db.DriverWallets.Add(new(){DriverId=driver.Profile.Id,Balance=balance,HeldBalance=0,CreatedAt=TestData.Now,UpdatedAt=TestData.Now});await db.SaveChangesAsync();return(driver.Profile.Id,bank);
    }
    private static CreateDriverWithdrawalInput Input(string amount="100000")=>new(){RequestId=Guid.NewGuid(),Amount=amount};
    [Fact]public async Task SubmitReservesMoneyAndWritesOneLedgerAndNotificationAndRegisteredBank()
    {
        var seed=await Seed();await using var db=postgres.Context();var service=new DriverWithdrawalService(db,new TestClock(TestData.Now));var input=Input();
        var result=await service.CreateAsync(seed.Driver,input,default);Assert.Equal("Pending",result.Status);Assert.Equal("100000",result.Amount);
        var wallet=await db.DriverWallets.AsNoTracking().SingleAsync(x=>x.DriverId==seed.Driver);Assert.Equal(400000,wallet.Balance);Assert.Equal(100000,wallet.HeldBalance);
        var row=await db.DriverWithdrawals.AsNoTracking().SingleAsync(x=>x.Id==result.Id);Assert.Equal(seed.Driver,row.DriverId);
        Assert.Single(await db.DriverWalletTransactions.Where(x=>x.WithdrawalId==result.Id&&x.Type==DriverWalletTransactionType.WithdrawalHold).ToListAsync());
        Assert.Single(await db.DriverNotifications.Where(x=>x.WithdrawalId==result.Id).ToListAsync());
        Assert.Equal(result,await service.CreateAsync(seed.Driver,input,default));
        Assert.Equal(400000,(await db.DriverWallets.AsNoTracking().SingleAsync(x=>x.DriverId==seed.Driver)).Balance);
        var page=await new AdminWithdrawalService(db).ListAsync(new(){Search=result.Id.ToString()},default);Assert.Single(page.Items);
    }
    [Fact]public async Task RejectsInvalidAmountsMissingBankAndInsufficientFundsWithoutMutation()
    {
        var seed=await Seed();await using var db=postgres.Context();var service=new DriverWithdrawalService(db,new TestClock(TestData.Now));
        foreach(var amount in new[]{"0","-1","1.5","1e5","100 000","1000000000000000000"})Assert.Equal(400,(await Assert.ThrowsAsync<BusinessException>(()=>service.CreateAsync(seed.Driver,Input(amount),default))).StatusCode);
        Assert.Equal("WITHDRAWAL_INSUFFICIENT_BALANCE",(await Assert.ThrowsAsync<BusinessException>(()=>service.CreateAsync(seed.Driver,Input("500001"),default))).Code);
        await db.DriverBanks.Where(x=>x.Id==seed.Bank.Id).ExecuteDeleteAsync();Assert.Equal("WITHDRAWAL_BANK_REQUIRED",(await Assert.ThrowsAsync<BusinessException>(()=>service.CreateAsync(seed.Driver,Input(),default))).Code);
        Assert.False(await db.DriverWithdrawals.AnyAsync(x=>x.DriverId==seed.Driver));
    }
    [Fact]public async Task ConcurrentDifferentRequestsCannotOverspendAndSameRequestIsIdempotent()
    {
        var seed=await Seed(100000);var first=Input("80000");var second=Input("80000");
        async Task<bool> Send(CreateDriverWithdrawalInput input){await using var db=postgres.Context();try{await new DriverWithdrawalService(db,new TestClock(TestData.Now)).CreateAsync(seed.Driver,input,default);return true;}catch(BusinessException e)when(e.Code=="WITHDRAWAL_INSUFFICIENT_BALANCE"){return false;}}
        Assert.Single(await Task.WhenAll(Send(first),Send(second)),x=>x);
        var same=await Seed(100000);var request=Input("100000");
        async Task<Guid> Replay(){await using var db=postgres.Context();return (await new DriverWithdrawalService(db,new TestClock(TestData.Now)).CreateAsync(same.Driver,request,default)).Id;}
        var results=await Task.WhenAll(Replay(),Replay());Assert.Equal(results[0],results[1]);
    }
    [Fact]public async Task ReusedRequestCannotChangeAmountOrOwnerAndUsesRegisteredBank()
    {
        var seed=await Seed();var other=await Seed();await using var db=postgres.Context();var service=new DriverWithdrawalService(db,new TestClock(TestData.Now));var input=Input();var original=await service.CreateAsync(seed.Driver,input,default);
        input.Amount="200000";Assert.Equal(409,(await Assert.ThrowsAsync<BusinessException>(()=>service.CreateAsync(seed.Driver,input,default))).StatusCode);input.Amount="100000";
        Assert.Equal(409,(await Assert.ThrowsAsync<BusinessException>(()=>service.CreateAsync(other.Driver,input,default))).StatusCode);
        await db.DriverBanks.Where(x=>x.Id==seed.Bank.Id).ExecuteUpdateAsync(set=>set.SetProperty(x=>x.AccountNumber,"99999999").SetProperty(x=>x.UpdatedAt,TestData.Now.AddMinutes(1)));
        Assert.Equal(original,await service.CreateAsync(seed.Driver,input,default));
        Assert.Equal("99999999",(await db.DriverBanks.AsNoTracking().SingleAsync(x=>x.Id==seed.Bank.Id)).AccountNumber);
    }
    [Fact]public async Task HttpCreatesOnlyForAuthenticatedDriverAndRejectsInjectedOwnership()
    {
        await using var server=await ApiProcess.StartAsync(postgres.ConnectionString);
        using var client=new HttpClient{BaseAddress=server.Client.BaseAddress};
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("api/driver/withdrawals/options")).StatusCode);
        async Task<DriverAuthResponse> Register(){var response=await client.PostAsJsonAsync("api/driver/auth/register",new RegisterDriverRequest{Username=$"{Guid.NewGuid():N}@example.test",Password="Synthetic-driver-withdraw-123!"});response.EnsureSuccessStatusCode();return (await response.Content.ReadFromJsonAsync<DriverAuthResponse>())!;}
        var first=await Register();var second=await Register();
        await using(var db=postgres.Context()){
            db.DriverBanks.Add(new(){DriverId=first.DriverId,BankCode="VCB",BankName="Vietcombank",AccountNumber="1234567890",AccountHolderName="NGUYEN AN",CreatedAt=TestData.Now,UpdatedAt=TestData.Now});
            var wallet=await db.DriverWallets.SingleOrDefaultAsync(x=>x.DriverId==first.DriverId);
            if(wallet is null)db.DriverWallets.Add(new(){DriverId=first.DriverId,Balance=300000,CreatedAt=TestData.Now,UpdatedAt=TestData.Now});else wallet.Balance=300000;
            await db.SaveChangesAsync();
        }
        client.DefaultRequestHeaders.Authorization=new("Bearer",first.AccessToken);
        var optionsResponse=await client.GetAsync("api/driver/withdrawals/options");optionsResponse.EnsureSuccessStatusCode();Assert.True(optionsResponse.Headers.CacheControl!.NoStore);
        var options=(await optionsResponse.Content.ReadFromJsonAsync<DriverWithdrawalOptions>())!;Assert.DoesNotContain("1234567890",options.Bank!.AccountNumberMasked);
        var input=new CreateDriverWithdrawalInput{RequestId=Guid.NewGuid(),Amount="100000"};
        var sent=await client.PostAsJsonAsync("api/driver/withdrawals",input);sent.EnsureSuccessStatusCode();var receipt=(await sent.Content.ReadFromJsonAsync<DriverWithdrawalReceipt>())!;Assert.Equal(input.RequestId,receipt.Id);
        (await client.PostAsJsonAsync("api/driver/withdrawals",input)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest,(await client.PostAsJsonAsync("api/driver/withdrawals",new{requestId=Guid.NewGuid(),amount="1",driverId=second.DriverId})).StatusCode);
        client.DefaultRequestHeaders.Authorization=new("Bearer",second.AccessToken);
        var other=(await client.GetFromJsonAsync<DriverWithdrawalOptions>("api/driver/withdrawals/options"))!;Assert.Equal("0",other.Balance);Assert.Null(other.Bank);
        Assert.Equal(HttpStatusCode.Conflict,(await client.PostAsJsonAsync("api/driver/withdrawals",input)).StatusCode);
        await using(var db=postgres.Context()){Assert.Single(await db.DriverWithdrawals.Where(x=>x.DriverId==first.DriverId).ToListAsync());Assert.False(await db.DriverWithdrawals.AnyAsync(x=>x.DriverId==second.DriverId));}
    }
}
