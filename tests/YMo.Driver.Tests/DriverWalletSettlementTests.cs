using Microsoft.EntityFrameworkCore;
using Xunit;
using YMo_BE.Dispatch;
using YMo_BE.Entities;
using YMo_BE.Helpers;
using YMo_BE.Repositories;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class DriverWalletSettlementTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private async Task<(DispatchTestHarness Harness, Guid DriverId, Guid TripId)> Ready(decimal balance,
        DispatchPayment payment = DispatchPayment.Cash, TripPaymentStatus status = TripPaymentStatus.Pending, decimal amount = 100000m, decimal fee = 10000m)
    {
        var h = new DispatchTestHarness(postgres); var driver = await h.Online(); var trip = await h.Book();
        await using (var db = postgres.Context())
        {
            db.DriverWallets.Add(new() {DriverId = driver.DriverId, Balance = balance, HeldBalance = 2000,
                CreatedAt = TestData.Now, UpdatedAt = TestData.Now});
            var stored = (await db.DispatchTrips.FindAsync(trip.Id))!;
            stored.Fare!.FareAmount = amount; stored.Fare.CommissionAmount = fee; stored.Fare.CommissionRate = 10;
            stored.Fare.PaymentMethod = payment; stored.Fare.PaymentStatus = status;
            stored.Fare.PaidAt = status == TripPaymentStatus.Paid ? TestData.Now : null;
            await db.SaveChangesAsync();
        }
        Assert.NotNull(await h.Run(s => s.TryOfferAsync(trip.Id, new(driver.DriverId, 100, 500), default)));
        await h.Run(s => s.AcceptAsync(driver.DriverId, trip.Id, default));
        await h.Run(s => s.TransitionAsync(driver.DriverId, trip.Id, DispatchTripStatus.Arrived, default));
        await h.Run(s => s.TransitionAsync(driver.DriverId, trip.Id, DispatchTripStatus.InProgress, default));
        return (h, driver.DriverId, trip.Id);
    }

    [Theory]
    [InlineData(30000, 20000)]
    [InlineData(5000, -5000)]
    [InlineData(-5000, -15000)]
    public async Task Cash_deducts_only_stored_fee_and_allows_debt(int starting, int expected)
    {
        var (h, driver, trip) = await Ready(starting);
        await h.Run(s => s.TransitionAsync(driver, trip, DispatchTripStatus.Completed, default));
        await using var db = postgres.Context();
        var wallet = await db.DriverWallets.SingleAsync(x => x.DriverId == driver);
        Assert.Equal(expected, wallet.Balance); Assert.Equal(2000, wallet.HeldBalance);
        var entry = Assert.Single(await db.DriverWalletTransactions.Where(x => x.WalletId == wallet.Id).ToArrayAsync());
        Assert.Equal(DriverWalletTransactionType.PlatformFee, entry.Type); Assert.Equal(10000, entry.Amount);
        Assert.Equal(expected, entry.BalanceAfter); Assert.Equal(2000, entry.HeldBalanceAfter);
        Assert.Equal(trip, entry.TripId); Assert.Equal($"trip:{trip:D}:platform-fee", entry.IdempotencyKey);
        Assert.Contains((await db.DispatchTrips.FindAsync(trip))!.TripCode, entry.Description);
    }

    [Theory]
    [InlineData(5000, 105000, 95000)]
    [InlineData(-5000, 95000, 85000)]
    public async Task Paid_online_posts_gross_income_then_fee_with_exact_intermediate_balances(int starting, int afterIncome, int afterFee)
    {
        var (h, driver, trip) = await Ready(starting, DispatchPayment.Online, TripPaymentStatus.Paid);
        await h.Run(s => s.TransitionAsync(driver, trip, DispatchTripStatus.Completed, default));
        await using var db = postgres.Context(); var wallet = await db.DriverWallets.SingleAsync(x => x.DriverId == driver);
        var entries = await db.DriverWalletTransactions.Where(x => x.WalletId == wallet.Id).OrderBy(x => x.Sequence).ToArrayAsync();
        Assert.Equal(2, entries.Length);
        Assert.Equal(DriverWalletTransactionType.TripIncome, entries[0].Type); Assert.Equal(100000, entries[0].Amount);
        Assert.Equal(afterIncome, entries[0].BalanceAfter); Assert.Equal($"trip:{trip:D}:income", entries[0].IdempotencyKey);
        Assert.Equal(DriverWalletTransactionType.PlatformFee, entries[1].Type); Assert.Equal(afterFee, entries[1].BalanceAfter);
        Assert.All(entries, e => Assert.Equal(trip, e.TripId)); Assert.Equal(afterFee, wallet.Balance);
        Assert.Equal(entries[0].CreatedAt, entries[1].CreatedAt); Assert.True(entries[0].Sequence < entries[1].Sequence);
    }

    [Theory]
    [InlineData(TripPaymentStatus.Pending)]
    [InlineData(TripPaymentStatus.Failed)]
    [InlineData(TripPaymentStatus.Cancelled)]
    public async Task Unconfirmed_online_payment_cannot_complete_or_change_wallet(TripPaymentStatus status)
    {
        var (h, driver, trip) = await Ready(5000, DispatchPayment.Online, status);
        var error = await Assert.ThrowsAsync<BusinessException>(() => h.Run(s => s.TransitionAsync(driver, trip, DispatchTripStatus.Completed, default)));
        Assert.Equal("TRIP_PAYMENT_NOT_CONFIRMED", error.Code);
        await using var db = postgres.Context();
        Assert.Equal(DispatchTripStatus.InProgress, (await db.DispatchTrips.FindAsync(trip))!.Status);
        Assert.Equal(5000, (await db.DriverWallets.SingleAsync(x => x.DriverId == driver)).Balance);
        Assert.Empty(await db.DriverWalletTransactions.Where(x => x.TripId == trip).ToArrayAsync());
    }

    [Fact] public async Task Concurrent_completion_retries_post_exactly_once()
    {
        var (h, driver, trip) = await Ready(5000, DispatchPayment.Online, TripPaymentStatus.Paid);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => h.Run(s => s.TransitionAsync(driver, trip, DispatchTripStatus.Completed, default))));
        await using var db = postgres.Context();
        Assert.Equal(95000, (await db.DriverWallets.SingleAsync(x => x.DriverId == driver)).Balance);
        Assert.Equal(2, await db.DriverWalletTransactions.CountAsync(x => x.TripId == trip));
    }

    [Fact] public async Task Zero_fare_and_fee_complete_without_zero_ledger_movements()
    {
        var (h, driver, trip) = await Ready(-5000, amount: 0, fee: 0);
        for (var i = 0; i < 2; i++) await h.Run(s => s.TransitionAsync(driver, trip, DispatchTripStatus.Completed, default));
        await using var db = postgres.Context();
        Assert.Equal(-5000, (await db.DriverWallets.SingleAsync(x => x.DriverId == driver)).Balance);
        Assert.Empty(await db.DriverWalletTransactions.Where(x => x.TripId == trip).ToArrayAsync());
    }

    [Fact] public async Task History_has_trip_code_and_orders_same_time_fee_after_income_in_reverse_chronology()
    {
        var (h, driver, trip) = await Ready(-5000, DispatchPayment.Online, TripPaymentStatus.Paid);
        await h.Run(s => s.TransitionAsync(driver, trip, DispatchTripStatus.Completed, default));
        await using var db = postgres.Context();
        var incomeId = Guid.Parse("ffffffff-ffff-4fff-8fff-ffffffffffff");
        var feeId = Guid.Parse("00000000-0000-4000-8000-000000000001");
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE \"DriverWalletTransaction\" SET \"Id\" = {incomeId} WHERE \"TripId\" = {trip} AND \"Type\" = 1");
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE \"DriverWalletTransaction\" SET \"Id\" = {feeId} WHERE \"TripId\" = {trip} AND \"Type\" = 2");
        var page = await new DriverWalletService(new DriverWalletRepository(db)).HistoryAsync(driver, new(), default);
        Assert.Equal(2, page.Items.Count); Assert.Equal(DriverWalletTransactionType.PlatformFee, page.Items[0].Type);
        Assert.Equal("-10000", page.Items[0].BalanceChange); Assert.Equal("85000", page.Items[0].BalanceAfter);
        var code = (await db.DispatchTrips.FindAsync(trip))!.TripCode;
        Assert.Equal(code, page.Items[0].GetType().GetProperty("TripCode")?.GetValue(page.Items[0]));
    }

    [Fact] public async Task Failed_second_entry_rolls_back_income_wallet_trip_and_completion_notice()
    {
        var (h, driver, trip) = await Ready(5000, DispatchPayment.Online, TripPaymentStatus.Paid);
        await using (var db = postgres.Context())
        {
            // A database constraint in this fixture forces failure only on this trip's fee entry.
            var key = $"trip:{trip:D}:platform-fee";
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"DriverWalletTransaction\" ADD CONSTRAINT \"CK_Test_RejectFee\" CHECK (\"IdempotencyKey\" <> '" + key + "')");
        }
        await Assert.ThrowsAsync<DbUpdateException>(() => h.Run(s => s.TransitionAsync(driver, trip, DispatchTripStatus.Completed, default)));
        await using (var db = postgres.Context())
        {
            Assert.Equal(5000, (await db.DriverWallets.SingleAsync(x => x.DriverId == driver)).Balance);
            Assert.Empty(await db.DriverWalletTransactions.Where(x => x.TripId == trip).ToArrayAsync());
            Assert.Equal(DispatchTripStatus.InProgress, (await db.DispatchTrips.FindAsync(trip))!.Status);
            Assert.Equal(TripAssignmentStatus.InProgress, (await db.TripAssignments.SingleAsync(x => x.TripId == trip)).Status);
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"DriverWalletTransaction\" DROP CONSTRAINT \"CK_Test_RejectFee\"");
        }
        await h.Run(s => s.TransitionAsync(driver, trip, DispatchTripStatus.Completed, default));
        await using var verify = postgres.Context();
        Assert.Equal(95000, (await verify.DriverWallets.SingleAsync(x => x.DriverId == driver)).Balance);
        Assert.Equal(2, await verify.DriverWalletTransactions.CountAsync(x => x.TripId == trip));
    }

    [Theory]
    [InlineData(DispatchPayment.Cash, -10000, 1)]
    [InlineData(DispatchPayment.Online, 90000, 2)]
    public async Task Legacy_driver_without_wallet_gets_one_wallet_when_completing_trip(DispatchPayment payment, int expected, int entries)
    {
        var (h, driver, trip) = await Ready(0, payment, payment == DispatchPayment.Online ? TripPaymentStatus.Paid : TripPaymentStatus.Pending);
        await using (var db = postgres.Context()) await db.DriverWallets.Where(x => x.DriverId == driver).ExecuteDeleteAsync();
        await h.Run(s => s.TransitionAsync(driver, trip, DispatchTripStatus.Completed, default));
        await using var verify = postgres.Context();
        Assert.Equal(expected, Assert.Single(await verify.DriverWallets.Where(x => x.DriverId == driver).ToArrayAsync()).Balance);
        Assert.Equal(entries, await verify.DriverWalletTransactions.CountAsync(x => x.TripId == trip));
    }

    [Theory]
    [InlineData(DispatchPayment.Cash)]
    [InlineData(DispatchPayment.Online)]
    public async Task Actual_income_uses_completed_trip_net_for_both_payment_methods(DispatchPayment method)
    {
        var (h, driver, trip) = await Ready(0, method, method == DispatchPayment.Online ? TripPaymentStatus.Paid : TripPaymentStatus.Pending);
        await h.Run(s => s.TransitionAsync(driver, trip, DispatchTripStatus.Completed, default));
        await using var db = postgres.Context();
        var income = await new DriverIncomeService(db, h.Sessions.Clock).TodayAsync(driver, default);
        Assert.Equal("90000", income.DriverIncomeAmount);
        if (method == DispatchPayment.Cash) Assert.False(await db.DriverWalletTransactions.AnyAsync(x => x.TripId == trip && x.Type == DriverWalletTransactionType.TripIncome));
    }

    [Fact] public async Task Online_zero_fee_posts_only_income_and_debt_is_offset()
    {
        var (h, driver, trip) = await Ready(-5000, DispatchPayment.Online, TripPaymentStatus.Paid, fee: 0);
        await h.Run(s => s.TransitionAsync(driver, trip, DispatchTripStatus.Completed, default));
        await using var db = postgres.Context();
        Assert.Equal(95000, (await db.DriverWallets.SingleAsync(x => x.DriverId == driver)).Balance);
        Assert.Equal(DriverWalletTransactionType.TripIncome, Assert.Single(await db.DriverWalletTransactions.Where(x => x.TripId == trip).ToArrayAsync()).Type);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Missing_fare_or_numeric_overflow_rolls_back_completion(bool overflow)
    {
        var initial = overflow ? 999999999999999999m : 5000m;
        var (h, driver, trip) = await Ready(initial, DispatchPayment.Online, TripPaymentStatus.Paid);
        if (!overflow)
        {
            await using var db = postgres.Context(); var fare = await db.TripFares.SingleAsync(x => x.TripId == trip);
            fare.FareAmount = null; fare.CommissionAmount = null; await db.SaveChangesAsync();
        }
        var error = await Assert.ThrowsAsync<BusinessException>(() => h.Run(s => s.TransitionAsync(driver, trip, DispatchTripStatus.Completed, default)));
        Assert.Equal(overflow ? "WALLET_BALANCE_LIMIT" : "TRIP_FARE_NOT_READY", error.Code);
        await using var verify = postgres.Context();
        Assert.Equal(initial, (await verify.DriverWallets.SingleAsync(x => x.DriverId == driver)).Balance);
        Assert.Equal(DispatchTripStatus.InProgress, (await verify.DispatchTrips.FindAsync(trip))!.Status);
        Assert.False(await verify.DriverWalletTransactions.AnyAsync(x => x.TripId == trip));
    }

    [Fact] public async Task Distinct_trips_posting_concurrently_to_one_wallet_do_not_lose_updates()
    {
        var (h, driver, firstId) = await Ready(50000);
        Guid secondId;
        await using (var db = postgres.Context())
        {
            var assignment = await db.TripAssignments.SingleAsync(x => x.TripId == firstId);
            assignment.Status = TripAssignmentStatus.Completed; assignment.EndedAt = TestData.Now;
            (await db.DispatchTrips.FindAsync(firstId))!.Status = DispatchTripStatus.Completed;
            var second = DispatchDatabaseTests.Trip(); second.Status = DispatchTripStatus.Completed; second.EndedAt = TestData.Now;
            second.Fare = new() {TripId = second.Id, FareAmount = 100000, CommissionAmount = 10000};
            second.Assignments.Add(new() {DriverId = driver, DriverSessionId = assignment.DriverSessionId, TripId = second.Id,
                Status = TripAssignmentStatus.Completed, AcceptedAt = TestData.Now, EndedAt = TestData.Now, UpdatedAt = TestData.Now});
            db.DispatchTrips.Add(second); await db.SaveChangesAsync(); secondId = second.Id;
        }
        await Task.WhenAll(new[] {firstId, secondId}.Select(async id => {
            await using var db = postgres.Context(); await using var tx = await db.Database.BeginTransactionAsync();
            var trip = (await db.DispatchTrips.FindAsync(id))!;
            await new DriverTripWalletSettlement(db).PostAsync(driver, trip, TestData.Now, default);
            await db.SaveChangesAsync(); await tx.CommitAsync();
        }));
        await using var verify = postgres.Context();
        Assert.Equal(30000, (await verify.DriverWallets.SingleAsync(x => x.DriverId == driver)).Balance);
        Assert.Equal(2, await verify.DriverWalletTransactions.CountAsync(x => x.TripId == firstId || x.TripId == secondId));
    }

    [Fact] public async Task History_filters_pages_and_signed_balances_remain_driver_scoped()
    {
        var (h, driver, trip) = await Ready(-5000, DispatchPayment.Online, TripPaymentStatus.Paid);
        await h.Run(s => s.TransitionAsync(driver, trip, DispatchTripStatus.Completed, default));
        var (otherHarness, otherDriver, otherTrip) = await Ready(0);
        await otherHarness.Run(s => s.TransitionAsync(otherDriver, otherTrip, DispatchTripStatus.Completed, default));
        await using var db = postgres.Context(); var service = new DriverWalletService(new DriverWalletRepository(db));
        var first = await service.HistoryAsync(driver, new() {PageSize = 1}, default);
        var next = await service.HistoryAsync(driver, new() {PageSize = 1, Page = 2}, default);
        Assert.Equal(2, first.TotalCount); Assert.True(first.HasMore); Assert.False(next.HasMore);
        Assert.Equal(DriverWalletTransactionType.PlatformFee, Assert.Single(first.Items).Type);
        Assert.Equal(DriverWalletTransactionType.TripIncome, Assert.Single(next.Items).Type);
        Assert.Equal(trip, first.Items[0].TripId); Assert.Equal(trip, next.Items[0].TripId);
        var fee = await service.HistoryAsync(otherDriver, new() {Direction = "out", Date = DriverTime.LocalDate(TestData.Now).ToString("yyyy-MM-dd")}, default);
        Assert.Equal("-10000", Assert.Single(fee.Items).BalanceAfter);
        Assert.Equal("-10000", (await service.GetAsync(otherDriver, default)).Balance);
        Assert.Empty((await service.HistoryAsync(driver, new() {Date = "2026-12-20"}, default)).Items);
    }
}
