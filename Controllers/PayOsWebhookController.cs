using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YMo_BE.Services;

namespace YMo_BE.Controllers;

[ApiController, AllowAnonymous, Route("api/payments/payos")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PayOsWebhookController(DriverTopUpService service) : ControllerBase
{
    [HttpPost("webhook"), RequestSizeLimit(32768)]
    public async Task<IActionResult> Webhook(CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body);
        var raw = await reader.ReadToEndAsync(ct);
        await service.WebhookAsync(raw, ct);
        return Ok(new {code = "00", desc = "success"});
    }
    [HttpGet("return"), HttpGet("cancel")]
    public ContentResult Landing([FromQuery] Guid id)
    {
        Response.Headers.ContentSecurityPolicy = "default-src 'none'; base-uri 'none'; frame-ancestors 'none'";
        return Content($"<!doctype html><html lang=\"vi\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>Nạp tiền YMo</title><h1>Quay lại YMo Driver</h1><p>Ứng dụng sẽ kiểm tra trạng thái thanh toán với PayOS. Trang này không xác nhận tiền đã vào ví.</p><a href=\"ymodriver://wallet-top-up?topUpId={id:D}\">Mở YMo Driver</a></html>", "text/html; charset=utf-8");
    }
}
