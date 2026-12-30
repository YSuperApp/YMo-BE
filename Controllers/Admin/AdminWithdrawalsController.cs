using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Admin;

[ApiController,Route("api/admin/withdrawals"),EnableCors(AdminAuthentication.CorsPolicy)]
[Authorize(Policy=AdminAuthentication.SessionPolicy),Authorize(Policy="AdminOverview")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class AdminWithdrawalsController(AdminWithdrawalService service,AdminWithdrawalProcessingService processing):ControllerBase
{
    private Guid Actor=>Guid.Parse(User.FindFirstValue("admin_id")!);
    [HttpGet]public Task<AdminWithdrawalPage> List([FromQuery]AdminWithdrawalQuery input,CancellationToken ct)=>service.ListAsync(input,ct);
    [HttpGet("{id:guid}")]public Task<AdminWithdrawalDetail> Detail(Guid id,CancellationToken ct)=>processing.GetAsync(id,Actor,ct);
    [HttpPost("{id:guid}/accept"),RequestSizeLimit(4096)]public Task<AdminWithdrawalDetail> Accept(Guid id,CancellationToken ct)=>processing.AcceptAsync(id,Actor,ct);
    [HttpPost("{id:guid}/reject"),Consumes("application/json"),RequestSizeLimit(8192)]public Task<AdminWithdrawalDetail> Reject(Guid id,RejectAdminWithdrawal input,CancellationToken ct)=>processing.RejectAsync(id,Actor,input,ct);
    [HttpPost("{id:guid}/complete"),Consumes("application/json"),RequestSizeLimit(8192)]public Task<AdminWithdrawalDetail> Complete(Guid id,CompleteAdminWithdrawal input,CancellationToken ct)=>processing.CompleteAsync(id,Actor,input,ct);
    [HttpPost("{id:guid}/proof"),Consumes("multipart/form-data"),EnableRateLimiting("file-upload")]
    [RequestSizeLimit(DriverFileKeys.MaxFileBytes+65536),RequestFormLimits(MultipartBodyLengthLimit=DriverFileKeys.MaxFileBytes+65536)]
    public Task<AdminWithdrawalDetail> Upload(Guid id,IFormFile file,CancellationToken ct)=>processing.UploadAsync(id,Actor,file,ct);
    [HttpGet("{id:guid}/proof")]public async Task<IActionResult> Proof(Guid id,CancellationToken ct){var file=await processing.ReadProofAsync(id,ct);Response.Headers["Content-Security-Policy"]="default-src 'none'; sandbox";return File(file.Stream,file.ContentType);}
}
