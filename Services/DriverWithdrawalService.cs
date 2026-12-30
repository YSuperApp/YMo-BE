using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Helpers;

namespace YMo_BE.Services;

public sealed class DriverWithdrawalService(AppDbContext db,TimeProvider clock)
{
    private const decimal MaxMoney=999999999999999999m;
    private static string Money(decimal value)=>value.ToString("0",CultureInfo.InvariantCulture);
    private static string Mask(string account)=>"•••• "+account[^Math.Min(4,account.Length)..];
    private static BusinessException BankRequired()=>new("WITHDRAWAL_BANK_REQUIRED","Chưa có ngân hàng thụ hưởng. Vui lòng liên hệ hỗ trợ để cập nhật hồ sơ.",409);
    private static DriverWithdrawalReceipt Map(DriverWithdrawal row)=>new(row.Id,Money(row.Amount),row.Status.ToString(),row.CreatedAt);

    public async Task<DriverWithdrawalOptions> OptionsAsync(Guid driverId,CancellationToken ct)
    {
        if(!await db.DriverProfiles.AnyAsync(x=>x.Id==driverId,ct))throw new BusinessException("DRIVER_NOT_FOUND","Không tìm thấy tài xế.",404);
        var wallet=await db.DriverWallets.AsNoTracking().SingleOrDefaultAsync(x=>x.DriverId==driverId,ct);
        var bank=await db.DriverBanks.AsNoTracking().SingleOrDefaultAsync(x=>x.DriverId==driverId,ct);
        return new(Money(wallet?.Balance??0),Money(wallet?.HeldBalance??0),bank is null?null:new(bank.Id,bank.BankName,Mask(bank.AccountNumber),bank.AccountHolderName,bank.UpdatedAt));
    }

    public async Task<DriverWithdrawalReceipt> CreateAsync(Guid driverId,CreateDriverWithdrawalInput input,CancellationToken ct)
    {
        if(input.RequestId==Guid.Empty||input.Amount is null||!Regex.IsMatch(input.Amount,@"\A[1-9][0-9]{0,17}\z")||!decimal.TryParse(input.Amount,NumberStyles.None,CultureInfo.InvariantCulture,out var amount))
            throw new BusinessException("WITHDRAWAL_INVALID","Nhập số tiền VND nguyên lớn hơn 0 và ngân hàng nhận tiền hợp lệ.",400);
        db.ChangeTracker.Clear();
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        // Keep the same driver -> wallet lock order as top-up, settlement and office profile updates.
        var driver=await db.DriverProfiles.FromSqlInterpolated($"SELECT * FROM \"DriverProfiles\" WHERE \"Id\" = {driverId} FOR UPDATE").SingleOrDefaultAsync(ct)
            ??throw new BusinessException("DRIVER_NOT_FOUND","Không tìm thấy tài xế.",404);
        var existing=await db.DriverWithdrawals.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==input.RequestId,ct);
        if(existing is not null){
            if(existing.DriverId!=driverId||existing.Amount!=amount)
                throw new BusinessException("WITHDRAWAL_REQUEST_CONFLICT","Mã yêu cầu đã được sử dụng. Vui lòng kiểm tra lại yêu cầu rút tiền.",409);
            await tx.CommitAsync(ct);return Map(existing);
        }
        var bank=await db.DriverBanks.AsNoTracking().SingleOrDefaultAsync(x=>x.DriverId==driverId,ct)??throw BankRequired();
        if(string.IsNullOrWhiteSpace(bank.BankCode)||string.IsNullOrWhiteSpace(bank.BankName)||string.IsNullOrWhiteSpace(bank.AccountHolderName)||!Regex.IsMatch(bank.AccountNumber,@"\A[0-9]{1,50}\z"))throw BankRequired();
        var wallet=await db.DriverWallets.FromSqlInterpolated($"SELECT * FROM \"DriverWallet\" WHERE \"DriverId\" = {driverId} FOR UPDATE").SingleOrDefaultAsync(ct);
        if(wallet is null||wallet.Balance<amount)throw new BusinessException("WITHDRAWAL_INSUFFICIENT_BALANCE","Số tiền rút vượt số dư khả dụng. Vui lòng kiểm tra lại số dư.",409);
        if(wallet.HeldBalance+amount>MaxMoney)throw new BusinessException("WALLET_BALANCE_LIMIT","Số tiền đang giữ vượt giới hạn lưu trữ.",409);
        var now=clock.GetUtcNow();if(now<wallet.UpdatedAt)now=wallet.UpdatedAt;
        var row=new DriverWithdrawal{Id=input.RequestId,WalletId=wallet.Id,DriverId=driverId,Amount=amount,Status=DriverWithdrawalStatus.Pending,CreatedAt=now,UpdatedAt=now};
        wallet.Balance-=amount;wallet.HeldBalance+=amount;wallet.UpdatedAt=now;
        var ledger=new DriverWalletTransaction{WalletId=wallet.Id,Type=DriverWalletTransactionType.WithdrawalHold,Amount=amount,WithdrawalId=row.Id,
            BalanceAfter=wallet.Balance,HeldBalanceAfter=wallet.HeldBalance,CreatedAt=now,IdempotencyKey=$"withdrawal:{row.Id:D}:hold",Description=$"Giữ tiền cho yêu cầu rút #{row.Id:D}."};
        db.DriverWithdrawals.Add(row);db.DriverWalletTransactions.Add(ledger);
        db.DriverNotifications.Add(new(){DriverAccountId=driver.AccountId,Type=DriverNotificationType.Withdrawal,WithdrawalId=row.Id,WalletTransactionId=ledger.Id,
            Title="Đã tiếp nhận yêu cầu rút tiền",Body=$"YMo đã tiếp nhận yêu cầu rút {amount.ToString("N0",CultureInfo.GetCultureInfo("vi-VN"))} đ.",CreatedAt=now,IdempotencyKey=$"withdrawal:{row.Id:D}:requested"});
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return Map(row);
    }
}
