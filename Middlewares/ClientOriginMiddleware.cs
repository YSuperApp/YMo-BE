using YMo_BE.Helpers;

namespace YMo_BE.Middlewares;

public sealed class ClientOriginMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, AllowedClientOrigins allowedOrigins)
    {
        var request = context.Request;
        if ((request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) ||
             request.Path.StartsWithSegments("/hubs", StringComparison.OrdinalIgnoreCase)) &&
            request.Headers.TryGetValue("Origin", out var values) &&
            (values.Count != 1 || !allowedOrigins.AllowsRequest(values[0] ?? "", request)))
            throw new BusinessException("ORIGIN_NOT_ALLOWED", "URL hoặc port của ứng dụng gọi API chưa được cho phép.", 403);

        // Native clients without Origin continue through the existing JWT authentication.
        await next(context);
    }
}
