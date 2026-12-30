using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Xunit;
using YMo_BE.DTOs;
using YMo_BE.Enums;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class DriverHttpTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact] public async Task HealthReturnsUnavailableWhenDatabaseCannotBeReached()
    {
        await using var server = await ApiProcess.StartAsync("Host=127.0.0.1;Port=1;Database=unavailable;Username=health_test;Timeout=1;Pooling=false");
        var response = await server.Client.GetAsync("health");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync());
    }

    [Fact] public async Task AuthenticationOnboardingReviewAndUnconfiguredFaceProviderWorkOverHttp()
    {
        await using var server = await ApiProcess.StartAsync(postgres.ConnectionString);
        var client = server.Client;
        var health = await client.GetAsync("health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal("Healthy", await health.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("api/driver/sessions/current")).StatusCode);
        const string password = "Test-only-password-123!";
        var username = $"{Guid.NewGuid():N}@example.test";
        var registered = await client.PostAsJsonAsync("api/driver/auth/register", new RegisterDriverRequest { Username = username.ToUpperInvariant(), Password = password });
        registered.EnsureSuccessStatusCode(); var auth = (await registered.Content.ReadFromJsonAsync<DriverAuthResponse>())!;
        Assert.Equal(DriverStatus.Draft, auth.Status); client.DefaultRequestHeaders.Authorization = new("Bearer", auth.AccessToken);
        var current = await client.GetAsync("api/driver/sessions/current"); Assert.Equal(HttpStatusCode.NoContent, current.StatusCode);
        Assert.Contains("no-store", current.Headers.CacheControl!.ToString());
        var profile = (await client.GetFromJsonAsync<DriverOnboardingResponse>("api/driver/profile"))!;
        Assert.Equal(auth.DriverId, profile.Profile.Id); Assert.False(profile.Profile.IsOnline);
        var overposting = await client.PutAsJsonAsync("api/driver/profile", new { fullName = "Test", status = 3, isOnline = true });
        Assert.Equal(HttpStatusCode.BadRequest, overposting.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"api/admin/drivers/{auth.DriverId}")).StatusCode);
        var key = $"drivers/{auth.DriverId:D}/documents/http-test.png";
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        (await client.PutAsJsonAsync("api/driver/profile", new DriverProfileInput { FullName = "Nguyen Van A", AvatarUrl = "https://example.test/avatar.png",
            DateOfBirth = new(1995, 1, 1), Gender = Gender.Male, OperatingArea = "Ho Chi Minh" })).EnsureSuccessStatusCode();
        var vehicleResponse = await client.PutAsJsonAsync("api/driver/profile/vehicle", new DriverVehicleInput { VehicleType = VehicleType.Motorcycle,
            Brand = "Honda", Color = "Black", LicensePlate = "59A1-12345", SeatCount = 2 });
        vehicleResponse.EnsureSuccessStatusCode(); var vehicle = (await vehicleResponse.Content.ReadFromJsonAsync<DriverVehicleResponse>())!;
        (await client.PutAsJsonAsync("api/driver/profile/documents/personal", new PersonalDocumentsInput {
            IdentityCard = new() { Number = "test-identity", FullName = "Nguyen Van A", DateOfBirth = new(1995, 1, 1), Address = "Test address",
                IssuedDate = today.AddYears(-1), ExpiryDate = today.AddYears(5), FrontImageUrl = key, BackImageUrl = key },
            DrivingLicense = new() { LicenseNumber = "test-license", LicenseClass = "A1", IssuedDate = today.AddYears(-1), ExpiryDate = today.AddYears(5), FrontImageUrl = key, BackImageUrl = key },
            Contract = new() { ContractNumber = "test-contract", Version = "1.0", FileUrl = key, IsAccepted = true }
        })).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync("api/driver/profile/documents/vehicle", new VehicleDocumentsInput { VehicleRegistration = new() {
            RegistrationNumber = "test-registration", OwnerName = "Nguyen Van A", LicensePlate = "59A1-12345", EngineNumber = "engine",
            ChassisNumber = "chassis", IssuedDate = today.AddYears(-1), FrontImageUrl = key, BackImageUrl = key
        } })).EnsureSuccessStatusCode();
        (await client.PostAsync("api/driver/profile/submit", null)).EnsureSuccessStatusCode();
        var eligibility = await client.PostAsJsonAsync("api/driver/sessions/eligibility", new EligibilityRequest(vehicle.Id));
        eligibility.EnsureSuccessStatusCode();
        Assert.False((await eligibility.Content.ReadFromJsonAsync<EligibilityResponse>())!.Eligible);
        client.DefaultRequestHeaders.Authorization = new("Bearer", server.AdminToken());
        foreach (var kind in new[] { DriverDocumentKind.IdentityCard, DriverDocumentKind.DrivingLicense, DriverDocumentKind.VehicleRegistration })
        {
            var review = await client.PostAsJsonAsync($"api/admin/drivers/{auth.DriverId}/documents/review", new ReviewDocumentRequest(kind, DocumentStatus.Approved, null));
            Assert.True(review.IsSuccessStatusCode, $"Review {kind}: {review.StatusCode}; {server.Errors}");
        }
        (await client.PostAsJsonAsync($"api/admin/drivers/{auth.DriverId}/vehicle/review", new ReviewVehicleRequest(VehicleStatus.Approved))).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"api/admin/drivers/{auth.DriverId}/review", new ReviewDriverRequest(DriverStatus.Active))).EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Authorization = new("Bearer", auth.AccessToken);
        eligibility = await client.PostAsJsonAsync("api/driver/sessions/eligibility", new EligibilityRequest(vehicle.Id));
        eligibility.EnsureSuccessStatusCode();
        var ready = (await eligibility.Content.ReadFromJsonAsync<EligibilityResponse>())!; Assert.True(ready.Eligible);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("api/driver/sessions/verify-face", new { requestId = ready.RequestId })).StatusCode);
        var verified = await client.PostAsJsonAsync("api/driver/sessions/verify-face", new FaceVerificationRequest(ready.RequestId!.Value, "opaque-provider-token"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, verified.StatusCode);
        Assert.Equal("FACE_PROVIDER_UNAVAILABLE", JsonDocument.Parse(await verified.Content.ReadAsStringAsync()).RootElement.GetProperty("code").GetString());
        var spoof = await client.PostAsJsonAsync("api/driver/sessions/start", new { requestId = ready.RequestId, faceMatched = true, livenessPassed = true, driverId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, spoof.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"api/driver/sessions/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("api/driver/sessions?pageSize=101")).StatusCode);
        await using var db = postgres.Context(); var stored = await db.DriverAccounts.SingleAsync(x => x.Username == username);
        Assert.NotEqual(password, stored.PasswordHash); Assert.True(BCrypt.Net.BCrypt.Verify(password, stored.PasswordHash));
        Assert.False(await db.DriverSessions.AnyAsync(x => x.DriverId == auth.DriverId));
        var login = await client.PostAsJsonAsync("api/driver/auth/login", new LoginDriverRequest { Username = username, Password = password,
            Device = new() { DeviceId = "http-test-device", Platform = "Android" } });
        login.EnsureSuccessStatusCode(); db.ChangeTracker.Clear(); stored = await db.DriverAccounts.SingleAsync(x => x.Username == username);
        Assert.NotNull(stored.LastLoginAt); Assert.Equal("http-test-device", stored.LastLoginDevice!.DeviceId); Assert.NotNull(stored.LastLoginDevice.IPAddress);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("api/driver/auth/login", new LoginDriverRequest { Username = username, Password = "wrong-password" })).StatusCode);
    }

    [Fact] public async Task JwtSignaturesAudienceAndAdminRolesAreEnforced()
    {
        await using var server = await ApiProcess.StartAsync(postgres.ConnectionString);
        var client = server.Client;
        client.DefaultRequestHeaders.Authorization = new("Bearer", server.AdminToken(role: "Driver"));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"api/admin/drivers/{Guid.NewGuid()}")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", server.AdminToken());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("api/driver/sessions/current")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", server.AdminToken(useWrongKey: true));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"api/admin/drivers/{Guid.NewGuid()}")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", "invalid.jwt.value");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("api/driver/profile")).StatusCode);
    }
}

internal sealed class ApiProcess : IAsyncDisposable
{
    private readonly Process process;
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> errors = new();
    public string Errors => string.Join(Environment.NewLine, errors);
    private readonly string adminKey = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
    public HttpClient Client { get; }
    private ApiProcess(Process process, HttpClient client) { this.process = process; Client = client; }
    public static async Task<ApiProcess> StartAsync(string connection, string? storageRoot = null)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop();
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(typeof(Program).Assembly.Location);
        start.Environment["ConnectionStrings__DefaultConnection"] = connection;
        start.Environment["FileStorage__Provider"] = "Local";
        start.Environment["DriverFace__Provider"] = "Unavailable";
        if (storageRoot is not null) start.Environment["FileStorage__RootPath"] = storageRoot;
        start.Environment["DriverJwt__SigningKey"] = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        start.Environment["AdminJwt__Issuer"] = "ymo-backend";
        start.Environment["AdminJwt__Audience"] = "ymo-driver-admin";
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        start.Environment["ASPNETCORE_URLS"] = $"http://127.0.0.1:{port}";
        start.Environment["Logging__LogLevel__Default"] = "Warning";
        // Sandboxed Windows tests cannot write to the machine's Event Log.
        start.Environment["Logging__EventLog__LogLevel__Default"] = "None";
        start.Environment["Cors__AllowedOrigins__1"] = "http://localhost:8081";
        start.Environment["Cors__AllowedOrigins__2"] = "http://localhost:8081";
        start.Environment["Cors__AllowedOrigins__3"] = "http://localhost:8081";
        start.Environment["Cors__AllowedOrigins__4"] = "http://localhost:8081";
        var process = new Process { StartInfo = start };
        var server = new ApiProcess(process, new() { BaseAddress = new($"http://127.0.0.1:{port}/"), Timeout = TimeSpan.FromSeconds(15) });
        start.Environment["AdminJwt__SigningKey"] = server.adminKey;
        try
        {
            process.Start();
            // Capture bounded warning/error diagnostics; API logging never includes tokens or request bodies.
            void Capture(object _, DataReceivedEventArgs args) { if (args.Data is { } line) { server.errors.Enqueue(line); while (server.errors.Count > 60) server.errors.TryDequeue(out var ignored); } }
            process.OutputDataReceived += Capture; process.ErrorDataReceived += Capture;
            process.BeginOutputReadLine(); process.BeginErrorReadLine();
            for (var attempt = 0; attempt < 100; attempt++)
            {
                if (process.HasExited) throw new InvalidOperationException($"Test API exited with code {process.ExitCode}.");
                try { using var response = await server.Client.GetAsync("swagger/v1/swagger.json"); if (response.IsSuccessStatusCode) return server; }
                catch (HttpRequestException) { }
                await Task.Delay(100);
            }
            throw new TimeoutException("Test API did not become ready.");
        }
        catch { await server.DisposeAsync(); throw; }
    }
    public string AdminToken(string role = "YMoAdmin", bool useWrongKey = false)
    {
        var jwt = new JwtSecurityToken("ymo-backend", "ymo-driver-admin", [new Claim("role", role)], DateTime.UtcNow.AddSeconds(-1), DateTime.UtcNow.AddMinutes(5),
            new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(useWrongKey ? new string('x', 64) : adminKey)), SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(jwt);
    }
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        if (process.Id != 0 && !process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
        process.Dispose();
    }
}
