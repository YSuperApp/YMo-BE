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
using YMo_BE.Dispatch;
using YMo_BE.Services.Customers;

LocalEnvironment.Load(Directory.GetCurrentDirectory());
var seedDriverDemo = args.Contains("--seed-driver-demo", StringComparer.Ordinal);
var migrateDriverFiles = args.Contains("--migrate-driver-files-to-cloudinary", StringComparer.Ordinal);
var seedAdmin = args.Contains("--seed-admin", StringComparer.Ordinal);
if (seedAdmin && (seedDriverDemo || migrateDriverFiles)) throw new InvalidOperationException("Chạy --seed-admin riêng với các lệnh bảo trì khác.");
if (seedDriverDemo && migrateDriverFiles) throw new InvalidOperationException("Chạy seed demo và chuyển file bằng hai lệnh riêng.");
var builder = WebApplication.CreateBuilder(args.Where(arg => arg is not ("--seed-driver-demo" or "--migrate-driver-files-to-cloudinary" or "--seed-admin")).ToArray());
var clientOrigins = new AllowedClientOrigins(builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>(),
    builder.Configuration.GetSection("AdminAuth:AllowedOrigins").Get<string[]>());
builder.Services.AddSingleton(clientOrigins);
builder.Services.AddCors(o => o.AddPolicy(AllowedClientOrigins.PolicyName, policy =>
    policy.SetIsOriginAllowed(clientOrigins.IsAllowed).AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddCors(o => o.AddPolicy(AdminAuthentication.CorsPolicy, policy =>
    policy.SetIsOriginAllowed(clientOrigins.IsAdminAllowed).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.AddControllers().AddJsonOptions(o => o.JsonSerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o => {
    o.AddSecurityDefinition("Bearer", new() { Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT" });
    o.AddSecurityRequirement(new() { [new() { Reference = new() { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = [] });
});
var connection = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connection)) throw new InvalidOperationException("Cần cấu hình ConnectionStrings:DefaultConnection cho PostgreSQL YMo.");
builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connection));
if (seedAdmin)
{
    // Maintenance command: do not require driver/customer auth, workers or external providers to bootstrap admin data.
    builder.Services.AddSingleton(TimeProvider.System);
    builder.Services.Configure<AdminSeedOptions>(builder.Configuration.GetSection("AdminSeed"));
    builder.Services.AddScoped<AdminSeeder>();
    await using var seedApp = builder.Build();
    await using var scope = seedApp.Services.CreateAsyncScope();
    var result = await scope.ServiceProvider.GetRequiredService<AdminSeeder>().SeedAsync(CancellationToken.None);
    seedApp.Logger.LogInformation("Admin seed complete: DepartmentsCreated={Departments}, RolesCreated={Roles}, AccountCreated={Account}, ProfileCreated={Profile}",
        result.DepartmentsCreated, result.RolesCreated, result.AccountCreated, result.ProfileCreated);
    return;
}
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("postgres");
builder.Services.Configure<DriverJwtOptions>(builder.Configuration.GetSection("DriverJwt"));
builder.Services.AddOptions<DriverSessionOptions>().BindConfiguration("DriverSessions")
    .Validate(o => o.SweepIntervalSeconds is >= 1 and <= 300 &&
        o.VerificationLifetimeSeconds is >= 10 and <= 600 && !string.IsNullOrWhiteSpace(o.ContractVersion), "Cấu hình DriverSessions không hợp lệ.").ValidateOnStart();
builder.Services.AddDriverAuthentication(builder.Configuration);
builder.Services.Configure<DriverJwtOptions>("AdminJwt", builder.Configuration.GetSection("AdminJwt"));
builder.Services.Configure<AdminAuthOptions>(builder.Configuration.GetSection("AdminAuth"));
builder.Services.AddScoped<AdminOverviewService>();
builder.Services.AddScoped<AdminTripsService>();
builder.Services.AddScoped<AdminWithdrawalService>();
builder.Services.AddScoped<AdminWithdrawalProcessingService>();
builder.Services.AddScoped<DriverConsultationService>();
builder.Services.AddScoped<PlatformFeeService>();
builder.Services.AddScoped<AdminDriverOfficeService>();
builder.Services.AddScoped<AdminDriverDetailsService>();
builder.Services.AddScoped<AdminAuthService>(sp => new(sp.GetRequiredService<AppDbContext>(), sp.GetRequiredService<TimeProvider>(),
    sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<AdminAuthOptions>>(),
    Microsoft.Extensions.Options.Options.Create(sp.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<DriverJwtOptions>>().Get("AdminJwt"))));
builder.Services.AddCustomerAuthentication(builder.Configuration);
builder.Services.AddCustomerPlaces(builder.Configuration);
builder.Services.AddScoped<YMo_BE.Services.Customers.CustomerBookingService>();
builder.Services.AddScoped<YMo_BE.Services.Customers.CustomerScheduleProcessor>();
builder.Services.AddScoped<YMo_BE.Services.Customers.CustomerNotificationService>();
builder.Services.AddScoped<YMo_BE.Services.Customers.CustomerPushProcessor>();
builder.Services.Configure<YMo_BE.Services.Customers.CustomerPushOptions>(builder.Configuration.GetSection("CustomerPush"));
builder.Services.AddHttpClient<YMo_BE.Services.Customers.ICustomerPushTransport,YMo_BE.Services.Customers.CustomerPushTransport>(http=>http.Timeout=TimeSpan.FromSeconds(10))
    .ConfigurePrimaryHttpMessageHandler(()=>new SocketsHttpHandler{AllowAutoRedirect=false}).RemoveAllLoggers();
builder.Services.AddHostedService<YMo_BE.Services.Customers.CustomerScheduleWorker>();
builder.Services.AddHostedService<YMo_BE.Services.Customers.CustomerPushWorker>();
builder.Services.AddScoped<YMo_BE.Services.Customers.CustomerRatingService>();
builder.Services.AddScoped<YMo_BE.Services.Customers.CustomerProfileService>();
builder.Services.AddScoped<YMo_BE.Services.Customers.CustomerSupportService>();
builder.Services.AddScoped<YMo_BE.Services.Customers.CustomerTripTrackingReader>();
builder.Services.AddScoped<YMo_BE.Services.Customers.ICustomerTripEvents, YMo_BE.Services.Customers.CustomerTripEvents>();
builder.Services.AddSingleton(TimeProvider.System);
var storageProvider = builder.Configuration["FileStorage:Provider"] ?? "Local";
if (!storageProvider.Equals("Local", StringComparison.OrdinalIgnoreCase) && !storageProvider.Equals("Cloudinary", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("FileStorage:Provider phải là Local hoặc Cloudinary.");
builder.Services.Configure<DriverFileStorageOptions>(builder.Configuration.GetSection("FileStorage"));
builder.Services.AddOptions<CloudinaryStorageOptions>().BindConfiguration("Cloudinary")
    .Validate(o => !storageProvider.Equals("Cloudinary", StringComparison.OrdinalIgnoreCase) || o.IsConfigured(),
        "Cần cấu hình Cloudinary:CloudName, ApiKey và ApiSecret ở Backend.").ValidateOnStart();
builder.Services.AddScoped<LocalDriverFileStorage>();
// Signed download URLs must never be logged by the default HttpClient logging handlers.
builder.Services.AddHttpClient<CloudinaryDriverFileStorage>(http => http.Timeout = TimeSpan.FromSeconds(60))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
    .RemoveAllLoggers();
builder.Services.AddScoped<IDriverFileStorage>(sp => storageProvider.Equals("Cloudinary", StringComparison.OrdinalIgnoreCase)
    ? sp.GetRequiredService<CloudinaryDriverFileStorage>() : sp.GetRequiredService<LocalDriverFileStorage>());
builder.Services.AddScoped<DriverFileUploadService>();
builder.Services.AddScoped<DriverFileCloudMigration>();
builder.Services.AddScoped<DriverDemoSeeder>();
builder.Services.AddSingleton<IDriverVerificationStore, DriverVerificationStore>();
builder.Services.AddSingleton<IDriverConnectionTracker, DriverConnectionTracker>();
builder.Services.AddScoped<IDriverRepository, DriverRepository>();
builder.Services.AddScoped<DriverEligibilityPolicy>();
builder.Services.AddScoped<IDriverSessionService, DriverSessionService>();
builder.Services.AddScoped<DriverAuthService>();
builder.Services.AddScoped<DriverProfileService>();
builder.Services.AddScoped<IDriverTripPreferencesRepository, DriverTripPreferencesRepository>();
builder.Services.AddScoped<DriverTripPreferencesService>();
builder.Services.AddScoped<IDriverBankRepository, DriverBankRepository>();
builder.Services.AddScoped<DriverBankService>();
builder.Services.AddScoped<IDriverWalletRepository, DriverWalletRepository>();
builder.Services.AddScoped<DriverWalletService>();
builder.Services.AddScoped<DriverWithdrawalService>();
builder.Services.AddOptions<PayOsOptions>().BindConfiguration("PayOs")
    .Validate(o => !o.Enabled || o.IsConfigured(), "Cần cấu hình PayOs ClientId, ApiKey, ChecksumKey và PublicBaseUrl HTTPS.").ValidateOnStart();
builder.Services.AddHttpClient<IPayOsGateway, PayOsGateway>(http => http.Timeout = TimeSpan.FromSeconds(15))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler {AllowAutoRedirect = false}).RemoveAllLoggers();
builder.Services.AddScoped<DriverTopUpService>();
builder.Services.AddScoped<DriverTripWalletSettlement>();
builder.Services.AddScoped<DriverIncomeService>();
builder.Services.AddScoped<DriverTripHistoryService>();
builder.Services.AddScoped<DriverNotificationRepository>();
builder.Services.AddScoped<DriverNotificationService>();
builder.Services.AddScoped<IDriverNotificationEvents, SignalRDriverNotificationEvents>();
builder.Services.AddHostedService<DriverNotificationPublisher>();
builder.Services.Configure<DriverPushOptions>(builder.Configuration.GetSection("DriverPush"));
builder.Services.AddScoped<DriverPushService>();
builder.Services.AddScoped<DriverPushDeliveryService>();
builder.Services.AddHttpClient<IDriverPushTransport, ExpoDriverPushTransport>(http => http.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddHostedService<DriverPushWorker>();
builder.Services.AddOptions<DispatchOptions>().BindConfiguration("Dispatch")
    .Validate(o => o.H3Resolution is >= 7 and <= 10 && o.MaxSearchRing is >= 0 and <= 8 && o.MaxCandidates is >= 1 and <= 25 &&
        o.PresenceLifetimeSeconds is >= 15 and <= 60 && o.OfferLifetimeSeconds is >= 10 and <= 60 &&
        o.SearchLifetimeSeconds is >= 60 and <= 600 && o.SweepSeconds is >= 1 and <= 15 && o.MaxPickupSeconds is >= 60 and <= 3600 &&
        o.AutoAcceptEtaToleranceSeconds is >= 0 and <= 120 && o.RedisPrefix.Length is > 0 and <= 100 && o.RedisPrefix.Contains("{presence}") &&
        (!o.Enabled || (!string.IsNullOrWhiteSpace(o.RedisConnection) && !string.IsNullOrWhiteSpace(o.GoogleRoutesApiKey))),
        "Cấu hình Dispatch không hợp lệ; khi bật cần RedisConnection và GoogleRoutesApiKey.").ValidateOnStart();
builder.Services.AddSingleton<DispatchGrid>();
builder.Services.AddSingleton<RedisDriverPresenceStore>();
builder.Services.AddSingleton<IDriverPresenceStore>(sp => sp.GetRequiredService<RedisDriverPresenceStore>());
builder.Services.AddSingleton<IDriverTripInbox, RedisDriverTripInbox>();
builder.Services.AddScoped<DriverDispatchService>();
var hostNotifications=HostNotificationOptions.Load(builder.Configuration);
if(hostNotifications is not null)
{
    builder.Services.AddSingleton(hostNotifications);
    builder.Services.AddScoped<HostTripOutbox>();
    builder.Services.AddHttpClient<HostNotificationTransport>(client=>client.Timeout=TimeSpan.FromSeconds(12))
        .ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false})
        .RedactLoggedHeaders(new[]{"Authorization"});
    builder.Services.AddHostedService<HostNotificationWorker>();
}
builder.Services.AddScoped<DispatchDemandService>();
builder.Services.AddScoped<DriverTripRouteService>();
builder.Services.AddScoped<DispatchBookingService>();
builder.Services.AddScoped<DispatchMatcher>();
builder.Services.AddScoped<IDispatchEvents, SignalRDispatchEvents>();
builder.Services.AddHttpClient<GooglePickupRouting>(http => http.Timeout = TimeSpan.FromSeconds(8))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false }).RemoveAllLoggers();
builder.Services.AddScoped<IPickupRouting>(sp => sp.GetRequiredService<GooglePickupRouting>());
builder.Services.AddScoped<IActiveTripRouting>(sp => sp.GetRequiredService<GooglePickupRouting>());
builder.Services.AddHostedService<DispatchWorker>();
var faceProvider = builder.Configuration["DriverFace:Provider"] ?? "Unavailable";
if (!faceProvider.Equals("Unavailable", StringComparison.OrdinalIgnoreCase) && !faceProvider.Equals("SelfHosted", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("DriverFace:Provider phải là Unavailable hoặc SelfHosted.");
builder.Services.AddOptions<DriverFaceOptions>().BindConfiguration("DriverFace")
    .Validate(o => !faceProvider.Equals("SelfHosted", StringComparison.OrdinalIgnoreCase) || o.IsConfigured(), "Cấu hình DriverFace nội bộ chưa đầy đủ.").ValidateOnStart();
builder.Services.AddHttpClient<SelfHostedDriverFaceVerifier>(http => http.Timeout = TimeSpan.FromSeconds(60))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false }).RemoveAllLoggers();
builder.Services.AddScoped<UnavailableDriverFaceVerifier>();
builder.Services.AddScoped<IDriverFaceVerifier>(sp => faceProvider.Equals("SelfHosted", StringComparison.OrdinalIgnoreCase)
    ? sp.GetRequiredService<SelfHostedDriverFaceVerifier>() : sp.GetRequiredService<UnavailableDriverFaceVerifier>());
var tripProvider = builder.Configuration["DriverTrips:Provider"] ?? "Database";
if (!new[] { "Unavailable", "Demo", "Database" }.Contains(tripProvider, StringComparer.OrdinalIgnoreCase))
    throw new InvalidOperationException("DriverTrips:Provider phải là Unavailable, Demo hoặc Database.");
builder.Services.AddScoped<UnavailableDriverTripGateway>();
builder.Services.AddScoped<DemoDriverTripGateway>();
builder.Services.AddScoped<DatabaseDriverTripGateway>();
builder.Services.AddScoped<IDriverTripGateway>(sp => tripProvider.Equals("Database", StringComparison.OrdinalIgnoreCase)
    ? sp.GetRequiredService<DatabaseDriverTripGateway>() : tripProvider.Equals("Demo", StringComparison.OrdinalIgnoreCase)
        ? sp.GetRequiredService<DemoDriverTripGateway>() : sp.GetRequiredService<UnavailableDriverTripGateway>());
builder.Services.AddSignalR(o => { o.EnableDetailedErrors = false; o.MaximumReceiveMessageSize = 16 * 1024; });
builder.Services.AddScoped<IDriverSessionEvents, SignalRDriverSessionEvents>();
builder.Services.AddHostedService<DriverSessionMonitor>();
builder.Services.AddRateLimiter(o => {
    o.AddPolicy("driver-withdrawal", context => RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst("driver_id")?.Value ?? "unknown", _ =>
        new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("driver-consultation", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ =>
        new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("driver-top-up", context => RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst("driver_id")?.Value ?? "unknown", _ =>
        new FixedWindowRateLimiterOptions {PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0}));
    o.AddPolicy("driver-trip-route", context => RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst("driver_id")?.Value ?? "unknown", _ =>
        new FixedWindowRateLimiterOptions { PermitLimit = 12, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("driver-location", context => RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst("driver_id")?.Value ?? "unknown", _ =>
        new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("booking", context => RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst("sub")?.Value ?? "unknown", _ =>
        new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("customer-profile", context => RateLimitPartition.GetFixedWindowLimiter(
        CustomerIdentity.TryRead(context.User, out var owner) ? owner : new CustomerIdentity("", ""), _ =>
        new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("customer-support", context => RateLimitPartition.GetFixedWindowLimiter(
        CustomerIdentity.TryRead(context.User, out var owner) ? owner : new CustomerIdentity("", ""), _ =>
        new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("file-upload", context => RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst("driver_id")?.Value ?? "unknown", _ =>
        new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ =>
        new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("face", context => RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst("driver_id")?.Value ?? "unknown", _ =>
        new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

var app = builder.Build();
if (migrateDriverFiles)
{
    await using var scope = app.Services.CreateAsyncScope();
    var count = await scope.ServiceProvider.GetRequiredService<DriverFileCloudMigration>().RunAsync(CancellationToken.None);
    app.Logger.LogInformation("Cloudinary migration verified: {FileCount} private files. Local originals and database keys preserved.", count);
    return;
}
if (seedDriverDemo)
{
    await using var scope = app.Services.CreateAsyncScope();
    var seeded = await scope.ServiceProvider.GetRequiredService<DriverDemoSeeder>().SeedAsync(CancellationToken.None);
    app.Logger.LogInformation("Demo driver ready: {Username}, DriverId={DriverId}, Created={Created}, PrivateFiles={FileCount}, Offline=true",
        DriverDemoSeeder.Username, seeded.DriverId, seeded.Created, seeded.FileCount);
    return;
}
await YMo_BE.Services.Customers.CustomerFareInitialization.RunIfEnabledAsync(app);
await YMo_BE.Services.Customers.CustomerBookingInitialization.RunIfEnabledAsync(app);
await YMo_BE.Services.Customers.CustomerRatingInitialization.RunIfEnabledAsync(app);
await YMo_BE.Services.Customers.CustomerProfileInitialization.RunIfEnabledAsync(app);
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
app.MapCustomerHostSso(); // Disabled unless exact DEV provider service + keys are configured.
app.MapHealthChecks("/health").AllowAnonymous();
// Customer Long Polling keeps bearer credentials in request headers, not URL query parameters.
app.MapHub<CustomerTripHub>("/hubs/customer-trips", o => {
    o.Transports = Microsoft.AspNetCore.Http.Connections.HttpTransportType.LongPolling;
    o.CloseOnAuthenticationExpiration = true;
});
app.MapHub<DriverSessionHub>("/hubs/driver-sessions", o => { o.CloseOnAuthenticationExpiration = true; });
app.Run();

public partial class Program;
