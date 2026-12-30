using Microsoft.EntityFrameworkCore;
using Xunit;
using YMo_BE.Entities;

namespace YMo.Driver.Tests;

public sealed class DriverWalletSettlementSchemaTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact] public async Task Negative_available_balance_and_ledger_snapshot_are_allowed()
    {
        var driver = await postgres.SeedAsync();
        await using var db = postgres.Context();
        var wallet = new DriverWallet {DriverId = driver.Profile.Id, Balance = -5000};
        db.DriverWallets.Add(wallet); await db.SaveChangesAsync();
        db.DriverWalletTransactions.Add(new() {WalletId = wallet.Id, Type = DriverWalletTransactionType.PlatformFee,
            Amount = 10000, BalanceAfter = -5000, HeldBalanceAfter = 0,
            IdempotencyKey = "schema:" + Guid.NewGuid(), Description = "Test platform fee"});
        await db.SaveChangesAsync();
        Assert.Equal(-5000, (await db.DriverWallets.AsNoTracking().SingleAsync(x => x.Id == wallet.Id)).Balance);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Negative_held_balance_and_ledger_snapshot_remain_rejected(bool ledger)
    {
        var driver = await postgres.SeedAsync();
        await using var db = postgres.Context();
        var wallet = new DriverWallet {DriverId = driver.Profile.Id}; db.DriverWallets.Add(wallet); await db.SaveChangesAsync();
        if (ledger) db.DriverWalletTransactions.Add(new() {WalletId = wallet.Id, Type = DriverWalletTransactionType.PlatformFee,
            Amount = 1, BalanceAfter = 0, HeldBalanceAfter = -1, IdempotencyKey = "schema:" + Guid.NewGuid(), Description = "Invalid hold"});
        else wallet.HeldBalance = -1;
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact] public void Ledger_has_a_generated_unique_order_without_duplicating_monetary_fields()
    {
        using var db = postgres.Context(); var ledger = db.Model.FindEntityType(typeof(DriverWalletTransaction))!;
        Assert.NotNull(ledger.FindProperty("Sequence"));
        Assert.Contains(ledger.GetIndexes(), x => x.IsUnique && x.Properties.Single().Name == "Sequence");
    }
}
