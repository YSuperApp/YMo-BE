using Microsoft.EntityFrameworkCore;
using Xunit;
using YMo_BE.Helpers;
using YMo_BE.Services;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using YMo_BE.DTOs;

namespace YMo.Driver.Tests;

public sealed class DriverPushTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static string Token() => $"ExpoPushToken[{Guid.NewGuid():N}]";
    [Fact] public async Task Registration_is_idempotent_and_only_the_owner_can_revoke()
    {
        var d = await postgres.SeedAsync(); var other = await postgres.SeedAsync(); var token = Token();
        await using var db = postgres.Context(); var clock = new TestClock(TestData.Now); var service = new DriverPushService(db, clock);
        await service.RegisterAsync(d.Profile.Id, token, default); clock.Now = clock.Now.AddHours(1);
        await service.RegisterAsync(d.Profile.Id, token, default);
        var device = Assert.Single(await db.DriverPushDevices.AsNoTracking().Where(x => x.Token == token && x.IsActive).ToArrayAsync());
        Assert.Equal(TestData.Now, device.RegisteredAt); Assert.Equal(clock.Now, device.LastSeenAt);
        await service.RevokeAsync(other.Profile.Id, token, default);
        Assert.True((await db.DriverPushDevices.AsNoTracking().SingleAsync(x => x.Id == device.Id)).IsActive);
        await service.RevokeAsync(d.Profile.Id, token, default);
        Assert.False((await db.DriverPushDevices.AsNoTracking().SingleAsync(x => x.Id == device.Id)).IsActive);
    }
    [Fact] public async Task Switching_driver_revokes_the_old_enrollment_and_never_reuses_its_delivery_identity()
    {
        var d = await postgres.SeedAsync(); var other = await postgres.SeedAsync(); var token = Token();
        await using var db = postgres.Context(); var service = new DriverPushService(db, new TestClock(TestData.Now));
        await service.RegisterAsync(d.Profile.Id, token, default); await service.RegisterAsync(other.Profile.Id, token, default);
        var rows = await db.DriverPushDevices.AsNoTracking().Where(x => x.Token == token).ToArrayAsync();
        Assert.Equal(2, rows.Length); Assert.Equal(other.Profile.Id, Assert.Single(rows, x => x.IsActive).DriverId);
    }
    [Theory]
    [InlineData("")]
    [InlineData("bad-token")]
    public async Task Invalid_tokens_are_rejected(string token)
    {
        await using var db = postgres.Context();
        await Assert.ThrowsAsync<BusinessException>(() => new DriverPushService(db, TimeProvider.System).RegisterAsync(Guid.NewGuid(), token, default));
    }

    [Fact] public async Task Device_registration_HTTP_requires_auth_and_supports_idempotent_PUT_and_DELETE_body()
    {
        await using var server = await ApiProcess.StartAsync(postgres.ConnectionString); var client = server.Client;
        var token = Token();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync("api/driver/notifications/devices", new {token})).StatusCode);
        var response = await client.PostAsJsonAsync("api/driver/auth/register", new RegisterDriverRequest {
            Username = $"{Guid.NewGuid():N}@example.test", Password = "Test-only-password-123!"});
        response.EnsureSuccessStatusCode(); var auth = (await response.Content.ReadFromJsonAsync<DriverAuthResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("api/driver/notifications/devices", new {token = "invalid"})).StatusCode);
        for (var i = 0; i < 2; i++) Assert.Equal(HttpStatusCode.NoContent,
            (await client.PutAsJsonAsync("api/driver/notifications/devices", new {token})).StatusCode);
        await using var db = postgres.Context(); Assert.Equal(1, await db.DriverPushDevices.CountAsync(x => x.Token == token && x.IsActive));
        using var revoke = new HttpRequestMessage(HttpMethod.Delete, "api/driver/notifications/devices") {Content = JsonContent.Create(new {token})};
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(revoke)).StatusCode);
        Assert.False(await db.DriverPushDevices.AnyAsync(x => x.Token == token && x.IsActive));
    }
}
