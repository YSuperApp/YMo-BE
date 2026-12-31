using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;
using YMo_BE.Services.Customers;

namespace YMo_BE.Controllers.Customers;

[ApiController,Route("api/customer/service-requests"),Authorize(Policy=CustomerAuthentication.Policy)]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None),EnableRateLimiting("customer-support")]
public sealed class CustomerServiceRequestsController(CustomerServiceRequestService service):ControllerBase
{
    private CustomerIdentity Owner()=>CustomerIdentity.TryRead(User,out var owner)?owner!:throw new BusinessException("CUSTOMER_IDENTITY_REQUIRED","Vui lòng đăng nhập để gửi yêu cầu.",401);
    [HttpPost,Consumes("multipart/form-data"),RequestSizeLimit(33554432),RequestFormLimits(MultipartBodyLengthLimit=33554432,MemoryBufferThreshold=65536)]
    public Task<CustomerServiceRequestReceipt> Submit([FromForm]CreateCustomerServiceRequest input,CancellationToken ct)=>service.SubmitAsync(Owner(),input,ct);
    [HttpGet("{id:guid}")] public Task<CustomerServiceRequestReceipt> Get(Guid id,CancellationToken ct)=>service.GetAsync(Owner(),id,ct);
}
