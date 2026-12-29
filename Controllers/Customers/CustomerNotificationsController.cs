using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;
using YMo_BE.Services.Customers;

namespace YMo_BE.Controllers.Customers;

[ApiController,Route("api/customer/notifications"),Authorize(Policy=CustomerAuthentication.Policy),
 ResponseCache(NoStore=true,Location=ResponseCacheLocation.None),RequestSizeLimit(4096)]
public sealed class CustomerNotificationsController(CustomerNotificationService notifications,IOptions<CustomerPushOptions> options) : ControllerBase
{
    private CustomerIdentity Owner=>CustomerIdentity.TryRead(User,out var owner)?owner!:throw new BusinessException("CUSTOMER_IDENTITY_REQUIRED","Vui lòng đăng nhập.",401);
    [HttpGet] public Task<CustomerNotificationPage> List(CancellationToken ct)=>notifications.ListAsync(Owner,ct);
    [HttpPost("{id:guid}/read")] public async Task<IActionResult> Read(Guid id,CancellationToken ct){await notifications.ReadAsync(Owner,id,ct);return NoContent();}
    [HttpPost("read-all")] public async Task<IActionResult> ReadAll(CancellationToken ct){await notifications.ReadAllAsync(Owner,ct);return NoContent();}
    [HttpGet("push-config")] public object Config()=>new {ExpoEnabled=options.Value.Enabled,WebPublicKey=options.Value.WebReady?options.Value.VapidPublicKey:null};
    [HttpPut("devices"),EnableRateLimiting("booking")]
    public async Task<object> Register(CustomerPushRegistration input,CancellationToken ct)=>new {Id=await notifications.RegisterAsync(Owner,input,ct)};
    [HttpDelete("devices/{id:guid}")] public async Task<IActionResult> Revoke(Guid id,CancellationToken ct){await notifications.RevokeAsync(Owner,id,ct);return NoContent();}
}
