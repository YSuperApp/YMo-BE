using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

public sealed class AdminWithdrawalProcessingService(AppDbContext db,TimeProvider clock,IDriverFileStorage storage)
{
    private const string Entity="DriverWithdrawal";
    private const string Accepted="withdrawal.accepted";
    private static BusinessException Conflict()=>new("WITHDRAWAL_STATE_CONFLICT","Yêu cầu đã thay đổi hoặc đang do nhân viên khác xử lý. Vui lòng tải lại.",409);
    private static BusinessException Missing()=>new("WITHDRAWAL_NOT_FOUND","Không tìm thấy yêu cầu rút tiền.",404);
    private static string Money(decimal value)=>value.ToString("0",CultureInfo.InvariantCulture);
    private static string Memo(Guid id)=>"YMO"+id.ToString("N")[..20].ToUpperInvariant();
    private static bool ValidText(string? value,int max,bool required=false)=>value is not null&&value.Length<=max&&(!required||value.Trim().Length>0)&&!value.Any(c=>(char.IsControl(c)&&c is not ('\r' or '\n'))||char.GetUnicodeCategory(c)==UnicodeCategory.Format);
    private Task<Guid?> HandlerAsync(Guid id,CancellationToken ct)=>db.AdminAuditLogs.AsNoTracking().Where(x=>x.EntityType==Entity&&x.EntityId==id.ToString()&&x.Action==Accepted).OrderByDescending(x=>x.CreatedAt).ThenByDescending(x=>x.Id).Select(x=>(Guid?)x.AdminAccountId).FirstOrDefaultAsync(ct);
    private static bool ScopedProof(Guid driver,Guid id,string? key)=>key is not null&&key.StartsWith($"drivers/{driver:D}/withdrawals/{id:N}/",StringComparison.Ordinal)&&Regex.IsMatch(key.Split('/').Last(),@"\A[0-9a-f]{32}\.(png|jpg|jpeg|webp)\z")&&key.Split('/').Length==5;

    public async Task<AdminWithdrawalDetail> GetAsync(Guid id,Guid actor,CancellationToken ct)
    {
        var row=await db.DriverWithdrawals.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,ct)??throw Missing();
        var driver=await db.DriverProfiles.AsNoTracking().SingleAsync(x=>x.Id==row.DriverId,ct);
        var handler=await HandlerAsync(id,ct);
        var name=handler is null?null:await db.AdminAccounts.Where(x=>x.Id==handler).Select(x=>x.Profile==null?x.Email:x.Profile.FullName).SingleAsync(ct);
        var canProcess=row.Status==DriverWithdrawalStatus.Processing&&handler==actor;
        var saved=canProcess||row.Status==DriverWithdrawalStatus.Completed?await db.DriverBanks.AsNoTracking().SingleOrDefaultAsync(x=>x.DriverId==row.DriverId,ct):null;
        var bank=saved is null?null:new AdminWithdrawalBank(saved.Id,saved.BankCode,saved.BankName,saved.AccountNumber,saved.AccountHolderName,saved.UpdatedAt);
        var qr=!canProcess||saved is null?null:WithdrawalPaymentQr.Build(saved.BankCode,saved.AccountNumber,Money(row.Amount),Memo(id));
        var qrError=!canProcess?null:saved is null?"Chưa có ngân hàng thụ hưởng trong hồ sơ. Vui lòng cập nhật trước khi chuyển tiền.":qr is null?"Ngân hàng hoặc thông tin này chưa hỗ trợ QR. Vui lòng chuyển theo thông tin ngân hàng bên dưới.":null;
        return new(new(row.Id,row.DriverId,driver.FullName??"Tài xế YMo",driver.PhoneNumber,Money(row.Amount),row.Status.ToString(),row.TransferReference,row.Note,row.CreatedAt,row.UpdatedAt,row.CompletedAt),bank,qr,qrError,Memo(id),handler,name,canProcess,ScopedProof(row.DriverId,id,row.TransferImageUrl)?row.TransferImageUrl:null);
    }

    private async Task<(DriverProfile Driver,DriverWithdrawal Request,DriverWallet Wallet)> LockAsync(Guid id,CancellationToken ct)
    {
        var driverId=await db.DriverWithdrawals.AsNoTracking().Where(x=>x.Id==id).Select(x=>(Guid?)x.DriverId).SingleOrDefaultAsync(ct)??throw Missing();
        var driver=await db.DriverProfiles.FromSqlInterpolated($"SELECT * FROM \"DriverProfiles\" WHERE \"Id\"={driverId} FOR UPDATE").SingleAsync(ct);
        var row=await db.DriverWithdrawals.FromSqlInterpolated($"SELECT * FROM \"DriverWithdrawal\" WHERE \"Id\"={id} FOR UPDATE").SingleAsync(ct);
        var wallet=await db.DriverWallets.FromSqlInterpolated($"SELECT * FROM \"DriverWallet\" WHERE \"Id\"={row.WalletId} FOR UPDATE").SingleAsync(ct);
        return(driver,row,wallet);
    }
    private async Task EnsureHoldAsync(DriverWithdrawal row,DriverWallet wallet,CancellationToken ct)
    {
        if(wallet.HeldBalance<row.Amount||!await db.DriverWalletTransactions.AnyAsync(x=>x.WithdrawalId==row.Id&&x.WalletId==wallet.Id&&x.Type==DriverWalletTransactionType.WithdrawalHold&&x.Amount==row.Amount,ct)||await db.DriverWalletTransactions.AnyAsync(x=>x.WithdrawalId==row.Id&&(x.Type==DriverWalletTransactionType.WithdrawalRelease||x.Type==DriverWalletTransactionType.WithdrawalPaid),ct))
            throw new BusinessException("WITHDRAWAL_HOLD_INVALID","Không tìm thấy khoản tiền đang giữ hợp lệ. Vui lòng kiểm tra đối soát.",409);
    }
    private void Audit(Guid actor,DriverWithdrawal row,string action,DriverWithdrawalStatus old,DateTimeOffset now)=>db.AdminAuditLogs.Add(new(){AdminAccountId=actor,Action=action,EntityType=Entity,EntityId=row.Id.ToString(),OldData=JsonSerializer.SerializeToElement(new{status=old.ToString()}),NewData=JsonSerializer.SerializeToElement(new{status=row.Status.ToString(),amount=Money(row.Amount),proofKey=row.TransferImageUrl}),Description=row.Note,CreatedAt=now});
    private DateTimeOffset Now(DriverWithdrawal row,DriverWallet wallet){var now=clock.GetUtcNow();return new[]{now,row.UpdatedAt,wallet.UpdatedAt}.Max();}
    private void Notify(DriverProfile driver,DriverWithdrawal row,string title,string message,DateTimeOffset now)=>db.DriverNotifications.Add(new(){DriverAccountId=driver.AccountId,Type=DriverNotificationType.Withdrawal,WithdrawalId=row.Id,Title=title,Body=message,CreatedAt=now,IdempotencyKey=$"withdrawal:{row.Id:D}:{row.Status}"});

    public async Task<AdminWithdrawalDetail> AcceptAsync(Guid id,Guid actor,CancellationToken ct)
    {
        db.ChangeTracker.Clear();await using var tx=await db.Database.BeginTransactionAsync(ct);var (driver,row,wallet)=await LockAsync(id,ct);var handler=await HandlerAsync(id,ct);
        if(row.Status==DriverWithdrawalStatus.Processing&&handler==actor){await tx.CommitAsync(ct);return await GetAsync(id,actor,ct);}
        if(row.Status!=DriverWithdrawalStatus.Pending&&!(row.Status==DriverWithdrawalStatus.Processing&&handler is null))throw Conflict();
        await EnsureHoldAsync(row,wallet,ct);
        var bank=await db.DriverBanks.AsNoTracking().SingleOrDefaultAsync(x=>x.DriverId==driver.Id,ct);
        if(bank is null||string.IsNullOrWhiteSpace(bank.BankName)||string.IsNullOrWhiteSpace(bank.AccountHolderName)||!Regex.IsMatch(bank.AccountNumber,@"\A[0-9]{1,50}\z"))throw new BusinessException("WITHDRAWAL_BANK_REQUIRED","Vui lòng cập nhật ngân hàng thụ hưởng trong hồ sơ tài xế trước khi xử lý.",409);
        var old=row.Status;row.Status=DriverWithdrawalStatus.Processing;row.UpdatedAt=Now(row,wallet);Audit(actor,row,Accepted,old,row.UpdatedAt);Notify(driver,row,"Yêu cầu rút tiền đang xử lý","YMo đã tiếp nhận xử lý yêu cầu rút tiền của bạn.",row.UpdatedAt);
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return await GetAsync(id,actor,ct);
    }

    public async Task<AdminWithdrawalDetail> RejectAsync(Guid id,Guid actor,RejectAdminWithdrawal input,CancellationToken ct)
    {
        if(!ValidText(input.Reason,1000,true))throw new BusinessException("WITHDRAWAL_REASON_REQUIRED","Vui lòng nhập lý do từ chối, tối đa 1.000 ký tự.",400);
        var reason=input.Reason.Trim();db.ChangeTracker.Clear();await using var tx=await db.Database.BeginTransactionAsync(ct);var(driver,row,wallet)=await LockAsync(id,ct);
        if(row.Status==DriverWithdrawalStatus.Rejected&&row.Note==reason){await tx.CommitAsync(ct);return await GetAsync(id,actor,ct);}
        if(row.Status!=DriverWithdrawalStatus.Pending)throw Conflict();await EnsureHoldAsync(row,wallet,ct);
        if(wallet.Balance+row.Amount>999999999999999999m)throw new BusinessException("WALLET_BALANCE_LIMIT","Số dư vượt giới hạn lưu trữ.",409);
        var now=Now(row,wallet);wallet.Balance+=row.Amount;wallet.HeldBalance-=row.Amount;wallet.UpdatedAt=now;row.Status=DriverWithdrawalStatus.Rejected;row.Note=reason;row.UpdatedAt=now;
        db.DriverWalletTransactions.Add(new(){WalletId=wallet.Id,WithdrawalId=id,Type=DriverWalletTransactionType.WithdrawalRelease,Amount=row.Amount,BalanceAfter=wallet.Balance,HeldBalanceAfter=wallet.HeldBalance,CreatedAt=now,IdempotencyKey=$"withdrawal:{id:D}:release",Description="Hoàn tiền yêu cầu rút bị từ chối."});
        Audit(actor,row,"withdrawal.rejected",DriverWithdrawalStatus.Pending,now);Notify(driver,row,"Yêu cầu rút tiền bị từ chối",reason,now);await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return await GetAsync(id,actor,ct);
    }

    public async Task<AdminWithdrawalDetail> UploadAsync(Guid id,Guid actor,IFormFile file,CancellationToken ct)
    {
        var detail=await GetAsync(id,actor,ct);if(!detail.CanProcess)throw Conflict();
        var extension=Path.GetExtension(file.FileName).ToLowerInvariant();if(extension is not (".jpg" or ".jpeg" or ".png" or ".webp"))throw new BusinessException("PROOF_TYPE_INVALID","Chỉ nhận ảnh JPEG, PNG hoặc WebP.",400);
        if(file.Length>DriverFileKeys.MaxFileBytes)throw new BusinessException("FILE_TOO_LARGE","Ảnh tối đa 10 MB.",413);
        await using var source=file.OpenReadStream();await using var content=await DriverFileKeys.ReadBoundedAsync(source,ct);
        if(!ValidImage(extension,content.GetBuffer().AsSpan(0,(int)content.Length)))throw new BusinessException("PROOF_CONTENT_INVALID","Nội dung ảnh không đúng định dạng.",400);
        var key=$"drivers/{detail.Request.DriverId:D}/withdrawals/{id:N}/{Guid.NewGuid():N}{extension}";await storage.SaveAsync(detail.Request.DriverId,key,content,ct);
        db.ChangeTracker.Clear();await using var tx=await db.Database.BeginTransactionAsync(ct);var(_,row,wallet)=await LockAsync(id,ct);
        if(row.Status!=DriverWithdrawalStatus.Processing||await HandlerAsync(id,ct)!=actor)throw Conflict();
        row.TransferImageUrl=key;row.UpdatedAt=Now(row,wallet);Audit(actor,row,"withdrawal.proof.uploaded",row.Status,row.UpdatedAt);await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return await GetAsync(id,actor,ct);
    }

    private static bool ValidImage(string extension,ReadOnlySpan<byte> bytes)=>extension switch{".jpg" or ".jpeg"=>bytes.StartsWith(new byte[]{255,216,255}),".png"=>bytes.StartsWith(new byte[]{137,80,78,71,13,10,26,10}),_=>bytes.Length>=12&&bytes[..4].SequenceEqual("RIFF"u8)&&bytes.Slice(8,4).SequenceEqual("WEBP"u8)};

    public async Task<DriverStoredFile> ReadProofAsync(Guid id,CancellationToken ct)
    {
        var row=await db.DriverWithdrawals.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,ct)??throw Missing();
        if(!ScopedProof(row.DriverId,id,row.TransferImageUrl))throw new BusinessException("PROOF_NOT_FOUND","Chưa có ảnh chuyển khoản.",404);
        return await storage.OpenReadAsync(row.DriverId,row.TransferImageUrl!,ct);
    }

    public async Task<AdminWithdrawalDetail> CompleteAsync(Guid id,Guid actor,CompleteAdminWithdrawal input,CancellationToken ct)
    {
        var reference=input.TransferReference?.Trim();if(!ValidText(reference??"",150))throw new BusinessException("WITHDRAWAL_REFERENCE_INVALID","Mã giao dịch tối đa 150 ký tự.",400);if(reference=="")reference=null;
        var detail=await GetAsync(id,actor,ct);
        if(detail.Request.Status=="Completed"&&detail.HandledByAdminId==actor&&detail.ProofKey==input.ProofKey&&detail.Request.TransferReference==reference)return detail;
        if(!detail.CanProcess||detail.ProofKey is null||detail.ProofKey!=input.ProofKey)throw Conflict();
        var proof=await ReadProofAsync(id,ct);await proof.Stream.DisposeAsync();
        db.ChangeTracker.Clear();await using var tx=await db.Database.BeginTransactionAsync(ct);var(driver,row,wallet)=await LockAsync(id,ct);
        if(row.Status==DriverWithdrawalStatus.Completed&&row.TransferImageUrl==input.ProofKey&&row.TransferReference==reference&&await HandlerAsync(id,ct)==actor){await tx.CommitAsync(ct);return await GetAsync(id,actor,ct);}
        if(row.Status!=DriverWithdrawalStatus.Processing||await HandlerAsync(id,ct)!=actor||row.TransferImageUrl!=input.ProofKey)throw Conflict();
        var bank=await db.DriverBanks.AsNoTracking().SingleOrDefaultAsync(x=>x.DriverId==row.DriverId,ct);
        if(bank is null||bank.Id!=input.BankId||bank.UpdatedAt!=input.BankUpdatedAt)throw new BusinessException("WITHDRAWAL_BANK_CHANGED","Ngân hàng đã thay đổi. Hãy đối soát giao dịch đã chuyển trước khi xác nhận.",409);
        await EnsureHoldAsync(row,wallet,ct);var now=Now(row,wallet);wallet.HeldBalance-=row.Amount;wallet.UpdatedAt=now;row.Status=DriverWithdrawalStatus.Completed;row.CompletedAt=now;row.UpdatedAt=now;row.TransferReference=reference;
        db.DriverWalletTransactions.Add(new(){WalletId=wallet.Id,WithdrawalId=id,Type=DriverWalletTransactionType.WithdrawalPaid,Amount=row.Amount,BalanceAfter=wallet.Balance,HeldBalanceAfter=wallet.HeldBalance,CreatedAt=now,IdempotencyKey=$"withdrawal:{id:D}:paid",Description="Hoàn tất chuyển tiền yêu cầu rút."});
        Audit(actor,row,"withdrawal.completed",DriverWithdrawalStatus.Processing,now);Notify(driver,row,"Rút tiền thành công",$"YMo đã xác nhận chuyển {Money(row.Amount)} đ theo yêu cầu rút tiền của bạn.",now);await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return await GetAsync(id,actor,ct);
    }
}
