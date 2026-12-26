using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using YMo_BE.Data;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Helpers;

namespace YMo_BE.Services;

public sealed class DriverTopUpService(AppDbContext db, IPayOsGateway gateway, IOptions<PayOsOptions> options, TimeProvider clock)
{
    public async Task<DriverTopUpResponse> CreateAsync(Guid driverId, CreateDriverTopUpRequest input, CancellationToken ct)
    {
        Enabled();
        if (input.RequestId == Guid.Empty || input.Amount is < 2000 or > 999999999)
            throw new BusinessException("TOP_UP_INVALID", "Số tiền nạp phải từ 2.000 đến 999.999.999 đồng và có mã yêu cầu hợp lệ.", 400);
        db.ChangeTracker.Clear();
        DriverWalletTopUp topUp;
        await using (var tx = await db.Database.BeginTransactionAsync(ct)) {
            await LockDriver(driverId, ct);
            topUp = await db.DriverWalletTopUps.SingleOrDefaultAsync(x => x.DriverId == driverId && x.RequestId == input.RequestId, ct)
                ?? new() {DriverId = driverId, RequestId = input.RequestId, Amount = input.Amount, CreatedAt = clock.GetUtcNow()};
            if (topUp.Amount != input.Amount) throw new BusinessException("TOP_UP_REQUEST_CONFLICT", "Mã yêu cầu này đã được dùng cho số tiền khác.", 409);
            if (db.Entry(topUp).State == EntityState.Detached) db.DriverWalletTopUps.Add(topUp);
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        }
        if (topUp.Status == "Paid") return Map(topUp);
        var payment = await gateway.CreateAsync(topUp.OrderCode, topUp.Amount, topUp.Id, ct);
        return await ApplyAsync(driverId, topUp.Id, payment, ct);
    }
    public async Task<DriverTopUpResponse> ReadAsync(Guid driverId, Guid id, CancellationToken ct)
    {
        var topUp = await db.DriverWalletTopUps.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.DriverId == driverId, ct) ?? throw NotFound();
        if (topUp.Status == "Paid") return Map(topUp);
        Enabled();
        PayOsPayment payment;
        try {payment = await gateway.ReadAsync(topUp.OrderCode, ct);}
        catch (BusinessException ex) when (ex.Code == "PAYOS_UNAVAILABLE" && !ct.IsCancellationRequested) {
            // A durable intent can precede provider creation. Recover using its existing order code.
            payment = await gateway.CreateAsync(topUp.OrderCode, topUp.Amount, topUp.Id, ct);
        }
        return await ApplyAsync(driverId, id, payment, ct);
    }
    public async Task<DriverTopUpResponse> CancelAsync(Guid driverId, Guid id, CancellationToken ct)
    {
        var topUp = await db.DriverWalletTopUps.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.DriverId == driverId, ct) ?? throw NotFound();
        if (topUp.Status != "Pending") return Map(topUp);
        Enabled();
        var payment = await gateway.ReadAsync(topUp.OrderCode, ct);
        ValidatePayment(topUp, payment);
        if (payment.Status is "PAID" or "CANCELLED" or "EXPIRED") return await ApplyAsync(driverId, id, payment, ct);
        if (payment.AmountPaid > 0) {
            await ApplyAsync(driverId, id, payment, ct);
            throw new BusinessException("TOP_UP_PARTIALLY_PAID", "Giao dịch đã nhận một phần tiền nên chưa thể hủy. Vui lòng liên hệ hỗ trợ.", 409);
        }
        var cancelled = await gateway.CancelAsync(topUp.OrderCode, ct);
        var result = await ApplyAsync(driverId, id, cancelled, ct);
        if (result.Status == "Pending") throw new BusinessException("TOP_UP_CANCEL_NOT_CONFIRMED", "Chưa xác nhận được việc hủy giao dịch. Vui lòng kiểm tra và thử hủy lại.", 409);
        return result;
    }
    public async Task<DriverTopUpResponse?> LatestAsync(Guid driverId, CancellationToken ct)
    {
        var id = await db.DriverWalletTopUps.AsNoTracking().Where(x => x.DriverId == driverId).OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.OrderCode)
            .Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        return id is { } value ? await ReadAsync(driverId, value, ct) : null;
    }
    public async Task WebhookAsync(string raw, CancellationToken ct)
    {
        Enabled();
        var data = await gateway.VerifyAsync(raw, ct);
        var topUp = await db.DriverWalletTopUps.AsNoTracking().SingleOrDefaultAsync(x => x.OrderCode == data.OrderCode, ct);
        // PayOS sends a signed sample when registering a webhook. Unknown orders are never credited.
        if (topUp is null) return;
        // Webhook amount is the individual transfer; partial transfers can together fully fund the intent.
        // Credit only the stored amount after the separate signed provider lookup below.
        if (data.Currency != "VND" || data.Code != "00" || data.Amount <= 0) throw Mismatch();
        var payment = await gateway.ReadAsync(topUp.OrderCode, ct);
        if (payment.PaymentLinkId != data.PaymentLinkId) throw Mismatch();
        await ApplyAsync(topUp.DriverId, topUp.Id, payment, ct);
    }
    private async Task<DriverTopUpResponse> ApplyAsync(Guid driverId, Guid id, PayOsPayment payment, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var driver = await LockDriver(driverId, ct);
        var topUp = await db.DriverWalletTopUps.FromSqlInterpolated($"SELECT * FROM \"DriverWalletTopUp\" WHERE \"Id\" = {id} AND \"DriverId\" = {driverId} FOR UPDATE").SingleOrDefaultAsync(ct) ?? throw NotFound();
        ValidatePayment(topUp, payment);
        if (topUp.Status == "Paid") return Map(topUp);
        if (payment.QrCode is not null && !PayOsGateway.ValidQrCode(payment.QrCode)) throw Mismatch();
        if (payment.Status == "PAID") {
            if (payment.AmountPaid < topUp.Amount) throw Mismatch();
            var wallet = await db.DriverWallets.FromSqlInterpolated($"SELECT * FROM \"DriverWallet\" WHERE \"DriverId\" = {driverId} FOR UPDATE").SingleOrDefaultAsync(ct);
            var now = clock.GetUtcNow();
            if (wallet is null) {wallet = new() {DriverId = driverId, CreatedAt = now, UpdatedAt = now}; db.DriverWallets.Add(wallet);}
            if (wallet.Balance + topUp.Amount > 999999999999999999m) throw new BusinessException("WALLET_BALANCE_LIMIT", "Số dư ví vượt giới hạn lưu trữ.", 409);
            wallet.Balance += topUp.Amount; wallet.UpdatedAt = now < wallet.UpdatedAt ? wallet.UpdatedAt : now;
            var entry = new DriverWalletTransaction {WalletId = wallet.Id, TopUpId = id, Type = DriverWalletTransactionType.TopUp,
                Amount = topUp.Amount, BalanceAfter = wallet.Balance, HeldBalanceAfter = wallet.HeldBalance, CreatedAt = wallet.UpdatedAt,
                IdempotencyKey = $"top-up:{id:D}", Description = $"Nạp tiền vào ví #{topUp.OrderCode}"};
            db.DriverWalletTransactions.Add(entry);
            db.DriverNotifications.Add(new() {DriverAccountId = driver.AccountId, Type = DriverNotificationType.Wallet,
                Title = "Nạp tiền thành công", Body = $"Đã cộng {topUp.Amount.ToString("N0", CultureInfo.GetCultureInfo("vi-VN"))} đ vào ví tài xế.",
                WalletTransactionId = entry.Id, IdempotencyKey = $"top-up:{id:D}", CreatedAt = now});
            topUp.Status = "Paid"; topUp.PaidAt = now;
        } else if (payment.Status is "CANCELLED" or "EXPIRED") topUp.Status = payment.Status == "CANCELLED" ? "Cancelled" : "Expired";
        // Older provider responses must not revert a terminal or paid local state.
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Map(topUp, topUp.Status == "Pending" ? payment.CheckoutUrl : null, payment.QrCode, payment.PaymentDetails);
    }
    private async Task<DriverProfile> LockDriver(Guid id, CancellationToken ct) =>
        await db.DriverProfiles.FromSqlInterpolated($"SELECT * FROM \"DriverProfiles\" WHERE \"Id\" = {id} FOR UPDATE").SingleOrDefaultAsync(ct)
        ?? throw new BusinessException("DRIVER_NOT_FOUND", "Không tìm thấy tài xế.", 404);
    private void Enabled() {if (!options.Value.Enabled) throw new BusinessException("PAYOS_DISABLED", "Nạp tiền chưa sẵn sàng. Vui lòng thử lại sau.", 503);}
    private static DriverTopUpResponse Map(DriverWalletTopUp x, string? checkoutUrl = null, string? qrCode = null, DriverTopUpPaymentDetails? paymentDetails = null) => new(x.Id, x.Amount.ToString(CultureInfo.InvariantCulture), x.Status, checkoutUrl, x.CreatedAt, x.PaidAt, x.Status == "Pending" ? qrCode : null, x.Status == "Pending" ? paymentDetails : null);
    private static void ValidatePayment(DriverWalletTopUp topUp, PayOsPayment payment) {
        if (payment.OrderCode != topUp.OrderCode || payment.Amount != topUp.Amount || !PayOsGateway.ValidCheckout(payment.CheckoutUrl, payment.PaymentLinkId) || payment.AmountPaid < 0) throw Mismatch();
    }
    private static BusinessException NotFound() => new("TOP_UP_NOT_FOUND", "Không tìm thấy giao dịch nạp tiền.", 404);
    private static BusinessException Mismatch() => new("PAYOS_PAYMENT_MISMATCH", "Thông tin thanh toán chưa khớp. Giao dịch chưa được cộng tiền.", 409);
}
