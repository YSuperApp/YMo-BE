using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;
using YMo_BE.Services.Customers;

namespace YMo_BE.Controllers.Customers;

[ApiController,Route("api/customer/trips/{id:guid}/rating"),Authorize(Policy=CustomerAuthentication.Policy),
 ResponseCache(NoStore=true,Location=ResponseCacheLocation.None),RequestSizeLimit(8192)]
public sealed class CustomerTripRatingsController(CustomerRatingService ratings):ControllerBase
{
    [HttpPost,EnableRateLimiting("booking")]
    public Task<CustomerTripRatingResponse> Submit(Guid id,CreateCustomerRatingInput input,CancellationToken ct)
    {
        var owner=CustomerIdentity.TryRead(User,out var identity)?identity!:
            throw new BusinessException("CUSTOMER_IDENTITY_REQUIRED","Phiên đăng nhập khách hàng không hợp lệ.",401);
        return ratings.SubmitAsync(owner,id,input,ct);
    }
}
