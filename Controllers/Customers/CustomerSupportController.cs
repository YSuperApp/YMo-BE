using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;
using YMo_BE.Services.Customers;

namespace YMo_BE.Controllers.Customers;

[ApiController, Route("api/customer/support"), Authorize(Policy = CustomerAuthentication.Policy),
 ResponseCache(NoStore = true, Location = ResponseCacheLocation.None), RequestSizeLimit(8192),
 EnableRateLimiting("customer-support")]
public sealed class CustomerSupportController(CustomerSupportService support) : ControllerBase
{
    private CustomerIdentity Owner() => CustomerIdentity.TryRead(User, out var owner) ? owner! :
        throw new BusinessException("CUSTOMER_IDENTITY_REQUIRED", "Phiên đăng nhập khách hàng không hợp lệ.", 401);

    [HttpGet]
    public Task<CustomerSupportReceipt[]> Get(CancellationToken ct) => support.ListAsync(Owner(), ct);

    [HttpPost, Consumes("application/json")]
    public Task<CustomerSupportReceipt> Submit(CreateCustomerSupportInput input, CancellationToken ct) => support.SubmitAsync(Owner(), input, ct);
}
