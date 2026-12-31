using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Enums;
using YMo_BE.Helpers;

namespace YMo_BE.Services;

public sealed class AdminServiceRequestService(AppDbContext db,TimeProvider clock)
{
    private const string Entity="ServiceRequest";
    private static BusinessException Missing()=>new("SERVICE_REQUEST_NOT_FOUND","Không tìm thấy yêu cầu.",404);
    private static BusinessException Conflict()=>new("SERVICE_REQUEST_CONFLICT","Yêu cầu đã thay đổi hoặc do nhân viên khác phụ trách. Vui lòng tải lại.",409);
    private static long Version(string value)=>long.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out var version)&&version>0?version:throw ServiceRequestRules.Invalid();
    public static string Permission(string type){ServiceRequestRules.ValidateType(type);return type=="complaint"?AdminPermissionCodes.ComplaintsManage:AdminPermissionCodes.SupportManage;}
    private IQueryable<ServiceRequest> Read()=>db.ServiceRequests.AsNoTracking().Include(x=>x.Driver).Include(x=>x.Trip).Include(x=>x.AssignedAdmin).ThenInclude(x=>x!.Profile);
    private async Task<List<ServiceRequestRow>> MapAsync(List<ServiceRequest> rows,CancellationToken ct)
    {
        var issuers=rows.Where(x=>x.CustomerIssuer!=null).Select(x=>x.CustomerIssuer!).Distinct().ToArray();
        var subjects=rows.Where(x=>x.CustomerSubject!=null).Select(x=>x.CustomerSubject!).Distinct().ToArray();
        var names=await db.Set<CustomerProfile>().AsNoTracking().Where(x=>issuers.Contains(x.Issuer)&&subjects.Contains(x.Subject)).ToDictionaryAsync(x=>new ValueTuple<string,string>(x.Issuer,x.Subject),x=>x.DisplayName,ct);
        return rows.Select(x=>new ServiceRequestRow(x.Id,x.RequestType,x.SenderType,x.SenderType=="driver"?x.Driver?.FullName??"Tài xế":names.GetValueOrDefault((x.CustomerIssuer!,x.CustomerSubject!))??"Người dùng",x.TripId,x.Trip?.TripCode,x.Topic,x.Status,x.AssignedAdminId,x.AssignedAdmin?.Profile?.FullName??x.AssignedAdmin?.Email,x.Version.ToString(CultureInfo.InvariantCulture),x.CreatedAt,x.UpdatedAt,x.ResolvedAt)).ToList();
    }
    public async Task<ServiceRequestPage> ListAsync(string type,ServiceRequestQuery input,CancellationToken ct)
    {
        ServiceRequestRules.ValidateType(type);
        if(input.Page is <1 or >1000000||input.PageSize is <1 or >50||(input.Search?.Length??0)>100||
           !string.IsNullOrEmpty(input.Status)&&input.Status is not ("pending" or "processing" or "resolved" or "rejected")||
           !string.IsNullOrEmpty(input.SenderType)&&input.SenderType is not ("customer" or "driver"))throw ServiceRequestRules.Invalid();
        var query=Read().Where(x=>x.RequestType==type);
        if(!string.IsNullOrEmpty(input.SenderType))query=query.Where(x=>x.SenderType==input.SenderType);
        var search=input.Search?.Trim().ToLowerInvariant();
        if(!string.IsNullOrEmpty(search))query=query.Where(x=>x.Id.ToString().Contains(search)||x.Topic.ToLower().Contains(search)||(x.Trip!=null&&x.Trip.TripCode.ToLower().Contains(search))||(x.Driver!=null&&x.Driver.FullName!=null&&x.Driver.FullName.ToLower().Contains(search))||db.Set<CustomerProfile>().Any(p=>p.Issuer==x.CustomerIssuer&&p.Subject==x.CustomerSubject&&p.DisplayName.ToLower().Contains(search)));
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        var counts=await query.GroupBy(x=>x.Status).Select(g=>new{Status=g.Key,Count=g.Count()}).ToDictionaryAsync(x=>x.Status,x=>x.Count,ct);
        var total=string.IsNullOrEmpty(input.Status)?counts.Values.Sum():counts.GetValueOrDefault(input.Status);
        if(!string.IsNullOrEmpty(input.Status))query=query.Where(x=>x.Status==input.Status);
        var rows=await query.OrderByDescending(x=>x.CreatedAt).ThenByDescending(x=>x.Id).Skip((input.Page-1)*input.PageSize).Take(input.PageSize).ToListAsync(ct);
        var result=new ServiceRequestPage(await MapAsync(rows,ct),input.Page,input.PageSize,total,counts.GetValueOrDefault("pending"),counts.GetValueOrDefault("processing"),counts.GetValueOrDefault("resolved"),counts.GetValueOrDefault("rejected"));
        await tx.CommitAsync(ct);return result;
    }
    public async Task<ServiceRequestDetail> GetAsync(string type,Guid id,CancellationToken ct)
    {
        ServiceRequestRules.ValidateType(type);
        var row=await Read().SingleOrDefaultAsync(x=>x.Id==id&&x.RequestType==type,ct)??throw Missing();
        var audit=await db.AdminAuditLogs.AsNoTracking().Where(x=>x.EntityType==Entity&&x.EntityId==id.ToString()).OrderByDescending(x=>x.CreatedAt).ThenByDescending(x=>x.Id).Take(50)
            .Select(x=>new ServiceRequestHistory(x.Action,x.Account.Profile.FullName,x.Description,x.CreatedAt)).ToListAsync(ct);
        return new((await MapAsync([row],ct))[0],row.Content,row.Attachments.Clone(),row.Resolution,audit);
    }
    public async Task<List<ServiceRequestAssignee>> AssigneesAsync(string type,CancellationToken ct)
    {
        var permission=Permission(type);
        var candidates=await db.AdminAccounts.AsNoTracking().Include(x=>x.Profile).Include(x=>x.Role).ThenInclude(x=>x!.Department).Where(x=>x.Status==AdminAccountStatus.Active).ToListAsync(ct);
        return candidates.Where(x=>x.Profile!=null&&(x.IsSuperAdmin&&x.RoleId==null||!x.IsSuperAdmin&&x.Role is {IsActive:true,Department.IsActive:true}&&x.Role.Permissions.Contains(permission))).Select(x=>new ServiceRequestAssignee(x.Id,x.Profile.FullName)).OrderBy(x=>x.Name).ToList();
    }
    public async Task<string> AttachmentKeyAsync(string type,Guid id,int index,CancellationToken ct)
    {
        ServiceRequestRules.ValidateType(type);
        var files=await db.ServiceRequests.AsNoTracking().Where(x=>x.Id==id&&x.RequestType==type).Select(x=>x.Attachments).SingleOrDefaultAsync(ct);
        if(files.ValueKind!=JsonValueKind.Array||index<0||index>=files.GetArrayLength()||files[index].ValueKind!=JsonValueKind.Object||!files[index].TryGetProperty("storageKey",out var key)||key.ValueKind!=JsonValueKind.String)throw Missing();
        ServiceRequestFiles.ContentType(id,key.GetString()!);return key.GetString()!;
    }
    private async Task<ServiceRequest> LockAsync(string type,Guid id,CancellationToken ct)=>await db.ServiceRequests.FromSqlInterpolated($"""SELECT * FROM "ServiceRequests" WHERE "Id"={id} AND "RequestType"={type} FOR UPDATE""").SingleOrDefaultAsync(ct)??throw Missing();
    private void Audit(ServiceRequest row,Guid actor,string action,object old,DateTimeOffset now)=>db.AdminAuditLogs.Add(new(){AdminAccountId=actor,Action=action,EntityType=Entity,EntityId=row.Id.ToString(),OldData=JsonSerializer.SerializeToElement(old),NewData=JsonSerializer.SerializeToElement(new{row.Status,row.AssignedAdminId,row.Version}),Description=row.Resolution,CreatedAt=now});
    public async Task<ServiceRequestDetail> ClaimAsync(string type,Guid id,Guid actor,ClaimServiceRequest input,CancellationToken ct)
    {
        ServiceRequestRules.ValidateType(type);var version=Version(input.ExpectedVersion);
        db.ChangeTracker.Clear();await using var tx=await db.Database.BeginTransactionAsync(ct);var row=await LockAsync(type,id,ct);
        if(row.Version!=version||row.Status!="pending"||row.AssignedAdminId!=null)throw Conflict();
        var now=new[]{clock.GetUtcNow(),row.UpdatedAt}.Max();var old=new{row.Status,row.AssignedAdminId,row.Version};
        row.Status="processing";row.AssignedAdminId=actor;row.UpdatedAt=now;row.Version++;Audit(row,actor,"service-request.claimed",old,now);
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return await GetAsync(type,id,ct);
    }
    public async Task<ServiceRequestDetail> UpdateAsync(string type,Guid id,Guid actor,UpdateServiceRequest input,CancellationToken ct)
    {
        ServiceRequestRules.ValidateType(type);var version=Version(input.ExpectedVersion);
        if(input.Status is not ("processing" or "resolved" or "rejected")||!ServiceRequestRules.ValidText(input.Resolution,2000,input.Status!="processing")||input.AssignedAdminId==Guid.Empty)throw ServiceRequestRules.Invalid();
        if(!(await AssigneesAsync(type,ct)).Any(x=>x.Id==input.AssignedAdminId))throw new BusinessException("SERVICE_REQUEST_ASSIGNEE_INVALID","Nhân viên được phân công chưa có quyền xử lý yêu cầu này.",400);
        db.ChangeTracker.Clear();await using var tx=await db.Database.BeginTransactionAsync(ct);var row=await LockAsync(type,id,ct);
        if(row.Version!=version||row.Status!="processing"||row.AssignedAdminId!=actor)throw Conflict();
        if(input.Status!="processing"&&input.AssignedAdminId!=actor)throw ServiceRequestRules.Invalid();
        var old=new{row.Status,row.AssignedAdminId,row.Version};var now=new[]{clock.GetUtcNow(),row.UpdatedAt}.Max();
        row.Status=input.Status;row.Resolution=input.Resolution.Trim();row.AssignedAdminId=input.AssignedAdminId;row.UpdatedAt=now;row.Version++;row.ResolvedAt=input.Status=="processing"?null:now;
        Audit(row,actor,input.AssignedAdminId!=actor?"service-request.reassigned":$"service-request.{input.Status}",old,now);
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return await GetAsync(type,id,ct);
    }
}
