using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;
using YMo_BE.Data;
using YMo_BE.Helpers;
using YMo_BE.Hubs;
using YMo_BE.Interfaces;
using YMo_BE.Middlewares;
using YMo_BE.Repositories;
using YMo_BE.Services;

LocalEnvironment.Load(Directory.GetCurrentDirectory());
var builder = WebApplication.CreateBuilder(args);
var clientOrigins = new AllowedClientOrigins(builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>());
builder.Services.AddSingleton(clientOrigins);
builder.Services.AddCors(o => o.AddPolicy(AllowedClientOrigins.PolicyName, policy =>
    policy.SetIsOriginAllowed(clientOrigins.IsAllowed).AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddControllers().AddJsonOptions(o => o.JsonSerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o => {
    o.AddSecurityDefinition("Bearer", new() { Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT" });
    o.AddSecurityRequirement(new() { [new() { Reference = new() { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = [] });
});
var connection = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connection)) throw new InvalidOperationException("Cần cấu hình ConnectionStrings:DefaultConnection cho PostgreSQL YMo.");
builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connection));
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("postgres");
builder.Services.Configure<DriverJwtOptions>(builder.Configuration.GetSection("DriverJwt"));
builder.Services.AddOptions<DriverSessionOptions>().BindConfiguration("DriverSessions")
    .Validate(o => o.HeartbeatTimeoutSeconds is >= 10 and <= 86400 && o.SweepIntervalSeconds is >= 1 and <= 300 &&
        o.VerificationLifetimeSeconds is >= 10 and <= 600 && !string.IsNullOrWhiteSpace(o.ContractVersion), "Cấu hình DriverSessions không hợp lệ.").ValidateOnStart();
builder.Services.AddDriverAuthentication(builder.Configuration);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IDriverVerificationStore, DriverVerificationStore>();
builder.Services.AddSingleton<IDriverConnectionTracker, DriverConnectionTracker>();
builder.Services.AddScoped<IDriverRepository, DriverRepository>();
builder.Services.AddScoped<DriverEligibilityPolicy>();
builder.Services.AddScoped<IDriverSessionService, DriverSessionService>();
builder.Services.AddScoped<DriverAuthService>();
builder.Services.AddScoped<DriverProfileService>();
builder.Services.AddScoped<IDriverFaceVerifier, UnavailableDriverFaceVerifier>();
builder.Services.AddScoped<IDriverTripGateway, UnavailableDriverTripGateway>();
builder.Services.AddSignalR(o => { o.EnableDetailedErrors = false; o.MaximumReceiveMessageSize = 16 * 1024; });
builder.Services.AddScoped<IDriverSessionEvents, SignalRDriverSessionEvents>();
builder.Services.AddHostedService<DriverSessionMonitor>();
builder.Services.AddRateLimiter(o => {
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ =>
        new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("face", context => RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst("driver_id")?.Value ?? "unknown", _ =>
        new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

var app = builder.Build();
app.UseMiddleware<ApiExceptionMiddleware>();
if (app.Environment.IsDevelopment()) { app.UseSwagger(); app.UseSwaggerUI(); }
else app.UseHsts();
app.UseHttpsRedirection();
app.UseRouting();
app.UseMiddleware<ClientOriginMiddleware>();
app.UseCors(AllowedClientOrigins.PolicyName);
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();
app.MapHealthChecks("/health").AllowAnonymous();
app.MapHub<DriverSessionHub>("/hubs/driver-sessions", o => { o.CloseOnAuthenticationExpiration = true; });
app.Run();

public partial class Program;
