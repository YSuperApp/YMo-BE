using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;
using YMo_BE.Services.Customers;

namespace YMo_BE.Controllers.Customers;

[ApiController, Route("api/customer/profile"), Authorize(Policy = CustomerAuthentication.Policy),
 ResponseCache(NoStore = true, Location = ResponseCacheLocation.None), RequestSizeLimit(4096)]
public sealed class CustomerProfileController(CustomerProfileService profiles) : ControllerBase
{
    private CustomerIdentity Owner() => CustomerIdentity.TryRead(User, out var owner) ? owner! :
        throw new BusinessException("CUSTOMER_IDENTITY_REQUIRED", "Phiên đăng nhập khách hàng không hợp lệ.", 401);

    [HttpGet, EnableRateLimiting("customer-profile")]
    public Task<CustomerProfileResponse> Get(CancellationToken ct) => profiles.ReadAsync(Owner(), ct);

    [HttpPut, EnableRateLimiting("customer-profile"), Consumes("application/json")]
    public Task<CustomerProfileResponse> Update(UpdateCustomerProfileInput input, CancellationToken ct) => profiles.UpdateAsync(Owner(), input, ct);
}
