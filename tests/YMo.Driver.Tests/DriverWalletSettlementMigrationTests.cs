using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;
using YMo_BE.Entities;

namespace YMo.Driver.Tests;

public sealed class DriverWalletSettlementMigrationTests
{
    private const string Previous = "20261224035000_CustomerPendingBookings";

    [Fact] public async Task Upgrade_backfills_legacy_order_and_new_sequences_continue_after_it()
    {
        var pg = new PostgresFixture {TargetMigration = Previous}; await pg.InitializeAsync();
        try
        {
            var driver = await pg.SeedAsync(); await using var db = pg.Context();
            var wallet = new DriverWallet {DriverId = driver.Profile.Id}; db.DriverWallets.Add(wallet); await db.SaveChangesAsync();
            var older = Guid.Parse("00000000-0000-4000-8000-000000000001");
            var newer = Guid.Parse("ffffffff-ffff-4fff-8fff-ffffffffffff");
            foreach (var id in new[] {newer, older})
                await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"DriverWalletTransaction\" (\"Id\", \"WalletId\", \"Type\", \"Amount\", \"BalanceAfter\", \"HeldBalanceAfter\", \"IdempotencyKey\", \"Description\", \"CreatedAt\") VALUES ({id}, {wallet.Id}, 2, 1, 0, 0, {id.ToString()}, {"Legacy fee"}, {TestData.Now})");
            await db.GetService<IMigrator>().MigrateAsync();
            var ids = await db.DriverWalletTransactions.OrderBy(x => x.Sequence).Select(x => x.Id).ToArrayAsync();
            Assert.Equal(new[] {older, newer}, ids);
            var entry = new DriverWalletTransaction {WalletId = wallet.Id, Type = DriverWalletTransactionType.PlatformFee,
                Amount = 1, IdempotencyKey = "new-entry", Description = "New fee"};
            db.DriverWalletTransactions.Add(entry); await db.SaveChangesAsync(); Assert.True(entry.Sequence > 2);
            Assert.False(db.Database.HasPendingModelChanges());
            await db.GetService<IMigrator>().MigrateAsync(Previous);
            await db.GetService<IMigrator>().MigrateAsync();
            Assert.Equal(3, await db.DriverWalletTransactions.CountAsync());
        }
        finally {await pg.DisposeAsync();}
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Downgrade_refuses_negative_available_balance_or_historical_snapshot(bool snapshot)
    {
        var pg = new PostgresFixture {TargetMigration = "20261225042154_AddDriverTripWalletSettlement"}; await pg.InitializeAsync();
        try
        {
            var driver = await pg.SeedAsync(); await using var db = pg.Context();
            var wallet = new DriverWallet {DriverId = driver.Profile.Id, Balance = snapshot ? 0 : -1};
            db.DriverWallets.Add(wallet); await db.SaveChangesAsync();
            if (snapshot)
            {
                // This fixture intentionally targets the pre-top-up schema; do not use today's ledger entity columns.
                await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"DriverWalletTransaction\" (\"Id\", \"WalletId\", \"Type\", \"Amount\", \"BalanceAfter\", \"HeldBalanceAfter\", \"IdempotencyKey\", \"Description\") VALUES ({Guid.NewGuid()}, {wallet.Id}, 2, 1, -1, 0, {"debt-snapshot"}, {"Debt snapshot"})");
            }
            var error = await Assert.ThrowsAsync<PostgresException>(() => db.GetService<IMigrator>().MigrateAsync(Previous));
            Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
            Assert.Contains("20261225042154_AddDriverTripWalletSettlement", await db.Database.GetAppliedMigrationsAsync());
        }
        finally {await pg.DisposeAsync();}
    }
}
