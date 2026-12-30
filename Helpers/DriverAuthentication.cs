using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace YMo_BE.Helpers;

public static class DriverAuthentication
{
    public const string DriverScheme = "DriverBearer";
    public const string AdminScheme = "AdminBearer";
    public const string DriverPolicy = "Driver";
    public const string AdminPolicy = "DriverAdmin";

    public static Guid DriverId(this ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue("driver_id"), out var id) && id != Guid.Empty ? id :
            throw new BusinessException("DRIVER_CLAIM_REQUIRED", "Token không có định danh tài xế hợp lệ.", 401);

    public static IServiceCollection AddDriverAuthentication(this IServiceCollection services, IConfiguration config)
    {
        var driver = config.GetSection("DriverJwt").Get<DriverJwtOptions>() ?? new();
        if (Encoding.UTF8.GetByteCount(driver.SigningKey) < 32 || string.IsNullOrWhiteSpace(driver.Issuer) ||
            string.IsNullOrWhiteSpace(driver.Audience) || driver.LifetimeMinutes is < 1 or > 1440)
            throw new InvalidOperationException("Cấu hình DriverJwt:SigningKey (tối thiểu 32 byte), Issuer, Audience và LifetimeMinutes hợp lệ trước khi chạy API.");
        var admin = config.GetSection("AdminJwt").Get<DriverJwtOptions>() ?? new() { Audience = "ymo-driver-admin" };
        if (!string.IsNullOrEmpty(admin.SigningKey) && (Encoding.UTF8.GetByteCount(admin.SigningKey) < 32 ||
            admin.SigningKey == driver.SigningKey || admin.Audience == driver.Audience || string.IsNullOrWhiteSpace(admin.Issuer)))
            throw new InvalidOperationException("AdminJwt cần khóa riêng tối thiểu 32 byte và audience riêng với DriverJwt.");

        services.AddAuthentication(DriverScheme)
            .AddJwtBearer(DriverScheme, o => Configure(o, driver, allowHub: true))
            .AddJwtBearer(AdminScheme, o => {
                if (string.IsNullOrEmpty(admin.SigningKey))
                {
                    o.Events = new JwtBearerEvents { OnMessageReceived = context => { context.Fail("Admin authentication is not configured."); return Task.CompletedTask; } };
                    return;
                }
                Configure(o, admin, allowHub: false);
                o.Events = AdminAuthentication.Events();
            });
        services.AddAuthorization(o => {
            o.AddPolicy(DriverPolicy, p => p.AddAuthenticationSchemes(DriverScheme).RequireAuthenticatedUser()
                .RequireRole("Driver").RequireAssertion(c => Guid.TryParse(c.User.FindFirstValue("driver_id"), out var id) && id != Guid.Empty));
            o.AddPolicy(AdminPolicy, p => p.AddAuthenticationSchemes(AdminScheme).RequireAuthenticatedUser().RequireRole("YMoAdmin"));
            o.AddPolicy(AdminAuthentication.SessionPolicy, p => p.AddAuthenticationSchemes(AdminScheme).RequireAuthenticatedUser()
                .RequireRole("YMoAdmin").RequireClaim("admin_id").RequireClaim("admin_stamp"));
            o.AddPolicy("AdminOverview", p => p.AddAuthenticationSchemes(AdminScheme).RequireAuthenticatedUser()
                .RequireRole("YMoAdmin").RequireClaim("is_super_admin", "true"));
            o.AddPolicy(AdminAuthentication.DriverOfficeReadPolicy, p => p.AddAuthenticationSchemes(AdminScheme).RequireAuthenticatedUser()
                .RequireRole("YMoAdmin").RequireClaim("admin_id").RequireClaim("admin_stamp")
                .RequireAssertion(c => c.User.HasClaim("is_super_admin", "true") ||
                    c.User.HasClaim("permission", AdminPermissionCodes.DriversView) || c.User.HasClaim("permission", AdminPermissionCodes.DriversOfficeRegister)));
            foreach (var permission in AdminPermissionCodes.All)
                o.AddPolicy(permission, p => p.AddAuthenticationSchemes(AdminScheme).RequireAuthenticatedUser().RequireRole("YMoAdmin")
                    .RequireAssertion(c => !c.User.HasClaim(claim => claim.Type == "admin_id") ||
                        c.User.HasClaim("is_super_admin", "true") || c.User.HasClaim("permission", permission)));
        });
        return services;
    }

    private static void Configure(JwtBearerOptions o, DriverJwtOptions settings, bool allowHub)
    {
        o.MapInboundClaims = false;
        o.RequireHttpsMetadata = true;
        o.IncludeErrorDetails = false;
        o.TokenValidationParameters = new() {
            ValidateIssuer = true, ValidIssuer = settings.Issuer,
            ValidateAudience = true, ValidAudience = settings.Audience,
            ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey)),
            ValidateLifetime = true, RequireExpirationTime = true, RequireSignedTokens = true,
            ClockSkew = TimeSpan.FromSeconds(30), ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            RoleClaimType = "role", NameClaimType = "sub"
        };
        if (allowHub) o.Events = new JwtBearerEvents {
            OnMessageReceived = context => {
                if (context.Request.Path.StartsWithSegments("/hubs/driver-sessions") && context.Request.Query.TryGetValue("access_token", out var token))
                    context.Token = token;
                return Task.CompletedTask;
            }
        };
    }
}
