using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YMo_BE.Helpers;
using YMo_BE.DTOs.Customers;

namespace YMo_BE.Controllers.Customers;

[ApiController, Route("api/customer/identity"), Authorize(Policy = CustomerAuthentication.Policy)]
public sealed class CustomerIdentityController : ControllerBase
{
    [HttpGet]
    public ActionResult<CustomerIdentityResponse> Get() => CustomerIdentity.TryRead(User, out var identity)
        ? Ok(new CustomerIdentityResponse(identity!.Issuer, identity.Subject)) : Unauthorized();
}
