using System.Globalization;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Helpers;

namespace YMo_BE.Services;

public sealed class PlatformFeeService(AppDbContext db,TimeProvider clock)
{
    public const decimal LegacyRatePercent = 25m;
    private const long LockKey = 772031031;
    private static BusinessException Unavailable()=>new("PLATFORM_FEE_UNAVAILABLE","Chưa có cấu hình phí nền tảng. Vui lòng cập nhật cơ sở dữ liệu.",503);

    public async Task<PlatformFeeSettingsView> GetAsync(CancellationToken ct)
    {
        var history=await db.PlatformFeePolicies.AsNoTracking().OrderByDescending(x=>x.Id).Take(20)
            .Select(x=>new PlatformFeePolicyView(x.Id.ToString(),x.RatePercent,x.Note,x.CreatedByAdminId,
                x.CreatedByAdmin==null?"Khởi tạo hệ thống":x.CreatedByAdmin.Profile==null?x.CreatedByAdmin.Email:x.CreatedByAdmin.Profile.FullName,x.CreatedAt)).ToListAsync(ct);
        return new(history.FirstOrDefault()??throw Unavailable(),history);
    }

    public async Task<PlatformFeeSettingsView> ChangeAsync(Guid actor,ChangePlatformFeeInput input,CancellationToken ct)
    {
        if(!long.TryParse(input.ExpectedVersion,NumberStyles.None,CultureInfo.InvariantCulture,out var version)||version<1||input.RatePercent is <0 or >100||decimal.Round(input.RatePercent,2)!=input.RatePercent||
            input.Note is null||input.Note.Length>500||input.Note.Any(c=>(char.IsControl(c)&&c is not ('\r' or '\n'))||char.GetUnicodeCategory(c)==UnicodeCategory.Format))
            throw new BusinessException("PLATFORM_FEE_INVALID","Nhập tỷ lệ từ 0–100%, tối đa hai chữ số thập phân; ghi chú tối đa 500 ký tự.",400);
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({LockKey})",ct);
        var current=await db.PlatformFeePolicies.AsNoTracking().OrderByDescending(x=>x.Id).FirstOrDefaultAsync(ct)??throw Unavailable();
        if(current.Id!=version)throw new BusinessException("PLATFORM_FEE_CONFLICT","Cấu hình đã được thay đổi. Vui lòng tải lại trước khi lưu.",409);
        db.PlatformFeePolicies.Add(new(){RatePercent=input.RatePercent,Note=input.Note.Trim(),CreatedByAdminId=actor,CreatedAt=clock.GetUtcNow()});
        await db.SaveChangesAsync(ct);var result=await GetAsync(ct);await tx.CommitAsync(ct);return result;
    }

    public static async Task SnapshotAsync(AppDbContext db,TripFare fare,CancellationToken ct)
    {
        if(db.Database.CurrentTransaction is null)throw new InvalidOperationException("Capture platform fee inside the booking transaction.");
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock_shared({LockKey})",ct);
        var policy=await db.PlatformFeePolicies.AsNoTracking().OrderByDescending(x=>x.Id).FirstOrDefaultAsync(ct)??throw Unavailable();
        fare.CommissionRate=policy.RatePercent;fare.PlatformFeePolicyId=policy.Id;
    }
}
