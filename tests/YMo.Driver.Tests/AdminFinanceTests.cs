using Microsoft.EntityFrameworkCore;
using Xunit;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.Entities;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class AdminFinanceTests(PostgresFixture pg) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-31T08:00:00Z");
    [Fact] public async Task Aggregates_all_rows_and_filters_wallet_before_pagination()
    {
        var driver = await pg.SeedAsync(); await using var db = pg.Context();
        var driverWallet = new DriverWallet {DriverId = driver.Profile.Id}; db.DriverWallets.Add(driverWallet); await db.SaveChangesAsync();
        var system = await db.SystemWallets.SingleAsync();
        for (var i = 0; i < 65; i++)
        {
            var at = i == 64 ? DateTimeOffset.Parse("2026-12-30T16:59:59Z") : DateTimeOffset.Parse("2026-12-30T17:00:00Z").AddMinutes(i);
            var trip = DispatchDatabaseTests.Trip(); trip.Status = DispatchTripStatus.Completed; trip.EndedAt = at;
            trip.Fare = new() {TripId = trip.Id, FareAmount = 100000, CommissionAmount = 15000, PaymentStatus = TripPaymentStatus.Paid, PaidAt = at};
            db.DispatchTrips.Add(trip);
            var fee = new DriverWalletTransaction {WalletId = driverWallet.Id, TripId = trip.Id, Type = DriverWalletTransactionType.PlatformFee, Amount = 15000, IdempotencyKey = $"finance-test:{trip.Id}", Description = "Fee", CreatedAt = at};
            db.DriverWalletTransactions.Add(fee);
            db.SystemWalletTransactions.Add(new() {WalletId = system.Id, TripId = trip.Id, Type = SystemWalletTransactionType.PlatformFee, BalanceChange = 15000, BalanceAfter = (i + 1) * 15000, DriverWalletTransactionId = fee.Id, IdempotencyKey = $"finance-test:{trip.Id}", Description = "Fee", CreatedAt = at});
        }
        system.Balance = 65 * 15000; await db.SaveChangesAsync();
        var result = await new AdminFinanceService(db, new TestClock(Now)).GetAsync("today", "recent", default);
        Assert.Equal("960000", result.Metrics.PlatformRevenue.Value); Assert.Equal("6400000", result.Metrics.CustomerPayments.Value);
        Assert.Equal("5440000", result.Metrics.DriverIncome.Value); Assert.Equal("0", result.Cashflow.CustomerReceipts);
        Assert.Equal(64, result.Wallet.TotalCount); Assert.Equal(50, result.Wallet.Items.Count);
        Assert.Equal("960000", result.Services.Single(x => x.Code == "bike").Amount);
        Assert.Equal("15000", result.Metrics.PlatformRevenue.PreviousValue);
        var filtered = await new AdminSystemWalletService(db).GetAsync(1, 20, null, default, "2026-12-31", "2026-12-31", "posted");
        Assert.Equal(64, filtered.TotalCount); Assert.Equal(20, filtered.Items.Count);
        Assert.All(filtered.Items, x => Assert.True(x.CreatedAt >= DateTimeOffset.Parse("2026-12-30T17:00:00Z")));
        var last = await new AdminSystemWalletService(db).GetAsync(4, 20, null, default, "2026-12-31", "2026-12-31", null); Assert.Equal(4, last.Items.Count);
        var original = await db.SystemWalletTransactions.OrderBy(x => x.Sequence).FirstAsync();
        db.SystemWalletTransactions.Add(new() {WalletId = system.Id, TripId = original.TripId, Type = SystemWalletTransactionType.Reversal, BalanceChange = -15000, BalanceAfter = system.Balance - 15000, ReversalOfId = original.Id, IdempotencyKey = "fee-reversal-test", Description = "Reverse fee", CreatedAt = Now});
        system.Balance -= 15000; await db.SaveChangesAsync();
        Assert.Equal("945000", (await new AdminFinanceService(db, new TestClock(Now)).GetAsync("today", "recent", default)).Metrics.PlatformRevenue.Value);
    }
    [Fact] public async Task Invalid_ranges_and_filters_are_rejected()
    {
        await using var db = pg.Context(); var service = new AdminFinanceService(db, new TestClock(Now));
        await Assert.ThrowsAsync<BusinessException>(() => service.GetAsync("year", "recent", default));
        await Assert.ThrowsAsync<BusinessException>(() => service.GetAsync("today", "unknown", default));
        var wallet = new AdminSystemWalletService(db);
        await Assert.ThrowsAsync<BusinessException>(() => wallet.GetAsync(1, 20, null, default, "2026-02-30", null, null));
        await Assert.ThrowsAsync<BusinessException>(() => wallet.GetAsync(1, 20, null, default, "2026-12-31", "2026-01-01", null));
        await Assert.ThrowsAsync<BusinessException>(() => wallet.GetAsync(1, 20, null, default, null, null, "pending"));
    }
    [Fact] public async Task Empty_database_returns_zero_calendar_and_no_fabricated_operating_costs()
    {
        var isolated = new PostgresFixture(); await isolated.InitializeAsync();
        try
        {
            await using var db = isolated.Context();
            foreach (var range in new[] {"today", "week", "month"})
            {
                var result = await new AdminFinanceService(db, new TestClock(Now)).GetAsync(range, "refunds", default);
                Assert.Equal("0", result.Metrics.CustomerPayments.Value); Assert.Equal("0", result.Metrics.PlatformRevenue.Value);
                Assert.Equal(range == "today" ? 24 : range == "week" ? 7 : 30, result.Chart.Count);
                Assert.Null(result.Cashflow.OperatingCosts); Assert.Empty(result.Wallet.Items);
            }
        }
        finally {await isolated.DisposeAsync();}
    }
    [Fact] public async Task Online_hold_payout_and_refund_are_distinct_from_cash_and_driver_income()
    {
        var isolated = new PostgresFixture(); await isolated.InitializeAsync();
        try
        {
            var driver = await isolated.SeedAsync(); await using var db = isolated.Context();
            var driverWallet = new DriverWallet {DriverId = driver.Profile.Id}; db.DriverWallets.Add(driverWallet); await db.SaveChangesAsync();
            var system = await db.SystemWallets.SingleAsync(); decimal held = 0;
            for (var index = 0; index < 3; index++)
            {
                var amount = index == 2 ? 50000m : 100000m; var trip = DispatchDatabaseTests.Trip();
                trip.Fare = new() {TripId = trip.Id, FareAmount = amount, CommissionAmount = 0, PaymentMethod = DispatchPayment.Online, PaymentStatus = TripPaymentStatus.Paid, PaidAt = Now};
                if (index == 1) {trip.Status = DispatchTripStatus.Completed; trip.EndedAt = Now;}
                db.DispatchTrips.Add(trip);
                var payment = new TripPayment {TripId = trip.Id, Amount = amount, Provider = "test", OrderCode = Guid.NewGuid().ToString(), PaymentStatus = OnlinePaymentStatus.Paid, FundsStatus = TripFundsStatus.Held, PaidAt = Now, CreatedAt = Now.AddMinutes(-1), UpdatedAt = Now};
                db.TripPayments.Add(payment); held += amount;
                db.SystemWalletTransactions.Add(new() {WalletId = system.Id, TripId = trip.Id, TripPaymentId = payment.Id, Type = SystemWalletTransactionType.TripPaymentHeld, TripHeldChange = amount, TripHeldBalanceAfter = held, IdempotencyKey = "held:" + payment.Id, Description = "Held", CreatedAt = Now});
                if (index == 1)
                {
                    var credit = new DriverWalletTransaction {WalletId = driverWallet.Id, TripId = trip.Id, Type = DriverWalletTransactionType.TripIncome, Amount = amount, IdempotencyKey = "payout:" + trip.Id, Description = "Income", CreatedAt = Now};
                    db.DriverWalletTransactions.Add(credit); held -= amount; payment.FundsStatus = TripFundsStatus.Settled; payment.SettledAt = Now;
                    db.SystemWalletTransactions.Add(new() {WalletId = system.Id, TripId = trip.Id, TripPaymentId = payment.Id, DriverWalletTransactionId = credit.Id, Type = SystemWalletTransactionType.TripPayout, TripHeldChange = -amount, TripHeldBalanceAfter = held, IdempotencyKey = "payout:" + trip.Id, Description = "Payout", CreatedAt = Now});
                }
                if (index == 2)
                {
                    held -= amount; payment.FundsStatus = TripFundsStatus.Refunded; payment.RefundedAt = Now; payment.RefundReference = "refund-test";
                    db.SystemWalletTransactions.Add(new() {WalletId = system.Id, TripId = trip.Id, TripPaymentId = payment.Id, Type = SystemWalletTransactionType.CustomerRefund, TripHeldChange = -amount, TripHeldBalanceAfter = held, IdempotencyKey = "refund:" + trip.Id, Description = "Refund", CreatedAt = Now});
                }
            }
            system.TripHeldBalance = held; await db.SaveChangesAsync();
            var service = new AdminFinanceService(db, new TestClock(Now)); var result = await service.GetAsync("today", "refunds", default);
            Assert.Equal("100000", result.Wallet.TripHeldBalance); Assert.Equal("250000", result.Metrics.CustomerPayments.Value);
            Assert.Equal("100000", result.Metrics.DriverIncome.Value); Assert.Equal("50000", result.Metrics.CustomerRefunds.Value);
            Assert.Equal("250000", result.Cashflow.CustomerReceipts); Assert.Equal("100000", result.Cashflow.DriverPayments);
            Assert.Equal("100000", result.Cashflow.TripNet); Assert.Single(result.Wallet.Items);
            Assert.Equal("CustomerRefund", result.Wallet.Items[0].Type); Assert.Equal("0", result.Metrics.PlatformRevenue.Value);
        }
        finally {await isolated.DisposeAsync();}
    }
}
