using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace YMo_BE.Helpers;

/// <summary>Preserve this endpoint's body-limit status without changing shared error middleware.</summary>
public sealed class CustomerDevBodyLimitFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge })
        {
            context.Result = new StatusCodeResult(StatusCodes.Status413PayloadTooLarge);
            context.ExceptionHandled = true;
        }
    }
}
