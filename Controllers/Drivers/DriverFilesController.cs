using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Drivers;

[ApiController, Route("api/driver/files"), Authorize(Policy = DriverAuthentication.DriverPolicy)]
public sealed class DriverFilesController(IDriverFileStorage files, DriverFileUploadService uploads) : ControllerBase
{
    [HttpPost, Consumes("multipart/form-data"), EnableRateLimiting("file-upload")]
    [RequestSizeLimit(DriverFileKeys.MaxFileBytes + 65536)]
    [RequestFormLimits(MultipartBodyLengthLimit = DriverFileKeys.MaxFileBytes + 65536)]
    public async Task<ActionResult<DriverFileUploadResponse>> Upload(IFormFile file, CancellationToken ct)
    {
        var result = await uploads.UploadAsync(User.DriverId(), file, ct);
        return CreatedAtAction(nameof(Get), new { key = result.Key }, result);
    }

    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] string key, CancellationToken ct)
    {
        var file = await files.OpenReadAsync(User.DriverId(), key, ct);
        Response.Headers["Content-Security-Policy"] = "default-src 'none'; sandbox";
        return File(file.Stream, file.ContentType, enableRangeProcessing: true);
    }
}
