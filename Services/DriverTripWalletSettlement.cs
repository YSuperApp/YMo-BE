using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.Entities;
using YMo_BE.Helpers;

namespace YMo_BE.Services;

public sealed class DriverTripWalletSettlement(AppDbContext db)
{
    private const decimal MaxMoney = 999999999999999999m;

    // The completion service owns the driver/trip locks and transaction. Never commit here.
    public async Task PostAsync(Guid driverId, DispatchTrip trip, DateTimeOffset now, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Wallet settlement requires the completion transaction.");
        var fare = trip.Fare;
        if (fare?.FareAmount is not decimal amount || fare.CommissionAmount is not decimal fee ||
            amount < 0 || amount > MaxMoney || fee < 0 || fee > amount || amount != decimal.Truncate(amount) || fee != decimal.Truncate(fee))
            throw new BusinessException("TRIP_FARE_NOT_READY", "Chưa có giá chuyến và phí nền tảng hợp lệ để quyết toán.", 409);
        if (fare.PromotionId is not null || fare.PlatformSubsidyAmount is > 0)
            throw new BusinessException("TRIP_SUBSIDY_NOT_SUPPORTED", "Chưa hỗ trợ quyết toán chuyến có mã giảm giá hoặc trợ giá.", 409);
        if (fare.PaymentMethod == DispatchPayment.Online && (fare.PaymentStatus != TripPaymentStatus.Paid || fare.PaidAt is null))
            throw new BusinessException("TRIP_PAYMENT_NOT_CONFIRMED", "Chuyến thanh toán trực tuyến chưa được xác nhận thanh toán thành công.", 409);
        if (trip.Status != DispatchTripStatus.Completed) throw new InvalidOperationException("Only completed trips can settle a wallet.");

        var incomeKey = $"trip:{trip.Id:D}:income";
        var feeKey = $"trip:{trip.Id:D}:platform-fee";
        if (await db.DriverWalletTransactions.AnyAsync(x => x.IdempotencyKey == incomeKey || x.IdempotencyKey == feeKey, ct))
            throw new BusinessException("TRIP_WALLET_ALREADY_POSTED", "Chuyến đã có giao dịch ví. Vui lòng kiểm tra trạng thái chuyến.", 409);
        var income = fare.PaymentMethod == DispatchPayment.Online ? amount : 0m;
        if (income == 0 && fee == 0) { MarkSettled(fare, now); return; }

        var wallet = await db.DriverWallets.FromSqlInterpolated($"SELECT * FROM \"DriverWallet\" WHERE \"DriverId\" = {driverId} FOR UPDATE")
            .SingleOrDefaultAsync(ct);
        if (wallet is null)
        {
            wallet = new() {DriverId = driverId, CreatedAt = now, UpdatedAt = now};
            db.DriverWallets.Add(wallet);
        }
        var recordedAt = now < wallet.UpdatedAt ? wallet.UpdatedAt : now;
        wallet.UpdatedAt = recordedAt;
        if (income > 0)
        {
            wallet.Balance = Bounded(wallet.Balance + income);
            Add(wallet, trip, DriverWalletTransactionType.TripIncome, income, incomeKey, $"Tiền chuyến đi #{trip.TripCode}.", recordedAt);
            // Save within the outer transaction so the database assigns income's sequence before fee's.
            await db.SaveChangesAsync(ct);
        }
        if (fee > 0)
        {
            wallet.Balance = Bounded(wallet.Balance - fee);
            var deduction = Add(wallet, trip, DriverWalletTransactionType.PlatformFee, fee, feeKey, $"Phí nền tảng chuyến #{trip.TripCode}.", recordedAt);
            await CreditSystemAsync(trip, deduction, recordedAt, ct);
        }
        MarkSettled(fare, recordedAt);
    }

    private DriverWalletTransaction Add(DriverWallet wallet, DispatchTrip trip, DriverWalletTransactionType type, decimal amount,
        string key, string description, DateTimeOffset time) => db.DriverWalletTransactions.Add(new() {
            WalletId = wallet.Id, Type = type, Amount = amount, BalanceAfter = wallet.Balance, HeldBalanceAfter = wallet.HeldBalance,
            TripId = trip.Id, IdempotencyKey = key, Description = description, CreatedAt = time
        }).Entity;

    private async Task CreditSystemAsync(DispatchTrip trip, DriverWalletTransaction deduction, DateTimeOffset time, CancellationToken ct)
    {
        var system = await db.SystemWallets.FromSqlRaw("SELECT * FROM \"SystemWallet\" WHERE \"Code\" = 'SYSTEM_VND' FOR UPDATE").SingleAsync(ct);
        system.Balance = Bounded(system.Balance + deduction.Amount);
        system.UpdatedAt = new[] {time, system.UpdatedAt}.Max();
        db.SystemWalletTransactions.Add(new() {
            WalletId = system.Id, Type = SystemWalletTransactionType.PlatformFee, BalanceChange = deduction.Amount,
            BalanceAfter = system.Balance, TripHeldBalanceAfter = system.TripHeldBalance,
            TripId = trip.Id, DriverWalletTransactionId = deduction.Id, IdempotencyKey = $"trip:{trip.Id:D}:platform-fee",
            Description = $"Thu phí nền tảng chuyến #{trip.TripCode}.", CreatedAt = system.UpdatedAt
        });
    }

    private static void MarkSettled(TripFare fare, DateTimeOffset time)
    {
        // Legacy fares may not have the complete financial snapshot required by SettledAt.
        if (fare.PaymentStatus == TripPaymentStatus.Paid && fare.PaidAt is not null && fare.CommissionRate is not null)
        {
            fare.PlatformSubsidyAmount ??= 0;
            fare.SettledAt = new[] {time, fare.PaidAt.Value}.Max();
        }
    }
    private static decimal Bounded(decimal balance) => balance is < -MaxMoney or > MaxMoney
        ? throw new BusinessException("WALLET_BALANCE_LIMIT", "Số dư ví vượt giới hạn lưu trữ.", 409) : balance;
}
