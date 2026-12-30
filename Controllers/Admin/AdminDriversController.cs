using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using YMo_BE.DTOs;
using YMo_BE.Enums;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Admin;

[ApiController,Route("api/admin/drivers"),Authorize(Policy=AdminAuthentication.SessionPolicy),EnableCors(AdminAuthentication.CorsPolicy)]
public sealed class AdminDriversController(AdminDriverOfficeService office,DriverFileUploadService uploads,IDriverFileStorage storage,AdminDriverDetailsService details,DriverTripHistoryService tripHistory):ControllerBase
{
    private Guid Actor=>Guid.TryParse(User.FindFirstValue("admin_id"),out var id)&&id!=Guid.Empty?id:throw new BusinessException("ADMIN_REQUIRED","Vui lòng đăng nhập quản trị.",401);
    [HttpGet("banks"),Authorize(Policy=AdminPermissionCodes.DriversOfficeRegister)] public IReadOnlyList<DriverBankOption> Banks()=>DriverBankCatalog.Banks;
    [HttpGet("{id:guid}/summary"),Authorize(Policy=AdminPermissionCodes.DriversView)]public Task<AdminDriverSummary> Summary(Guid id,CancellationToken ct)=>details.SummaryAsync(id,ct);
    [HttpGet("{id:guid}/activity"),Authorize(Policy=AdminPermissionCodes.DriversView)]public Task<PageResult<AdminDriverActivity>> Activity(Guid id,[FromQuery]int page=1,[FromQuery]int pageSize=20,[FromQuery]bool notesOnly=false,CancellationToken ct=default)=>details.ActivityAsync(id,page,pageSize,notesOnly,ct);
    [HttpGet("{id:guid}/trips"),Authorize(Policy=AdminPermissionCodes.DriversView)]public async Task<DriverTripHistoryResponse> Trips(Guid id,[FromQuery]DriverTripHistoryInput input,CancellationToken ct){await office.DetailAsync(id,ct);return await tripHistory.ReadAsync(id,input,ct);}
    [HttpPost("{id:guid}/notes"),Authorize(Policy=AdminPermissionCodes.DriversView),Authorize(Policy=AdminPermissionCodes.DriversReview)]public async Task<IActionResult> Note(Guid id,AdminDriverNoteInput input,CancellationToken ct){await details.AddNoteAsync(Actor,id,input,ct);return NoContent();}
    [HttpPut("{id:guid}/record"),Authorize(Policy=AdminPermissionCodes.DriversView),Authorize(Policy=AdminPermissionCodes.DriversReview)]public async Task<AdminDriverOfficeDetail> Update(Guid id,AdminDriverUpdateInput input,CancellationToken ct){await details.UpdateAsync(Actor,id,input,ct);return await office.DetailAsync(id,ct);}
    [HttpGet,Authorize(Policy=AdminPermissionCodes.DriversView)] public Task<AdminDriverListPage> List([FromQuery]string? search=null,[FromQuery]DriverStatus? status=null,[FromQuery]VehicleType? vehicleType=null,[FromQuery]int page=1,[FromQuery]int pageSize=20,[FromQuery]string? operatingArea=null,CancellationToken ct=default)=>office.ListAsync(search,status,vehicleType,page,pageSize,ct,operatingArea:operatingArea);
    [HttpGet("operating-areas"),Authorize(Policy=AdminPermissionCodes.DriversView)] public Task<IReadOnlyList<string>> Areas(CancellationToken ct)=>office.OperatingAreasAsync(ct);
    [HttpGet("office-drafts"),Authorize(Policy=AdminPermissionCodes.DriversOfficeRegister)] public Task<AdminDriverListPage> Drafts([FromQuery]string? search=null,[FromQuery]int page=1,[FromQuery]int pageSize=20,[FromQuery]string? operatingArea=null,CancellationToken ct=default)=>office.ListAsync(search,null,null,page,pageSize,ct,officeDraftsOnly:true,operatingArea:operatingArea);
    [HttpGet("office-drafts/operating-areas"),Authorize(Policy=AdminPermissionCodes.DriversOfficeRegister)] public Task<IReadOnlyList<string>> DraftAreas(CancellationToken ct)=>office.DraftOperatingAreasAsync(ct);
    [HttpGet("{id:guid}/record"),Authorize(Policy=AdminPermissionCodes.DriversView)] public Task<AdminDriverOfficeDetail> Record(Guid id,CancellationToken ct)=>office.DetailAsync(id,ct);
    [HttpGet("{id:guid}/office"),Authorize(Policy=AdminPermissionCodes.DriversOfficeRegister)] public Task<AdminDriverOfficeDetail> Detail(Guid id,CancellationToken ct)=>office.OfficeDetailAsync(id,ct);
    [HttpPost,Authorize(Policy=AdminPermissionCodes.DriversOfficeRegister)] public async Task<IActionResult> Create(AdminCreateDriverInput input,CancellationToken ct){var result=await office.CreateAsync(Actor,input,ct);return CreatedAtAction(nameof(Detail),new{id=result.Onboarding.Profile.Id},result);}
    [HttpPut("{id:guid}/office"),Authorize(Policy=AdminPermissionCodes.DriversOfficeRegister)] public Task<AdminDriverOfficeDetail> Save(Guid id,AdminOfficeDriverInput input,CancellationToken ct)=>office.SaveAsync(Actor,id,input,ct);
    [HttpPost("{id:guid}/office/activate"),Authorize(Policy=AdminPermissionCodes.DriversOfficeRegister)] public Task<AdminDriverOfficeDetail> Activate(Guid id,AdminActivateOfficeDriverInput input,CancellationToken ct)=>office.ActivateAsync(Actor,id,input,ct);
    [HttpPost("{id:guid}/files"),Authorize(Policy=AdminPermissionCodes.DriversOfficeRegister),EnableRateLimiting("file-upload"),Consumes("multipart/form-data")]
    [RequestSizeLimit(DriverFileKeys.MaxFileBytes+65536),RequestFormLimits(MultipartBodyLengthLimit=DriverFileKeys.MaxFileBytes+65536)]
    public async Task<DriverFileUploadResponse> Upload(Guid id,IFormFile file,CancellationToken ct){await office.EnsureUploadAsync(id,ct);return await uploads.UploadAsync(id,file,ct);}
    [HttpGet("{id:guid}/files"),Authorize(Policy=AdminAuthentication.DriverOfficeReadPolicy)]
    public async Task<IActionResult> ReadFile(Guid id,[FromQuery]string key,CancellationToken ct){
        if(User.HasClaim("is_super_admin","true")||User.HasClaim("permission",AdminPermissionCodes.DriversView))await office.DetailAsync(id,ct);else await office.OfficeDetailAsync(id,ct);
        PrivateDocumentReferences.ValidateOptional(id,key);var file=await storage.OpenReadAsync(id,key,ct);Response.Headers["Content-Security-Policy"]="default-src 'none'; sandbox";Response.Headers["Cache-Control"]="no-store";return File(file.Stream,file.ContentType,enableRangeProcessing:true);
    }
}
