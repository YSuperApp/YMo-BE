using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;
using YMo_BE.Entities;

namespace YMo.Driver.Tests;

public sealed class SystemWalletMigrationTests
{
    [Fact] public async Task Upgrade_creates_zero_wallet_without_backfilling_existing_driver_fees()
    {
        var pg = new PostgresFixture {TargetMigration = "20261231022839_AddServiceRequests"}; await pg.InitializeAsync();
        try
        {
            var driver = await pg.SeedAsync(); await using var db = pg.Context();
            var wallet = new DriverWallet {DriverId = driver.Profile.Id}; db.DriverWallets.Add(wallet); await db.SaveChangesAsync();
            db.DriverWalletTransactions.Add(new() {WalletId = wallet.Id, Type = DriverWalletTransactionType.PlatformFee, Amount = 15000, IdempotencyKey = "legacy-fee", Description = "Historical fee"});
            await db.SaveChangesAsync(); await db.GetService<IMigrator>().MigrateAsync();
            var system = await db.SystemWallets.SingleAsync(); Assert.Equal(0, system.Balance); Assert.Equal(0, system.TripHeldBalance);
            Assert.False(await db.SystemWalletTransactions.AnyAsync()); Assert.False(await db.TripPayments.AnyAsync());
            Assert.False(db.Database.HasPendingModelChanges());
            await db.GetService<IMigrator>().MigrateAsync("20261231022839_AddServiceRequests");
            await db.GetService<IMigrator>().MigrateAsync();
            Assert.Single(await db.SystemWallets.ToListAsync()); Assert.Single(await db.DriverWalletTransactions.ToListAsync());
            await db.SystemWallets.ExecuteUpdateAsync(s => s.SetProperty(x => x.TripHeldBalance, 1m));
            var blocked = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.GetService<IMigrator>().MigrateAsync("20261231022839_AddServiceRequests"));
            Assert.Equal("23514", blocked.SqlState);
        }
        finally {await pg.DisposeAsync();}
    }
}
