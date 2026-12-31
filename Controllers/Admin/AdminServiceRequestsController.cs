using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Admin;

[ApiController,Route("api/admin/service-requests/{type}"),EnableCors(AdminAuthentication.CorsPolicy)]
[Authorize(Policy=AdminAuthentication.SessionPolicy),ResponseCache(NoStore=true,Location=ResponseCacheLocation.None),RequestSizeLimit(16384)]
public sealed class AdminServiceRequestsController(AdminServiceRequestService service,IServiceRequestFileStorage files):ControllerBase
{
    private Guid Actor(string type)
    {
        var permission=AdminServiceRequestService.Permission(type);
        if(!User.HasClaim("is_super_admin","true")&&!User.HasClaim("permission",permission))throw new BusinessException("FORBIDDEN","Tài khoản chưa có quyền xử lý loại yêu cầu này.",403);
        return Guid.Parse(User.FindFirstValue("admin_id")!);
    }
    [HttpGet] public Task<ServiceRequestPage> List(string type,[FromQuery]ServiceRequestQuery query,CancellationToken ct){Actor(type);return service.ListAsync(type,query,ct);}
    [HttpGet("assignees")] public async Task<IReadOnlyList<ServiceRequestAssignee>> Assignees(string type,CancellationToken ct){Actor(type);return await service.AssigneesAsync(type,ct);}
    [HttpGet("{id:guid}")] public Task<ServiceRequestDetail> Get(string type,Guid id,CancellationToken ct){Actor(type);return service.GetAsync(type,id,ct);}
    [HttpGet("{id:guid}/attachments/{index:int}")] public async Task<IActionResult> Attachment(string type,Guid id,int index,CancellationToken ct)
    {
        Actor(type);var key=await service.AttachmentKeyAsync(type,id,index,ct);var file=await files.ReadAsync(id,key,ct);Response.Headers["X-Content-Type-Options"]="nosniff";
        return File(file.Stream,file.ContentType,enableRangeProcessing:true);
    }
    [HttpPost("{id:guid}/claim"),Consumes("application/json")] public Task<ServiceRequestDetail> Claim(string type,Guid id,ClaimServiceRequest input,CancellationToken ct)=>service.ClaimAsync(type,id,Actor(type),input,ct);
    [HttpPatch("{id:guid}"),Consumes("application/json")] public Task<ServiceRequestDetail> Update(string type,Guid id,UpdateServiceRequest input,CancellationToken ct)=>service.UpdateAsync(type,id,Actor(type),input,ct);
}
