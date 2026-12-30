using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using YMo_BE.Services;

namespace YMo_BE.Helpers;

public static class CustomerDevSessions
{
    public const string RatePolicy = "customer-dev-session";
    public static IServiceCollection AddCustomerDevSessions(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CustomerDevSessionOptions>().Bind(configuration.GetSection("CustomerDevSessions")).ValidateOnStart();
        services.AddSingleton<IValidateOptions<CustomerDevSessionOptions>, CustomerDevSessionValidator>();
        services.AddSingleton<CustomerDevSessionService>();
        services.AddRateLimiter(options => options.AddPolicy(RatePolicy, context => {
            var settings = context.RequestServices.GetRequiredService<IOptions<CustomerDevSessionOptions>>().Value;
            if (!context.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment() || !settings.Enabled)
                return RateLimitPartition.GetNoLimiter("disabled-customer-dev");
            // Bounded single partition: global to this DEV instance, independent of spoofed IP/account input.
            return RateLimitPartition.GetFixedWindowLimiter("customer-dev", _ => new FixedWindowRateLimiterOptions {
                PermitLimit = settings.RequestsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true
            });
        }));
        return services;
    }
}
