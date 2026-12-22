using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Authentication;
using YMo_BE.Helpers;
using YMo_BE.Controllers.Customers;

namespace CustomerIdentityVerification;
public static class Verification
{
    private static int checks;
    private static readonly string CustomerKey = new('C', 48), DriverKey = new('D', 48), AdminKey = new('A', 48);
    private static void Check(bool value, string label) { if (!value) throw new Exception(label); checks++; }
    internal static Dictionary<string, string?> Settings(bool enabled = true) {
        var settings = new Dictionary<string, string?> {
            ["DriverJwt:SigningKey"] = DriverKey, ["DriverJwt:Issuer"] = "driver-test", ["DriverJwt:Audience"] = "driver-audience",
            ["AdminJwt:SigningKey"] = AdminKey, ["AdminJwt:Issuer"] = "admin-test", ["AdminJwt:Audience"] = "admin-audience"
        };
        if (enabled) { settings["CustomerJwt:SigningKey"] = CustomerKey; settings["CustomerJwt:Issuer"] = "customer-test"; settings["CustomerJwt:Audience"] = "customer-audience"; }
        return settings;
    }
    private static string Token(string? role = "Customer", string? subject = "owner-A", string issuer = "customer-test", string audience = "customer-audience", string? key = null, bool expired = false) {
        var claims = new List<Claim>(); if (role != null) claims.Add(new("role", role)); if (subject != null) claims.Add(new("sub", subject));
        claims.Add(new("driver_id", "11111111-1111-1111-1111-111111111111"));
        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(issuer, audience, claims, DateTime.UtcNow.AddMinutes(-10), DateTime.UtcNow.AddMinutes(expired ? -2 : 5),
            new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key ?? CustomerKey)), SecurityAlgorithms.HmacSha256)));
    }
    private static async Task<WebApplication> Start(bool configured) {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development", ContentRootPath = Path.GetTempPath(), Args = [] });
        builder.Configuration.Sources.Clear(); builder.Configuration.AddInMemoryCollection(Settings(configured));
        builder.Logging.ClearProviders(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddDriverAuthentication(builder.Configuration); builder.Services.AddCustomerAuthentication(builder.Configuration);
        builder.Services.AddControllers().AddApplicationPart(typeof(CustomerIdentityController).Assembly);
        var app = builder.Build(); app.UseAuthentication(); app.UseAuthorization(); app.MapControllers();
        app.MapGet("/verification/driver", () => Results.Ok()).RequireAuthorization(DriverAuthentication.DriverPolicy);
        app.MapGet("/verification/admin", () => Results.Ok()).RequireAuthorization(DriverAuthentication.AdminPolicy);
        app.MapGet("/verification/owner", (HttpContext context) => CustomerIdentity.Owns(context.User, new("customer-test", "owner-A")) ? Results.Ok() : Results.Forbid()).RequireAuthorization(CustomerAuthentication.Policy);
        Check(app.Services.GetRequiredService<IOptions<AuthenticationOptions>>().Value.DefaultScheme == DriverAuthentication.DriverScheme, "Driver default scheme changed");
        await app.StartAsync(); return app;
    }
    private static async Task<HttpResponseMessage> Expect(HttpClient client, string path, string? token, HttpStatusCode expected) {
        using var request = new HttpRequestMessage(HttpMethod.Get, path); if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.SendAsync(request); Check(response.StatusCode == expected, path + " expected " + expected + " got " + response.StatusCode); return response;
    }
    public static async Task Main(string[] args) {
        if (args.Length > 0) {
            if (args.Length != 1 || args[0] != "--prepare-dev-config") throw new ArgumentException("Unsupported verification command.");
            DevSessionProvisioning.Prepare(); return;
        }
        await using (var app = await Start(true)) {
            using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            using var good = await Expect(client, "/api/customer/identity", Token(), HttpStatusCode.OK);
            var body = await good.Content.ReadAsStringAsync(); Check(body.Contains("owner-A") && body.Contains("customer-test"), "Stable identity response missing");
            using var missing = await Expect(client, "/api/customer/identity", null, HttpStatusCode.Unauthorized);
            foreach (var token in new[] { Token(role: null), Token(role: "Driver"), Token(role: "YMoAdmin"), Token(subject: null), Token(subject: " "), Token(subject: new string('s', 257)), Token(subject: "invalid\nsubject") })
                using (await Expect(client, "/api/customer/identity", token, HttpStatusCode.Forbidden)) { }
            foreach (var token in new[] { Token(issuer: "wrong"), Token(audience: "wrong"), Token(key: new string('X', 48)), Token(expired: true), "not-a-jwt" })
                using (await Expect(client, "/api/customer/identity", token, HttpStatusCode.Unauthorized)) { }
            using var driverToCustomer = await Expect(client, "/api/customer/identity", Token("Driver", issuer: "driver-test", audience: "driver-audience", key: DriverKey), HttpStatusCode.Unauthorized);
            using var customerToDriver = await Expect(client, "/verification/driver", Token(), HttpStatusCode.Unauthorized);
            using var driver = await Expect(client, "/verification/driver", Token("Driver", issuer: "driver-test", audience: "driver-audience", key: DriverKey), HttpStatusCode.OK);
            using var admin = await Expect(client, "/verification/admin", Token("YMoAdmin", issuer: "admin-test", audience: "admin-audience", key: AdminKey), HttpStatusCode.OK);
            using var owner = await Expect(client, "/verification/owner", Token(), HttpStatusCode.OK);
            using var other = await Expect(client, "/verification/owner", Token(subject: "owner-B"), HttpStatusCode.Forbidden);
            using var queryIdentity = await Expect(client, "/api/customer/identity?customerId=owner-B", Token(), HttpStatusCode.OK);
            Check((await queryIdentity.Content.ReadAsStringAsync()).Contains("owner-A"), "Client ID replaced validated subject");
            await app.StopAsync();
        }
        await using (var app = await Start(false)) {
            using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            using var disabled = await Expect(client, "/api/customer/identity", Token(), HttpStatusCode.Unauthorized);
            using var driver = await Expect(client, "/verification/driver", Token("Driver", issuer: "driver-test", audience: "driver-audience", key: DriverKey), HttpStatusCode.OK);
            await app.StopAsync();
        }
        var identity = new ClaimsIdentity(new[] { new Claim("iss", "customer-test"), new Claim("sub", "owner-A"), new Claim("role", "Customer") }, CustomerAuthentication.Scheme);
        var principal = new ClaimsPrincipal(identity);
        Check(CustomerIdentity.Owns(principal, new("customer-test", "owner-A")), "Owner match failed");
        Check(!CustomerIdentity.Owns(principal, new("customer-test", "owner-a")), "Subject case collapsed");
        Check(!CustomerIdentity.Owns(principal, new("other-issuer", "owner-A")), "Issuer boundary collapsed");
        identity.AddClaim(new("sub", "ambiguous")); Check(!CustomerIdentity.TryRead(principal, out _), "Duplicate subject accepted");
        foreach (var field in new[] { "SigningKey", "Audience", "Issuer" }) {
            var settings = Settings(); settings["CustomerJwt:" + field] = field == "SigningKey" ? DriverKey : field == "Audience" ? "driver-audience" : "";
            try { new ServiceCollection().AddCustomerAuthentication(new ConfigurationBuilder().AddInMemoryCollection(settings).Build()); throw new Exception("Unsafe config accepted"); }
            catch (InvalidOperationException) { checks++; }
        }
        await DevSessionVerification.Run();
        Console.WriteLine("PASS " + checks + " Customer auth/identity checks; isolated HTTP hosts, no DB or real credentials.");
    }
}
