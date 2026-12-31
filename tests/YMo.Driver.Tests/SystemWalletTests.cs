using Microsoft.EntityFrameworkCore;
using Xunit;
using YMo_BE.Dispatch;
using YMo_BE.Data;
using YMo_BE.Entities;
using YMo_BE.Services;
using YMo_BE.Helpers;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Http.Json;

namespace YMo.Driver.Tests;

public sealed class SystemWalletTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact] public async Task Cash_completion_credits_fee_once_with_driver_counterpart()
    {
        var h = new DispatchTestHarness(postgres); var driver = await h.Online(); var trip = await h.Book();
        decimal before;
        await using (var db = postgres.Context())
        {
            before = (await db.SystemWallets.SingleAsync()).Balance;
            var fare = (await db.TripFares.FindAsync(trip.Id))!;
            fare.FareAmount = 100000; fare.CommissionAmount = 15000; fare.CommissionRate = 15;
            await db.SaveChangesAsync();
        }
        Assert.NotNull(await h.Run(s => s.TryOfferAsync(trip.Id, new(driver.DriverId, 100, 500), default)));
        await h.Run(s => s.AcceptAsync(driver.DriverId, trip.Id, default));
        await h.Run(s => s.TransitionAsync(driver.DriverId, trip.Id, DispatchTripStatus.Arrived, default));
        await h.Run(s => s.TransitionAsync(driver.DriverId, trip.Id, DispatchTripStatus.InProgress, default));
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => h.Run(s => s.TransitionAsync(driver.DriverId, trip.Id, DispatchTripStatus.Completed, default))));
        await using var verify = postgres.Context();
        var wallet = await verify.SystemWallets.SingleAsync();
        Assert.Equal(before + 15000, wallet.Balance); Assert.Equal(0, wallet.TripHeldBalance);
        var entry = await verify.SystemWalletTransactions.SingleAsync(x => x.TripId == trip.Id);
        var driverEntry = await verify.DriverWalletTransactions.SingleAsync(x => x.TripId == trip.Id);
        Assert.Equal(15000, entry.BalanceChange); Assert.Equal(0, entry.TripHeldChange);
        Assert.Equal(driverEntry.Id, entry.DriverWalletTransactionId);
        Assert.Equal(SystemWalletTransactionType.PlatformFee, entry.Type);
        Assert.Equal(wallet.Balance, entry.BalanceAfter);
    }

    [Fact] public async Task Singleton_and_negative_held_balance_are_enforced()
    {
        await using var db = postgres.Context();
        db.SystemWallets.Add(new());
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        (await db.SystemWallets.SingleAsync()).TripHeldBalance = -1;
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact] public async Task Overflow_rolls_back_both_wallets_and_trip_completion()
    {
        var h = new DispatchTestHarness(postgres); var driver = await h.Online(); var trip = await h.Book();
        decimal before;
        await using (var db = postgres.Context())
        {
            var system = await db.SystemWallets.SingleAsync(); before = system.Balance; system.Balance = 999999999999999999m;
            var fare = (await db.TripFares.FindAsync(trip.Id))!; fare.FareAmount = 100000; fare.CommissionAmount = 10000;
            await db.SaveChangesAsync();
        }
        Assert.NotNull(await h.Run(s => s.TryOfferAsync(trip.Id, new(driver.DriverId, 100, 500), default)));
        await h.Run(s => s.AcceptAsync(driver.DriverId, trip.Id, default));
        await h.Run(s => s.TransitionAsync(driver.DriverId, trip.Id, DispatchTripStatus.Arrived, default));
        await h.Run(s => s.TransitionAsync(driver.DriverId, trip.Id, DispatchTripStatus.InProgress, default));
        try
        {
            var error = await Assert.ThrowsAsync<BusinessException>(() => h.Run(s => s.TransitionAsync(driver.DriverId, trip.Id, DispatchTripStatus.Completed, default)));
            Assert.Equal("WALLET_BALANCE_LIMIT", error.Code);
            await using var db = postgres.Context();
            Assert.Equal(DispatchTripStatus.InProgress, (await db.DispatchTrips.FindAsync(trip.Id))!.Status);
            Assert.False(await db.DriverWalletTransactions.AnyAsync(x => x.TripId == trip.Id));
            Assert.False(await db.SystemWalletTransactions.AnyAsync(x => x.TripId == trip.Id));
        }
        finally
        {
            await using var restore = postgres.Context();
            await restore.SystemWallets.ExecuteUpdateAsync(s => s.SetProperty(x => x.Balance, before));
        }
    }

    [Fact] public async Task Admin_read_filters_validate_without_mutating_balances()
    {
        await using var db = postgres.Context(); var service = new AdminSystemWalletService(db);
        var before = (await db.SystemWallets.AsNoTracking().SingleAsync()).Balance;
        var result = await service.GetAsync(1, 20, "PlatformFee", default);
        Assert.Equal(before.ToString("0", System.Globalization.CultureInfo.InvariantCulture), result.Balance);
        Assert.All(result.Items, x => Assert.Equal("PlatformFee", x.Type));
        foreach (var type in new[] {"0", "platformfee", "Unknown"})
            Assert.Equal(400, (await Assert.ThrowsAsync<BusinessException>(() => service.GetAsync(1, 20, type, default))).StatusCode);
        await Assert.ThrowsAsync<BusinessException>(() => service.GetAsync(0, 20, null, default));
        await Assert.ThrowsAsync<BusinessException>(() => service.GetAsync(1, 100, null, default));
    }

    [Fact] public async Task Different_driver_settlements_do_not_lose_system_wallet_credits()
    {
        var h = new DispatchTestHarness(postgres);
        var a = await h.Online(); var b = await h.Online(); var t1 = await h.Book(); var t2 = await h.Book();
        decimal before;
        await using (var db = postgres.Context())
        {
            before = (await db.SystemWallets.SingleAsync()).Balance;
            foreach (var id in new[] {t1.Id, t2.Id})
            {
                var trip = (await db.DispatchTrips.FindAsync(id))!; trip.Status = DispatchTripStatus.Completed;
                trip.Fare!.FareAmount = 100000; trip.Fare.CommissionAmount = 15000;
            }
            await db.SaveChangesAsync();
        }
        await Task.WhenAll(new[] {(Driver: a.DriverId, Trip: t1.Id), (Driver: b.DriverId, Trip: t2.Id)}.Select(async pair => {
            await using var db = postgres.Context(); await using var tx = await db.Database.BeginTransactionAsync();
            await new DriverTripWalletSettlement(db).PostAsync(pair.Driver, (await db.DispatchTrips.FindAsync(pair.Trip))!, TestData.Now, default);
            await db.SaveChangesAsync(); await tx.CommitAsync();
        }));
        await using var verify = postgres.Context(); Assert.Equal(before + 30000, (await verify.SystemWallets.SingleAsync()).Balance);
        Assert.Equal(2, await verify.SystemWalletTransactions.CountAsync(x => x.TripId == t1.Id || x.TripId == t2.Id));
    }

    [Fact] public async Task Online_payment_storage_enforces_paid_and_held_lifecycle_and_provider_deduplication()
    {
        var h = new DispatchTestHarness(postgres); var trip = await h.Book();
        await using var db = postgres.Context();
        var payment = new TripPayment {TripId = trip.Id, Amount = 100000, Provider = "test", OrderCode = Guid.NewGuid().ToString(), CreatedAt = TestData.Now, UpdatedAt = TestData.Now};
        db.TripPayments.Add(payment); await db.SaveChangesAsync();
        payment.PaymentStatus = OnlinePaymentStatus.Paid;
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear(); payment = (await db.TripPayments.FindAsync(payment.Id))!;
        payment.PaymentStatus = OnlinePaymentStatus.Paid; payment.FundsStatus = TripFundsStatus.Held; payment.PaidAt = TestData.Now; payment.ProviderTransactionId = Guid.NewGuid().ToString();
        await db.SaveChangesAsync();
        db.TripPayments.Add(new() {TripId = trip.Id, Amount = 100000, Provider = payment.Provider, OrderCode = payment.OrderCode, CreatedAt = TestData.Now, UpdatedAt = TestData.Now});
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact] public async Task Finance_API_requires_super_admin_session()
    {
        const string email = "system-wallet@example.test", password = "Synthetic-wallet-only-123!";
        await using (var db = postgres.Context()) await new AdminSeeder(db, Options.Create(new AdminSeedOptions {SuperAdminEmail = email, SuperAdminPassword = password}), TimeProvider.System).SeedAsync(default);
        await using var server = await ApiProcess.StartAsync(postgres.ConnectionString);
        using var client = new HttpClient(new HttpClientHandler {UseCookies = false}) {BaseAddress = server.Client.BaseAddress};
        client.DefaultRequestHeaders.Add("Origin", "http://localhost:8101"); client.DefaultRequestHeaders.Add(AdminAuthentication.ClientHeader, "web");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("api/admin/system-wallet")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("api/admin/finance")).StatusCode);
        var login = await client.PostAsJsonAsync("api/admin/auth/login", new {email, password}); login.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Add("Cookie", login.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        var response = await client.GetAsync("api/admin/system-wallet"); response.EnsureSuccessStatusCode(); Assert.True(response.Headers.CacheControl!.NoStore);
        var finance = await client.GetAsync("api/admin/finance?range=week"); finance.EnsureSuccessStatusCode(); Assert.True(finance.Headers.CacheControl!.NoStore);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("api/admin/system-wallet?type=0")).StatusCode);
        await using (var db = postgres.Context()) {var actor = await db.AdminAccounts.SingleAsync(x => x.Email == email); actor.IsSuperAdmin = false; actor.Role = await db.AdminRoles.SingleAsync(x => x.Code == "DRIVER_MANAGER"); await db.SaveChangesAsync();}
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("api/admin/system-wallet")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("api/admin/finance")).StatusCode);
        client.DefaultRequestHeaders.Remove("Cookie"); client.DefaultRequestHeaders.Authorization = new("Bearer", server.AdminToken());
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("api/admin/system-wallet")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("api/admin/finance")).StatusCode);
    }
}
