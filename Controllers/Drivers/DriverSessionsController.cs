using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Controllers.Drivers;

[ApiController, Route("api/driver/sessions"), Authorize(Policy = DriverAuthentication.DriverPolicy)]
public sealed class DriverSessionsController(IDriverSessionService sessions) : ControllerBase
{
    [HttpPost("eligibility")]
    public Task<EligibilityResponse> Eligibility(EligibilityRequest input, CancellationToken ct) => sessions.EligibilityAsync(User.DriverId(), input, ct);
    [HttpPost("verify-face"), EnableRateLimiting("face")]
    public Task<FaceVerificationResponse> VerifyFace(FaceVerificationRequest input, CancellationToken ct) => sessions.VerifyFaceAsync(User.DriverId(), input, ct);
    [HttpPost("verify-face/video"), Consumes("multipart/form-data"), EnableRateLimiting("face")]
    [RequestSizeLimit(DriverFileKeys.MaxFileBytes + 65536)]
    [RequestFormLimits(MultipartBodyLengthLimit = DriverFileKeys.MaxFileBytes + 65536)]
    public async Task<FaceVerificationResponse> VerifyFaceVideo([FromForm] Guid requestId, IFormFile video, CancellationToken ct)
    {
        if (video.Length is <= 0 or > DriverFileKeys.MaxFileBytes || requestId == Guid.Empty)
            throw new BusinessException("FACE_VIDEO_INVALID", "Video không hợp lệ hoặc vượt 10 MB.", 400);
        await using var stream = video.OpenReadStream();
        return await sessions.VerifyFaceVideoAsync(User.DriverId(), requestId, stream, ct);
    }
    [HttpPost("start")]
    public Task<DriverSessionResponse> Start(StartDriverSessionRequest input, CancellationToken ct) => sessions.StartAsync(User.DriverId(), input, ct);
    [HttpPost("stop")]
    public Task<DriverSessionResponse> Stop(StopDriverSessionRequest input, CancellationToken ct) => sessions.StopAsync(User.DriverId(), input, ct);
    [HttpGet("current")]
    public async Task<ActionResult<DriverSessionResponse>> Current(CancellationToken ct)
    {
        var result = await sessions.CurrentAsync(User.DriverId(), ct);
        return result is null ? NoContent() : Ok(result);
    }
    [HttpGet]
    public Task<PageResult<DriverSessionResponse>> History([FromQuery] PageQuery query, CancellationToken ct) => sessions.HistoryAsync(User.DriverId(), query, ct);
    [HttpGet("{id:guid}")]
    public Task<DriverSessionResponse> Get(Guid id, CancellationToken ct) => sessions.GetAsync(User.DriverId(), id, ct);
    [HttpGet("daily")]
    public Task<DailySessionSummary> Daily([FromQuery] DateOnly date, CancellationToken ct)
    {
        if (date == default || date == DateOnly.MaxValue) throw new BusinessException("DATE_INVALID", "Cần ngày thống kê hợp lệ.", 400);
        return sessions.DailyAsync(User.DriverId(), date, ct);
    }
    [HttpPost("heartbeat")]
    public async Task<IActionResult> Heartbeat(CancellationToken ct) { await sessions.HeartbeatAsync(User.DriverId(), ct); return NoContent(); }
}
