using System.Globalization;
using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YMo_BE.Controllers.Drivers;
using YMo_BE.Data;
using YMo_BE.Entities;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;
using YMo_BE.Repositories;
using YMo_BE.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class DriverWalletTests
{
    [Fact]
    public void Wallet_model_has_three_named_tables_money_precision_and_consistent_owner_keys()
    {
        using var db = Context();
        foreach (var type in new[] {typeof(DriverWallet), typeof(DriverWalletTransaction), typeof(DriverWithdrawal)})
            Assert.Equal(type.Name, db.Model.FindEntityType(type)!.GetTableName());
        var wallet = db.Model.FindEntityType(typeof(DriverWallet))!;
        Assert.Contains(wallet.GetIndexes(), index => index.IsUnique && index.Properties.Single().Name == "DriverId");
        Assert.Equal(18, wallet.FindProperty("Balance")!.GetPrecision());
        Assert.Equal(0, wallet.FindProperty("Balance")!.GetScale());
        var withdrawal = db.Model.FindEntityType(typeof(DriverWithdrawal))!;
        Assert.Contains(withdrawal.GetForeignKeys(), fk => fk.Properties.Select(p => p.Name).SequenceEqual(new[] {"WalletId", "DriverId"}));
        Assert.Null(withdrawal.FindProperty("BankName"));
        Assert.NotNull(withdrawal.FindProperty("TransferImageUrl"));
        var ledger = db.Model.FindEntityType(typeof(DriverWalletTransaction))!;
        Assert.Null(ledger.FindProperty("Status"));
        Assert.Contains(ledger.GetIndexes(), index => index.IsUnique && index.Properties.Single().Name == "IdempotencyKey");
        Assert.Contains(ledger.GetForeignKeys(), fk => fk.Properties.Select(p => p.Name).SequenceEqual(new[] {"WithdrawalId", "WalletId"}));
    }

    [Theory]
    [InlineData(1, "100", "0")]
    [InlineData(2, "-100", "0")]
    [InlineData(3, "-100", "100")]
    [InlineData(4, "100", "-100")]
    [InlineData(5, "0", "-100")]
    public void Mapping_distinguishes_available_and_held_movements(int type, string available, string held)
    {
        var row = DriverWalletService.Map(new DriverWalletTransaction {Type = (DriverWalletTransactionType)type, Amount = 100});
        Assert.Equal(available, row.BalanceChange);
        Assert.Equal(held, row.HeldBalanceChange);
    }

    [Fact]
    public void Eighteen_digit_amounts_are_returned_as_exact_strings()
    {
        var row = DriverWalletService.Map(new DriverWalletTransaction {Type = DriverWalletTransactionType.TripIncome, Amount = 999999999999999999m});
        Assert.Equal("999999999999999999", row.Amount);
    }

    [Theory]
    [InlineData(0, 20, "all", null)]
    [InlineData(1, 51, "all", null)]
    [InlineData(1, 20, "invalid", null)]
    [InlineData(1, 20, "all", "2026-02-30")]
    public void Invalid_history_filters_are_rejected(int page, int size, string direction, string? date)
    {
        Assert.Throws<BusinessException>(() => DriverWalletService.Filter(new() {Page = page, PageSize = size, Direction = direction, Date = date}));
    }

    [Fact]
    public void Date_filter_uses_Vietnam_midnight_and_bounded_pagination()
    {
        var filter = DriverWalletService.Filter(new() {Date = "2026-12-23", Direction = "in"});
        Assert.Equal(DateTimeOffset.Parse("2026-12-22T17:00:00Z", CultureInfo.InvariantCulture), filter.From);
        Assert.Equal(filter.From!.Value.AddDays(1), filter.Until);
        Assert.Equal(20, filter.PageSize);
        Assert.Equal(new[] {DriverWalletTransactionType.TripIncome, DriverWalletTransactionType.WithdrawalRelease, DriverWalletTransactionType.TopUp}, filter.Types);
    }

    [Fact]
    public void Controller_exposes_exactly_two_driver_authorized_get_endpoints()
    {
        var type = typeof(DriverWalletController);
        Assert.Equal(DriverAuthentication.DriverPolicy, type.GetCustomAttribute<AuthorizeAttribute>()!.Policy);
        var verbs = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .SelectMany(method => method.GetCustomAttributes<HttpMethodAttribute>()).SelectMany(attribute => attribute.HttpMethods).ToArray();
        Assert.Equal(new[] {"GET", "GET"}, verbs);
    }

    [Fact]
    public void History_query_translates_owner_and_filters_to_postgres()
    {
        using var db = Context();
        var filter = DriverWalletService.Filter(new() {Date = "2026-12-23", Direction = "out"});
        var sql = DriverWalletRepository.HistoryQuery(db, Guid.NewGuid(), filter)
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(20).ToQueryString();
        Assert.Contains("INNER JOIN", sql);
        Assert.Contains("DriverId", sql);
        Assert.Contains("WHERE", sql);
        Assert.Contains("LIMIT", sql);
        Assert.Contains("CreatedAt", sql);
    }

    [Fact]
    public void Migration_creates_three_tables_and_only_backfills_zero_wallets()
    {
        var operations = new AddDriverWallet().UpOperations;
        var tables = operations.OfType<CreateTableOperation>().Select(table => table.Name).OrderBy(x => x).ToArray();
        Assert.Equal(new[] {"DriverWallet", "DriverWalletTransaction", "DriverWithdrawal"}, tables);
        Assert.DoesNotContain(operations, operation => operation is DropTableOperation or DropColumnOperation or AlterColumnOperation);
        var sql = Assert.Single(operations.OfType<SqlOperation>()).Sql;
        Assert.Contains("INSERT INTO \"DriverWallet\" (\"DriverId\")", sql);
        Assert.DoesNotContain("DriverWalletTransaction", sql);
        Assert.DoesNotContain("DriverWithdrawal", sql);
    }

    private sealed class WalletRepository : IDriverWalletRepository
    {
        public Guid? RequestedDriver { get; private set; }
        public DriverWallet? Wallet { get; set; }
        public Task<DriverWallet?> ReadAsync(Guid driverId, CancellationToken ct)
        {
            RequestedDriver = driverId;
            return Task.FromResult(Wallet?.DriverId == driverId ? Wallet : null);
        }
        public Task<(IReadOnlyList<DriverWalletHistoryEntry> Items, int TotalCount)> HistoryAsync(Guid driverId, DriverWalletHistoryFilter filter, CancellationToken ct)
        {
            RequestedDriver = driverId;
            return Task.FromResult(((IReadOnlyList<DriverWalletHistoryEntry>)Array.Empty<DriverWalletHistoryEntry>(), 0));
        }
    }

    [Fact]
    public async Task Reads_keep_driver_scope_and_missing_wallet_is_zero_without_creation()
    {
        var owner = Guid.NewGuid();
        var repository = new WalletRepository {Wallet = new DriverWallet {DriverId = owner, Balance = 300000, HeldBalance = 200000}};
        var service = new DriverWalletService(repository);
        var summary = await service.GetAsync(owner, default);
        Assert.Equal(owner, repository.RequestedDriver);
        Assert.Equal("300000", summary.Balance);
        Assert.Equal("200000", summary.HeldBalance);
        var missing = await service.GetAsync(Guid.NewGuid(), default);
        Assert.Null(missing.Id);
        Assert.Equal("0", missing.Balance);
        var page = await service.HistoryAsync(owner, new(), default);
        Assert.Empty(page.Items);
        Assert.False(page.HasMore);
        Assert.Equal(owner, repository.RequestedDriver);
    }

    private static AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseNpgsql("Host=127.0.0.1;Database=wallet_model_only;Username=unused").Options);
}
