using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace YMo_BE.Helpers;

public static class CustomerAuthentication
{
    public const string Scheme = "CustomerBearer";
    public const string Policy = "Customer";

    public static IServiceCollection AddCustomerAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddCustomerDevSessions(configuration);
        var section = configuration.GetSection("CustomerJwt");
        var key = section["SigningKey"];
        var issuer = section["Issuer"];
        var audience = section["Audience"];
        var configured = section.GetChildren().Any();
        if (configured && (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32 ||
            string.IsNullOrWhiteSpace(issuer) || issuer.Length > 256 || string.IsNullOrWhiteSpace(audience) ||
            new[] { "DriverJwt", "AdminJwt" }.Any(other => key == configuration[other + ":SigningKey"] || audience == configuration[other + ":Audience"])))
            throw new InvalidOperationException("CustomerJwt requires its own signing key (at least 32 bytes), issuer and separate audience.");
        // No default scheme changes: Driver/Admin keep their existing registration.
        services.AddAuthentication().AddJwtBearer(Scheme, options => {
            options.MapInboundClaims = false;
            options.IncludeErrorDetails = false;
            options.RequireHttpsMetadata = true;
            if (!configured)
            {
                options.Events = new JwtBearerEvents { OnMessageReceived = context => {
                    context.Fail("Customer authentication is not configured."); return Task.CompletedTask;
                } };
                return;
            }
            options.TokenValidationParameters = new() {
                AuthenticationType = Scheme, ValidateIssuer = true, ValidIssuer = issuer,
                ValidateAudience = true, ValidAudience = audience,
                ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key!)),
                ValidateLifetime = true, RequireExpirationTime = true, RequireSignedTokens = true,
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256], ClockSkew = TimeSpan.FromSeconds(30),
                RoleClaimType = "role", NameClaimType = "sub"
            };
            options.Events = new JwtBearerEvents { OnTokenValidated = context => {
                if (context.Principal!.HasClaim(claim => claim.Type == YMo_BE.Services.CustomerDevSessionService.ModeClaim) &&
                    !context.HttpContext.RequestServices.GetRequiredService<YMo_BE.Services.CustomerDevSessionService>().IsActive(context.Principal))
                    context.Fail("DEV session is not active.");
                return Task.CompletedTask;
            } };
        });
        var host = CustomerHostSettings.Load(configuration);
        if (host is not null)
        {
            services.AddSingleton(host);
            services.AddHttpClient<CustomerHostClient>(http => http.Timeout = TimeSpan.FromSeconds(8))
                .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false })
                .RedactLoggedHeaders(new[] { "Authorization" });
            services.AddAuthentication().AddScheme<AuthenticationSchemeOptions,CustomerHostHandler>(CustomerHostSettings.Scheme,_=>{});
        }
        services.AddAuthorization(options => options.AddPolicy(Policy, policy =>
            policy.AddAuthenticationSchemes(host is null ? new[] { Scheme } : new[] { Scheme, CustomerHostSettings.Scheme }).RequireAuthenticatedUser()
                .RequireRole("Customer").RequireAssertion(context => CustomerIdentity.TryRead(context.User, out _))));
        return services;
    }
}
