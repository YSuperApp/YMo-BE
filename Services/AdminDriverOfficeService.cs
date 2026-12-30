using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using YMo_BE.Data;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Enums;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

public sealed partial class AdminDriverOfficeService(AppDbContext db,IDriverRepository drivers,DriverEligibilityPolicy eligibility,
    IDriverFileStorage files,IOptions<DriverSessionOptions> options,TimeProvider clock)
{
    public async Task<AdminDriverListPage> ListAsync(string? search,DriverStatus? status,VehicleType? vehicleType,int page,int pageSize,CancellationToken ct,bool officeDraftsOnly=false,string? operatingArea=null)
    {
        if(page is <1 or >10000||pageSize is <1 or >50||search?.Length>150||operatingArea?.Length>255||status.HasValue&&!Enum.IsDefined(status.Value)||vehicleType.HasValue&&!Enum.IsDefined(vehicleType.Value))throw Invalid("Bộ lọc tài xế không hợp lệ.");
        var query=db.DriverProfiles.AsNoTracking();var term=search?.Trim().ToLowerInvariant();
        if(officeDraftsOnly)query=query.Where(p=>(p.Status==DriverStatus.Draft||p.Status==DriverStatus.Pending||p.Status==DriverStatus.RequiresUpdate||p.Status==DriverStatus.Rejected)&&db.AdminAuditLogs.Any(a=>a.EntityType=="DriverProfile"&&a.EntityId==p.Id.ToString()&&a.Action=="driver.office.create"));
        else query=query.Where(p=>p.Status==DriverStatus.Active||p.Status==DriverStatus.Suspended||p.Status==DriverStatus.Locked);
        if(!string.IsNullOrEmpty(term))query=query.Where(p=>p.Account.Username.Contains(term)||p.FullName!=null&&p.FullName.ToLower().Contains(term)||p.Vehicle!=null&&p.Vehicle.LicensePlate!=null&&p.Vehicle.LicensePlate.ToLower().Contains(term));
        if(status.HasValue)query=query.Where(p=>p.Status==status);
        if(vehicleType.HasValue)query=query.Where(p=>p.Vehicle!=null&&p.Vehicle.VehicleType==vehicleType);
        var area=operatingArea?.Trim();if(!string.IsNullOrEmpty(area))query=query.Where(p=>p.OperatingArea==area);
        var count=await query.CountAsync(ct);
        var items=await query.OrderBy(p=>p.Account.Username).ThenBy(p=>p.Id).Skip((page-1)*pageSize).Take(pageSize)
            .Select(p=>new AdminDriverListItem(p.Id,p.Account.Username,p.FullName,p.Status,p.IsOnline,p.OperatingArea,p.Vehicle==null?null:p.Vehicle.VehicleType,p.Vehicle==null?null:p.Vehicle.LicensePlate,p.Account.LastLoginAt,
                p.AvatarUrl,p.Vehicle==null?null:p.Vehicle.SeatCount,null,null)).ToListAsync(ct);
        if(items.Count>0){
            var ids=items.Select(item=>item.Id.ToString()).ToArray();
            var joined=await db.AdminAuditLogs.AsNoTracking().Where(a=>a.EntityType=="DriverProfile"&&a.Action=="driver.office.activate"&&ids.Contains(a.EntityId!))
                .GroupBy(a=>a.EntityId!).Select(group=>new{Id=group.Key,At=group.Min(a=>a.CreatedAt)}).ToDictionaryAsync(item=>item.Id,item=>item.At,ct);
            items=items.Select(item=>item with{JoinedAt=joined.TryGetValue(item.Id.ToString(),out var at)?at:null}).ToList();
            if(officeDraftsOnly){
                var updated=await db.AdminAuditLogs.AsNoTracking().Where(a=>a.EntityType=="DriverProfile"&&ids.Contains(a.EntityId!)&&(a.Action=="driver.office.create"||a.Action=="driver.office.save"))
                    .GroupBy(a=>a.EntityId!).Select(group=>new{Id=group.Key,At=group.Max(a=>a.CreatedAt)}).ToDictionaryAsync(item=>item.Id,item=>item.At,ct);
                items=items.Select(item=>item with{UpdatedAt=updated.TryGetValue(item.Id.ToString(),out var at)?at:null}).ToList();
            }
        }
        return new(items,page,pageSize,count);
    }
    public async Task<IReadOnlyList<string>> OperatingAreasAsync(CancellationToken ct)=>await db.DriverProfiles.AsNoTracking()
        .Where(p=>(p.Status==DriverStatus.Active||p.Status==DriverStatus.Suspended||p.Status==DriverStatus.Locked)&&p.OperatingArea!=null&&p.OperatingArea!="")
        .Select(p=>p.OperatingArea!).Distinct().OrderBy(area=>area).Take(200).ToListAsync(ct);
    public async Task<IReadOnlyList<string>> DraftOperatingAreasAsync(CancellationToken ct)=>await db.DriverProfiles.AsNoTracking()
        .Where(p=>p.OperatingArea!=null&&p.OperatingArea!=""&&(p.Status==DriverStatus.Draft||p.Status==DriverStatus.Pending||p.Status==DriverStatus.RequiresUpdate||p.Status==DriverStatus.Rejected)
            &&db.AdminAuditLogs.Any(a=>a.EntityType=="DriverProfile"&&a.EntityId==p.Id.ToString()&&a.Action=="driver.office.create"))
        .Select(p=>p.OperatingArea!).Distinct().OrderBy(area=>area).Take(200).ToListAsync(ct);
    public async Task<AdminDriverOfficeDetail> DetailAsync(Guid id,CancellationToken ct,bool includeBank=false)
    {
        var d=await drivers.ReadAsync(id,ct)??throw Missing();
        var username=await db.DriverAccounts.AsNoTracking().Where(a=>a.Id==d.Profile.AccountId).Select(a=>a.Username).SingleAsync(ct);
        var office=await IsOffice(id,ct);
        var bank=includeBank&&office?await db.DriverBanks.AsNoTracking().SingleOrDefaultAsync(b=>b.DriverId==id,ct):null;
        return new(username,Map(d),office,office&&Editable(d),options.Value.ContractVersion,eligibility.ForSubmission(d,clock.GetUtcNow()),
            bank==null?null:new(bank.Id,bank.BankCode,bank.BankName,bank.AccountNumber,bank.AccountHolderName,bank.CreatedAt,bank.UpdatedAt));
    }
    public async Task<AdminDriverOfficeDetail> CreateAsync(Guid actor,AdminCreateDriverInput input,CancellationToken ct)
    {
        var email=input.Username.Trim().ToLowerInvariant();var name=input.FullName.Trim();
        if(actor==Guid.Empty||email.Length>100||!new EmailAddressAttribute().IsValid(email)||name.Length is <2 or >150||input.Password.Length<12||Encoding.UTF8.GetByteCount(input.Password)>72)throw Invalid("Kiểm tra email, họ tên và mật khẩu (từ 12 ký tự, tối đa 72 byte UTF-8).");
        if(await db.DriverAccounts.AnyAsync(a=>a.Username==email,ct))throw Duplicate();
        var account=new DriverAccount{Username=email,PasswordHash=BCrypt.Net.BCrypt.HashPassword(input.Password,12)};
        var profile=new DriverProfile{AccountId=account.Id,Account=account,FullName=name,Status=DriverStatus.Draft,IsOnline=false};account.Profile=profile;
        db.DriverAccounts.Add(account);db.DriverWallets.Add(new(){DriverId=profile.Id});db.DriverTripPreferences.Add(new(){DriverId=profile.Id});
        Audit(actor,profile.Id,"driver.office.create",DriverStatus.Draft);
        try{await db.SaveChangesAsync(ct);}catch(DbUpdateException e) when(e.InnerException is PostgresException{SqlState:"23505"}){db.ChangeTracker.Clear();throw Duplicate();}
        return await DetailAsync(profile.Id,ct);
    }
    public async Task<AdminDriverOfficeDetail> SaveAsync(Guid actor,Guid id,AdminOfficeDriverInput input,CancellationToken ct)
    {
        await RequireOffice(id,ct);
        await drivers.WithDriverLockAsync(id,async d=>{
            if(!Editable(d))throw NotEditable();
            if(input.Bank is{} bank){
                var code=bank.BankCode?.Trim();var number=bank.AccountNumber?.Trim();var holder=bank.AccountHolderName?.Trim();
                var selected=DriverBankCatalog.Banks.SingleOrDefault(b=>b.Code==code);
                if(selected==null||string.IsNullOrEmpty(number)||number.Length>50||number.Any(c=>c is <'0' or >'9')||string.IsNullOrEmpty(holder)||holder.Length>150||holder.Any(char.IsControl))
                    throw Invalid("Chọn ngân hàng, nhập số tài khoản hợp lệ (tối đa 50 chữ số) và tên chủ tài khoản (tối đa 150 ký tự).");
                var record=await db.DriverBanks.SingleOrDefaultAsync(b=>b.DriverId==id,ct);
                if(record==null){record=new DriverBank{DriverId=id,CreatedAt=clock.GetUtcNow()};db.DriverBanks.Add(record);}
                record.BankCode=selected.Code;record.BankName=selected.Name;record.AccountNumber=number;record.AccountHolderName=holder;record.UpdatedAt=clock.GetUtcNow();
            }
            Apply(d,input);
            Audit(actor,id,"driver.office.save",d.Profile.Status);
            return true;
        },ct);
        return await DetailAsync(id,ct,includeBank:true);
    }
    public async Task<AdminDriverOfficeDetail> ActivateAsync(Guid actor,Guid id,AdminActivateOfficeDriverInput input,CancellationToken ct)
    {
        if(!input.OriginalsChecked||!input.SignedContractChecked)throw new BusinessException("OFFICE_CONFIRMATION_REQUIRED","Cần xác nhận đã đối chiếu giấy tờ gốc và hợp đồng ký tại trụ sở.",409);
        await RequireOffice(id,ct);
        await drivers.WithDriverLockAsync(id,async d=>{
            if(d.Profile.Status==DriverStatus.Active&&await db.AdminAuditLogs.AnyAsync(a=>a.EntityType=="DriverProfile"&&a.EntityId==id.ToString()&&a.Action=="driver.office.activate",ct))return true;
            if(!Editable(d))throw NotEditable();
            RequireNoIssues(eligibility.ForSubmission(d,clock.GetUtcNow()));
            if(string.IsNullOrWhiteSpace(d.Documents!.Contract!.Content))throw new BusinessException("OFFICE_CONTRACT_CONTENT_REQUIRED","Cần lưu nội dung hợp đồng đã soạn trước khi kích hoạt.",409);
            foreach(var key in References(d).Where(k=>k!=null).Distinct()){
                PrivateDocumentReferences.ValidateOptional(id,key);
                try{var file=await files.OpenReadAsync(id,key!,ct);await file.Stream.DisposeAsync();}
                catch(FileNotFoundException){throw new BusinessException("OFFICE_FILE_MISSING","Có file hồ sơ chưa được tải lên. Vui lòng kiểm tra lại.",409);}
            }
            var docs=d.Documents!;docs.IdentityCard!.Status=DocumentStatus.Approved;docs.DrivingLicense!.Status=DocumentStatus.Approved;
            docs.VehicleRegistration!.Status=DocumentStatus.Approved;
            if(docs.VehicleInspection!=null)docs.VehicleInspection.Status=DocumentStatus.Approved;
            d.Vehicle!.Status=VehicleStatus.Approved;d.Vehicle.UpdatedAt=docs.UpdatedAt=clock.GetUtcNow();
            RequireNoIssues(eligibility.ForActivation(d,clock.GetUtcNow()));
            d.Profile.Status=DriverStatus.Active;d.Profile.IsOnline=false;
            Audit(actor,id,"driver.office.activate",DriverStatus.Active);return true;
        },ct);
        return await DetailAsync(id,ct,includeBank:true);
    }
    public async Task EnsureUploadAsync(Guid id,CancellationToken ct){await RequireOffice(id,ct);var d=await drivers.ReadAsync(id,ct)??throw Missing();if(!Editable(d))throw NotEditable();}
    public async Task<AdminDriverOfficeDetail> OfficeDetailAsync(Guid id,CancellationToken ct){await RequireOffice(id,ct);return await DetailAsync(id,ct,includeBank:true);}
    private Task<bool> IsOffice(Guid id,CancellationToken ct)=>db.AdminAuditLogs.AnyAsync(a=>a.EntityType=="DriverProfile"&&a.EntityId==id.ToString()&&a.Action=="driver.office.create",ct);
    private async Task RequireOffice(Guid id,CancellationToken ct){if(!await IsOffice(id,ct))throw new BusinessException("OFFICE_REGISTRATION_REQUIRED","Hồ sơ này không được tạo qua đăng ký trực tiếp tại trụ sở.",409);}
    private static bool Editable(DriverAggregate d)=>d.OpenSession==null&&d.Profile.Status is DriverStatus.Draft or DriverStatus.Pending or DriverStatus.RequiresUpdate or DriverStatus.Rejected;
    private void Audit(Guid actor,Guid driver,string action,DriverStatus status)=>db.AdminAuditLogs.Add(new(){AdminAccountId=actor,Action=action,EntityType="DriverProfile",EntityId=driver.ToString(),NewData=JsonSerializer.SerializeToElement(new{status=(int)status}),CreatedAt=clock.GetUtcNow()});
    private static void RequireNoIssues(IReadOnlyList<BusinessIssue> issues){if(issues.Count>0)throw new BusinessException(issues[0].Code,issues[0].Message,409);}
    private static BusinessException Invalid(string message)=>new("OFFICE_DRIVER_INPUT_INVALID",message,400);
    private static BusinessException Duplicate()=>new("USERNAME_UNAVAILABLE","Email này đã được đăng ký.",409);
    private static BusinessException Missing()=>new("DRIVER_NOT_FOUND","Không tìm thấy tài xế.",404);
    private static BusinessException NotEditable()=>new("PROFILE_NOT_EDITABLE","Chỉ được sửa hồ sơ nháp hoặc hồ sơ cần bổ sung khi không có phiên hoạt động.",409);
    private static DriverOnboardingResponse Map(DriverAggregate d)=>new(
        new(d.Profile.Id,d.Profile.FullName,d.Profile.AvatarUrl,d.Profile.DateOfBirth,d.Profile.Gender,d.Profile.OperatingArea,d.Profile.Status,d.Profile.IsOnline,d.Profile.AverageRating,d.Profile.RatingCount),
        d.Vehicle is not{} v?null:new(v.Id,v.VehicleType,v.Brand,v.Color,v.LicensePlate,v.SeatCount,v.Status),
        new(d.Documents?.IdentityCard,d.Documents?.DrivingLicense,d.Documents?.Contract,d.Documents?.VehicleRegistration,d.Documents?.VehicleInspection));
    private static IEnumerable<string?> References(DriverAggregate d)=>[d.Profile.AvatarUrl,d.Documents?.IdentityCard?.FrontImageUrl,d.Documents?.IdentityCard?.BackImageUrl,
        d.Documents?.DrivingLicense?.FrontImageUrl,d.Documents?.DrivingLicense?.BackImageUrl,d.Documents?.VehicleRegistration?.FrontImageUrl,d.Documents?.VehicleRegistration?.BackImageUrl,d.Documents?.VehicleInspection?.DocumentUrl,d.Documents?.Contract?.FileUrl];
}
