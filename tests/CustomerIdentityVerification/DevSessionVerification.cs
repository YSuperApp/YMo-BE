using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.Extensions.DependencyInjection.Extensions;
using YMo_BE.Controllers.Customers;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;
using YMo_BE.Middlewares;

namespace CustomerIdentityVerification;
internal static class DevSessionVerification
{
    private const string Secret = "TEST-ONLY-not-a-real-credential";
    private static readonly string Hash = BCrypt.Net.BCrypt.HashPassword(Secret, workFactor: 12);
    private static int checks;
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = DateTimeOffset.UtcNow; public override DateTimeOffset GetUtcNow() => Now; }
    private static void Check(bool value, string label) { if (!value) throw new Exception(label); checks++; }
    private static Dictionary<string, string?> Config(bool enabled = true) {
        var c = Verification.Settings(); c["CustomerDevSessions:Enabled"] = enabled.ToString();
        c["CustomerDevSessions:LifetimeSeconds"] = "60";
        c["CustomerDevSessions:Accounts:0:Alias"] = "test-alice";
        c["CustomerDevSessions:Accounts:0:Subject"] = "dev:alice";
        c["CustomerDevSessions:Accounts:0:SecretHash"] = Hash;
        return c;
    }
    private static async Task<WebApplication> Start(string env = "Development", Dictionary<string, string?>? config = null, Clock? clock = null) {
        var b = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = env, ContentRootPath = Path.GetTempPath(), Args = [] });
        b.Configuration.Sources.Clear(); b.Configuration.AddInMemoryCollection(config ?? Config()); b.Logging.ClearProviders(); b.WebHost.UseUrls("http://127.0.0.1:0");
        if (clock != null) b.Services.AddSingleton<TimeProvider>(clock);
        b.Services.AddDriverAuthentication(b.Configuration); b.Services.AddCustomerAuthentication(b.Configuration);
        b.Services.AddRateLimiter(o => o.RejectionStatusCode = StatusCodes.Status429TooManyRequests);
        b.Services.AddControllers().AddApplicationPart(typeof(CustomerIdentityController).Assembly);
        var app = b.Build(); app.UseMiddleware<ApiExceptionMiddleware>(); app.UseRouting(); app.UseAuthentication(); app.UseAuthorization(); app.UseRateLimiter(); app.MapControllers();
        await app.StartAsync(); return app;
    }
    private static HttpClient Client(WebApplication app) => new() { BaseAddress = new Uri(app.Urls.Single()) };
    private static Task<HttpResponseMessage> Login(HttpClient client, object? input = null) => client.PostAsJsonAsync("/api/customer/dev-session", input ?? new { account = "test-alice", secret = Secret });
    private static async Task Expect(HttpResponseMessage response, HttpStatusCode status) { Check(response.StatusCode == status, "DEV endpoint expected " + status + " got " + response.StatusCode); await response.Content.LoadIntoBufferAsync(); }
    private static async Task<HttpResponseMessage> Identity(HttpClient client, string token) {
        using var req = new HttpRequestMessage(HttpMethod.Get, "/api/customer/identity"); req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token); return await client.SendAsync(req);
    }
    public static async Task Run() {
        var clock = new Clock();
        string issued;
        await using (var app = await Start(clock: clock)) {
            using var client = Client(app);
            using var login = await Login(client); await Expect(login, HttpStatusCode.OK);
            Check(login.Headers.CacheControl?.NoStore == true, "Token response cacheable");
            var session = (await login.Content.ReadFromJsonAsync<CustomerDevSessionResponse>())!; issued = session.AccessToken;
            Check(session.Identity.Subject == "dev:alice" && session.Identity.Issuer == "customer-test", "Account identity not server mapped");
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(issued);
            Check(jwt.Claims.Any(c => c.Type == "customer_session_mode" && c.Value == "dev") && jwt.Claims.Single(c => c.Type == "role").Value == "Customer", "DEV marker/role missing");
            Check(session.ExpiresAt.ToUnixTimeSeconds() - clock.Now.ToUnixTimeSeconds() == 60, "Expiry mismatch");
            using var identity = await Identity(client, issued); await Expect(identity, HttpStatusCode.OK);
            using var denied = await Login(client, new { account = "nonexistent", secret = Secret }); await Expect(denied, HttpStatusCode.Unauthorized);
            using var wrong = await Login(client, new { account = "test-alice", secret = "incorrect" }); await Expect(wrong, HttpStatusCode.Unauthorized);
            using var spoof = await Login(client, new { account = "test-alice", secret = Secret, subject = "dev:other", role = "Driver" }); await Expect(spoof, HttpStatusCode.BadRequest);
            using var empty = await Login(client, new { account = "", secret = "" }); await Expect(empty, HttpStatusCode.BadRequest);
            using var unicode = await Login(client, new { account = "test-alice", secret = new string('ấ', 30) }); await Expect(unicode, HttpStatusCode.BadRequest);
            using var oversized = await Login(client, new { account = "test-alice", secret = new string('x', 5000) }); await Expect(oversized, HttpStatusCode.RequestEntityTooLarge);
            using var second = await Login(client); await Expect(second, HttpStatusCode.OK); var newer = (await second.Content.ReadFromJsonAsync<CustomerDevSessionResponse>())!;
            using var old = await Identity(client, issued); await Expect(old, HttpStatusCode.Unauthorized);
            using var logoutRequest = new HttpRequestMessage(HttpMethod.Post, "/api/customer/dev-session/logout"); logoutRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", newer.AccessToken);
            using var logout = await client.SendAsync(logoutRequest); await Expect(logout, HttpStatusCode.NoContent);
            using var revoked = await Identity(client, newer.AccessToken); await Expect(revoked, HttpStatusCode.Unauthorized);
            using var final = await Login(client); await Expect(final, HttpStatusCode.OK); var expiring = (await final.Content.ReadFromJsonAsync<CustomerDevSessionResponse>())!;
            clock.Now = expiring.ExpiresAt;
            using var expired = await Identity(client, expiring.AccessToken); await Expect(expired, HttpStatusCode.Unauthorized);
            await app.StopAsync();
        }
        foreach (var env in new[] { "Production", "Staging" }) await using (var app = await Start(env)) {
            using var client = Client(app);
            for (var i = 0; i < 3; i++) { using var r = await Login(client); await Expect(r, HttpStatusCode.NotFound); }
            using var token = await Identity(client, issued); await Expect(token, HttpStatusCode.Unauthorized);
            await app.StopAsync();
        }
        await using (var app = await Start(config: Config(false))) {
            using var client = Client(app); using var r = await Login(client); await Expect(r, HttpStatusCode.NotFound); await app.StopAsync();
        }
        await using (var app = await Start(config: Verification.Settings())) {
            using var client = Client(app); using var r = await Login(client); await Expect(r, HttpStatusCode.NotFound); await app.StopAsync();
        }
        var noAccounts = Config(); foreach (var key in noAccounts.Keys.Where(k => k.StartsWith("CustomerDevSessions:Accounts:")).ToArray()) noAccounts.Remove(key);
        try { await using var invalid = await Start(config: noAccounts); throw new Exception("Empty DEV allowlist accepted"); }
        catch (Microsoft.Extensions.Options.OptionsValidationException) { checks++; }
        var duplicate = Config(); duplicate["CustomerDevSessions:Accounts:1:Alias"] = "other"; duplicate["CustomerDevSessions:Accounts:1:Subject"] = "dev:alice"; duplicate["CustomerDevSessions:Accounts:1:SecretHash"] = Hash;
        try { await using var invalid = await Start(config: duplicate); throw new Exception("Duplicate test identity accepted"); }
        catch (Microsoft.Extensions.Options.OptionsValidationException) { checks++; }
        var limited = Config(); limited["CustomerDevSessions:RequestsPerMinute"] = "1";
        await using (var app = await Start(config: limited)) {
            using var client = Client(app); using var first = await Login(client, new { account = "unknown", secret = Secret }); await Expect(first, HttpStatusCode.Unauthorized);
            using var second = await Login(client); await Expect(second, HttpStatusCode.TooManyRequests); await app.StopAsync();
        }
        // A restart has no active session entry, so a previously issued DEV token stays unusable.
        await using (var app = await Start()) {
            using var client = Client(app); using var r = await Identity(client, issued); await Expect(r, HttpStatusCode.Unauthorized); await app.StopAsync();
        }
        foreach (var field in new[] { "LifetimeSeconds", "RequestsPerMinute", "Accounts:0:Subject", "Accounts:0:SecretHash" }) {
            var config = Config(); config["CustomerDevSessions:" + field] = field == "LifetimeSeconds" ? "3600" : field == "RequestsPerMinute" ? "0" : "invalid";
            try { await using var unexpected = await Start(config: config); throw new Exception("Invalid DEV configuration accepted"); }
            catch (Microsoft.Extensions.Options.OptionsValidationException) { checks++; }
        }
        Console.WriteLine("PASS " + checks + " DEV session HTTP/gate/expiry/revocation/rate checks; synthetic accounts only.");
    }
}
