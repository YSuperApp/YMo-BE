using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Enums;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

public sealed class AdminDriverDetailsService(AppDbContext db,IDriverRepository drivers,TimeProvider clock)
{
    private async Task<DriverProfile> Profile(Guid id,CancellationToken ct)=>await db.DriverProfiles.AsNoTracking().SingleOrDefaultAsync(p=>p.Id==id,ct)
        ??throw new BusinessException("DRIVER_NOT_FOUND","Không tìm thấy tài xế.",404);
    public async Task<AdminDriverSummary> SummaryAsync(Guid id,CancellationToken ct)
    {
        var profile=await Profile(id,ct);var trips=db.TripAssignments.AsNoTracking().Where(a=>a.DriverId==id);
        var counts=await trips.GroupBy(a=>a.DriverId).Select(group=>new{Total=group.Count(),Completed=group.Count(a=>a.Status==TripAssignmentStatus.Completed),Cancelled=group.Count(a=>a.Status==TripAssignmentStatus.Cancelled)}).SingleOrDefaultAsync(ct);
        var seconds=await db.DriverSessions.Where(s=>s.DriverId==id&&s.EndedAt!=null).SumAsync(s=>(long?)s.TotalOnlineSeconds,ct)??0;
        var started=await db.DriverSessions.Where(s=>s.DriverId==id&&s.EndedAt==null).Select(s=>(DateTimeOffset?)s.StartedAt).SingleOrDefaultAsync(ct);
        if(started.HasValue)seconds+=Math.Max(0,(long)(clock.GetUtcNow()-started.Value).TotalSeconds);
        var joined=await db.AdminAuditLogs.Where(a=>a.EntityType=="DriverProfile"&&a.EntityId==id.ToString()&&a.Action=="driver.office.activate").Select(a=>(DateTimeOffset?)a.CreatedAt).MinAsync(ct);
        var lastLogin=await db.DriverAccounts.Where(a=>a.Id==profile.AccountId).Select(a=>a.LastLoginAt).SingleAsync(ct);
        var wallet=await db.DriverWallets.AsNoTracking().SingleOrDefaultAsync(w=>w.DriverId==id,ct);var bank=await db.DriverBanks.AsNoTracking().SingleOrDefaultAsync(b=>b.DriverId==id,ct);
        var ended=(counts?.Completed??0)+(counts?.Cancelled??0);
        return new(joined,lastLogin,counts?.Total??0,counts?.Completed??0,counts?.Cancelled??0,seconds,ended==0?null:decimal.Round(100m*(counts?.Completed??0)/ended,1),
            profile.RatingCount==0?null:profile.AverageRating,profile.RatingCount,wallet?.Balance,wallet?.HeldBalance,bank?.BankName,bank==null?null:bank.AccountNumber[^Math.Min(4,bank.AccountNumber.Length)..]);
    }
    public async Task<PageResult<AdminDriverActivity>> ActivityAsync(Guid id,int page,int pageSize,bool notesOnly,CancellationToken ct)
    {
        if(page is <1 or >10000||pageSize is <1 or >50)throw new BusinessException("PAGE_INVALID","Phân trang không hợp lệ.",400);
        await Profile(id,ct);var query=db.AdminAuditLogs.AsNoTracking().Where(a=>a.EntityType=="DriverProfile"&&a.EntityId==id.ToString());
        if(notesOnly)query=query.Where(a=>a.Action=="driver.note.add");
        var count=await query.CountAsync(ct);var rows=await query.OrderByDescending(a=>a.CreatedAt).ThenByDescending(a=>a.Id).Skip((page-1)*pageSize).Take(pageSize)
            .Select(a=>new{a.Id,a.Action,a.Description,a.CreatedAt,a.NewData,Actor=a.Account.Profile==null?"Nhân viên quản trị":a.Account.Profile.FullName}).ToListAsync(ct);
        return new(rows.Select(a=>new AdminDriverActivity(a.Id,a.Action,a.Actor,a.Description,a.CreatedAt,
            a.NewData is{} data&&data.ValueKind==System.Text.Json.JsonValueKind.Object&&data.TryGetProperty("status",out var status)&&status.TryGetInt32(out var number)?number:null)).ToArray(),page,pageSize,count);
    }
    public async Task AddNoteAsync(Guid actor,Guid id,AdminDriverNoteInput input,CancellationToken ct)
    {
        var content=input.Content.Trim();if(content.Length is <1 or >2000)throw new BusinessException("NOTE_INVALID","Ghi chú cần từ 1 đến 2.000 ký tự.",400);
        await drivers.WithDriverLockAsync(id,d=>{db.AdminAuditLogs.Add(Audit(actor,id,"driver.note.add",content));return Task.FromResult(true);},ct);
    }
    public async Task UpdateAsync(Guid actor,Guid id,AdminDriverUpdateInput input,CancellationToken ct)
    {
        var name=input.FullName.Trim();var area=input.OperatingArea.Trim();
        if(name.Length is <2 or >150||area.Length is <1 or >255||input.DateOfBirth==null||input.DateOfBirth>=DriverTime.LocalDate(clock.GetUtcNow())||!Enum.IsDefined(input.Gender))throw new BusinessException("PROFILE_INPUT_INVALID","Kiểm tra họ tên, ngày sinh, giới tính và khu vực hoạt động.",400);
        await drivers.WithDriverLockAsync(id,d=>{
            if(d.Profile.Status is not(DriverStatus.Active or DriverStatus.Suspended or DriverStatus.Locked))throw new BusinessException("OFFICE_DRAFT_REQUIRED","Hoàn thiện hồ sơ nháp tại mục Tạo mới tài xế.",409);
            if(d.Documents?.IdentityCard is{} identity&&(!string.Equals(identity.FullName?.Trim(),name,StringComparison.OrdinalIgnoreCase)||identity.DateOfBirth!=input.DateOfBirth))throw new BusinessException("IDENTITY_MISMATCH","Họ tên và ngày sinh phải khớp căn cước đã lưu.",409);
            if(input.PhoneNumber is not null)d.Profile.PhoneNumber=DriverPhoneNumber.Normalize(input.PhoneNumber);
            d.Profile.FullName=name;d.Profile.DateOfBirth=input.DateOfBirth;d.Profile.Gender=input.Gender;d.Profile.OperatingArea=area;
            db.AdminAuditLogs.Add(Audit(actor,id,"driver.profile.update","Cập nhật thông tin hồ sơ tài xế."));return Task.FromResult(true);
        },ct);
    }
    private AdminAuditLog Audit(Guid actor,Guid id,string action,string description)=>new(){AdminAccountId=actor,EntityType="DriverProfile",EntityId=id.ToString(),Action=action,Description=description,CreatedAt=clock.GetUtcNow()};
}
