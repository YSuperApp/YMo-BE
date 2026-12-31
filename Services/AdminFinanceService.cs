using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Enums;
using YMo_BE.Helpers;

namespace YMo_BE.Services;

public sealed class AdminFinanceService(AppDbContext db, TimeProvider clock)
{
    private sealed class AmountEvent { public DateTimeOffset At { get; set; } public decimal Amount { get; set; } }
    private sealed record Bucket(int Year, int Month, int Day, int Hour, decimal Amount)
    {
        public DateOnly Date => new(Year, Month, Day);
    }
    public async Task<AdminFinanceView> GetAsync(string range, string transactions, CancellationToken ct)
    {
        var days = range switch {"today" => 1, "week" => 7, "month" => 30, _ => 0};
        if (days == 0 || transactions is not ("recent" or "refunds")) throw new BusinessException("FINANCE_QUERY_INVALID", "Khoảng thời gian hoặc loại danh sách không hợp lệ.", 400);
        var now = clock.GetUtcNow(); var today = DriverTime.LocalDate(now); var first = today.AddDays(1 - days); var prior = first.AddDays(-days);
        var start = DriverTime.DayBounds(first).Start; var end = DriverTime.DayBounds(today).End; var previousStart = DriverTime.DayBounds(prior).Start;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var wallet = await db.SystemWallets.AsNoTracking().SingleAsync(ct);
        var ledger = db.SystemWalletTransactions.AsNoTracking().Where(x => x.WalletId == wallet.Id);
        var fees = ledger.Where(x => x.Type == SystemWalletTransactionType.PlatformFee ||
            x.Type == SystemWalletTransactionType.Reversal && db.SystemWalletTransactions.Any(original => original.Id == x.ReversalOfId && original.Type == SystemWalletTransactionType.PlatformFee));
        var periodLedger = ledger.Where(x => x.CreatedAt >= start && x.CreatedAt < end);
        var revenue = await BucketsAsync(fees.Select(x => new AmountEvent {At = x.CreatedAt, Amount = x.BalanceChange}), previousStart, end, days == 1, ct);
        var payments = await BucketsAsync(db.TripFares.AsNoTracking().Where(x => x.PaymentStatus == TripPaymentStatus.Paid && x.PaidAt != null && x.FareAmount != null)
            .Select(x => new AmountEvent {At = x.PaidAt!.Value, Amount = x.FareAmount!.Value}), previousStart, end, days == 1, ct);
        var income = await BucketsAsync(db.DispatchTrips.AsNoTracking().Where(x => x.Status == DispatchTripStatus.Completed && x.EndedAt != null && x.Fare != null && x.Fare.PaymentStatus == TripPaymentStatus.Paid && x.Fare.FareAmount != null && x.Fare.CommissionAmount != null)
            .Select(x => new AmountEvent {At = x.EndedAt!.Value, Amount = x.Fare!.FareAmount!.Value - x.Fare.CommissionAmount!.Value}), previousStart, end, days == 1, ct);
        var refunds = await BucketsAsync(ledger.Where(x => x.Type == SystemWalletTransactionType.CustomerRefund)
            .Select(x => new AmountEvent {At = x.CreatedAt, Amount = -x.TripHeldChange}), previousStart, end, days == 1, ct);
        decimal Current(IEnumerable<Bucket> rows) => rows.Where(x => x.Date >= first).Sum(x => x.Amount);
        FinanceMetric Metric(List<Bucket> rows)
        {
            var current = Current(rows); var previous = rows.Where(x => x.Date < first).Sum(x => x.Amount);
            return new(Money(current), Money(previous), previous == 0 ? null : decimal.Round((current - previous) / Math.Abs(previous) * 100m, 2));
        }
        var revenueMetric = Metric(revenue);
        decimal At(List<Bucket> rows, DateOnly day, int hour) => rows.Where(x => x.Date == day && x.Hour == hour).Sum(x => x.Amount);
        var chart = Enumerable.Range(0, days == 1 ? 24 : days).Select(index => {
            var day = days == 1 ? today : first.AddDays(index); var hour = days == 1 ? index : 0;
            return new FinancePoint(days == 1 ? index.ToString("00") + ":00" : day.ToString("dd/MM", CultureInfo.InvariantCulture), Money(At(revenue, day, hour)), Money(At(payments, day, hour)), Money(At(income, day, hour)), Money(At(revenue, day, hour)));
        }).ToList();
        var perService = await (from fee in fees.Where(x => x.CreatedAt >= start && x.CreatedAt < end)
            join trip in db.DispatchTrips on fee.TripId equals trip.Id
            group fee by trip.VehicleType into g select new {Type = g.Key, Amount = g.Sum(x => x.BalanceChange)}).ToListAsync(ct);
        var serviceAmounts = new[] {(Code: "bike", Amount: perService.Where(x => x.Type == VehicleType.Motorcycle).Sum(x => x.Amount)),
            (Code: "car", Amount: perService.Where(x => x.Type == VehicleType.Car).Sum(x => x.Amount)),
            (Code: "other", Amount: perService.Where(x => x.Type != VehicleType.Motorcycle && x.Type != VehicleType.Car).Sum(x => x.Amount))};
        var serviceTotal = serviceAmounts.Sum(x => x.Amount); var canChart = serviceTotal > 0 && serviceAmounts.All(x => x.Amount >= 0);
        var services = serviceAmounts.Select(x => new FinanceServiceShare(x.Code, Money(x.Amount), canChart ? decimal.Round(x.Amount / serviceTotal * 100m, 2) : null)).ToList();
        var received = await periodLedger.Where(x => x.Type == SystemWalletTransactionType.TripPaymentHeld).SumAsync(x => x.TripHeldChange, ct);
        var paidOut = -await periodLedger.Where(x => x.Type == SystemWalletTransactionType.TripPayout).SumAsync(x => x.TripHeldChange, ct);
        var refunded = Current(refunds);
        var listed = transactions == "refunds" ? periodLedger.Where(x => x.Type == SystemWalletTransactionType.CustomerRefund) : periodLedger;
        var count = await listed.CountAsync(ct);
        var entries = await (from entry in listed join trip in db.DispatchTrips on entry.TripId equals trip.Id orderby entry.Sequence descending select new {Entry = entry, trip.TripCode}).Take(50).ToListAsync(ct);
        var totalFees = await ledger.Where(x => x.Type == SystemWalletTransactionType.PlatformFee).SumAsync(x => x.BalanceChange, ct);
        var walletView = new SystemWalletView(Money(wallet.Balance), Money(wallet.TripHeldBalance), Money(totalFees), wallet.UpdatedAt, 1, 50, count,
            entries.Select(x => new SystemWalletEntry(x.Entry.Id.ToString(), x.Entry.Sequence.ToString(CultureInfo.InvariantCulture), x.Entry.Type.ToString(), Money(x.Entry.BalanceChange), Money(x.Entry.TripHeldChange), Money(x.Entry.BalanceAfter), Money(x.Entry.TripHeldBalanceAfter), x.Entry.TripId, x.TripCode, x.Entry.TripPaymentId, x.Entry.DriverWalletTransactionId, x.Entry.Description, x.Entry.CreatedAt)).ToList());
        var withdrawalQuery = db.DriverWithdrawals.AsNoTracking().Where(x => x.CreatedAt >= start && x.CreatedAt < end);
        var withdrawalCount = await withdrawalQuery.CountAsync(ct);
        var withdrawalRows = await (from row in withdrawalQuery join driver in db.DriverProfiles on row.DriverId equals driver.Id orderby row.CreatedAt descending, row.Id descending select new {Row = row, driver.FullName, driver.PhoneNumber}).Take(50).ToListAsync(ct);
        var withdrawals = new AdminWithdrawalPage(withdrawalRows.Select(x => new AdminWithdrawalRow(x.Row.Id, x.Row.DriverId, x.FullName, x.PhoneNumber, Money(x.Row.Amount), x.Row.Status.ToString(), x.Row.TransferReference, x.Row.Note, x.Row.CreatedAt, x.Row.UpdatedAt, x.Row.CompletedAt)).ToList(), 1, 50, withdrawalCount);
        var counts = await db.DriverWithdrawals.AsNoTracking().GroupBy(x => x.Status).Select(g => new {Status = g.Key, Count = g.Count()}).ToDictionaryAsync(x => x.Status, x => x.Count, ct);
        var result = new AdminFinanceView(range, first, today, DriverTime.ZoneId, now,
            new(revenueMetric, Metric(payments), Metric(income), revenueMetric, Metric(refunds)), chart, services,
            new(Money(received), Money(paidOut), Money(refunded), null, Money(received - paidOut - refunded)), walletView, withdrawals,
            new(counts.Values.Sum(), counts.GetValueOrDefault(DriverWithdrawalStatus.Pending), counts.GetValueOrDefault(DriverWithdrawalStatus.Processing), counts.GetValueOrDefault(DriverWithdrawalStatus.Completed), counts.GetValueOrDefault(DriverWithdrawalStatus.Rejected), counts.GetValueOrDefault(DriverWithdrawalStatus.Cancelled)));
        await tx.CommitAsync(ct); return result;
    }
    private static async Task<List<Bucket>> BucketsAsync(IQueryable<AmountEvent> query, DateTimeOffset start, DateTimeOffset end, bool hourly, CancellationToken ct) =>
        await query.Where(x => x.At >= start && x.At < end).GroupBy(x => new {x.At.AddHours(7).Year, x.At.AddHours(7).Month, x.At.AddHours(7).Day, Hour = hourly ? x.At.AddHours(7).Hour : 0})
            .Select(g => new Bucket(g.Key.Year, g.Key.Month, g.Key.Day, g.Key.Hour, g.Sum(x => x.Amount))).ToListAsync(ct);
    private static string Money(decimal value) => value.ToString("0", CultureInfo.InvariantCulture);
}
