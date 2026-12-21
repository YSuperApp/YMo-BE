using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using YMo_BE.Helpers;

namespace YMo_BE.Middlewares;

public sealed class ApiExceptionMiddleware(RequestDelegate next, ILogger<ApiExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        context.Response.Headers["Cache-Control"] = "no-store";
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        try { await next(context); }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { if (!context.Response.HasStarted) context.Response.StatusCode = 499; }
        catch (Exception ex) when (!context.Response.HasStarted)
        {
            var (status, code, message) = ex switch {
                BusinessException b => (b.StatusCode, b.Code, b.Message),
                DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } =>
                    (409, "RESOURCE_CONFLICT", "Dữ liệu đã tồn tại hoặc yêu cầu đã được xử lý."),
                DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.CheckViolation or PostgresErrorCodes.ForeignKeyViolation } } =>
                    (400, "DATA_CONSTRAINT", "Dữ liệu không thỏa mãn ràng buộc nghiệp vụ."),
                _ => (500, "INTERNAL_ERROR", "Không thể xử lý yêu cầu lúc này.")
            };
            if (status == 500) logger.LogError("Request failed ({ErrorType}), trace {TraceId}, location {FailureLocation}", ex.GetType().Name, context.TraceIdentifier, ex.StackTrace);
            context.Response.StatusCode = status;
            await context.Response.WriteAsJsonAsync(new ProblemDetails { Status = status, Title = code, Detail = message,
                Extensions = { ["code"] = code, ["traceId"] = context.TraceIdentifier } }, context.RequestAborted);
        }
    }
}
