using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Xunit;
using YMo_BE.Dispatch;
using YMo_BE.DTOs;
using YMo_BE.Entities;

namespace YMo.Driver.Tests;

public sealed class DispatchHttpTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact] public async Task AuthenticatedDispatchInvalidationTravelsOverRealSignalRWebSocket()
    {
        await using var server = await ApiProcess.StartAsync(postgres.ConnectionString);
        var client = server.Client;
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("api/driver/dispatch/state")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("api/customer/trips", new {})).StatusCode);
        var register = await client.PostAsJsonAsync("api/driver/auth/register", new RegisterDriverRequest {Username = $"{Guid.NewGuid():N}@example.test", Password = "Test-only-password-123!"});
        register.EnsureSuccessStatusCode(); var auth = (await register.Content.ReadFromJsonAsync<DriverAuthResponse>())!;
        client.DefaultRequestHeaders.Authorization = new("Bearer", auth.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("api/customer/trips", new {})).StatusCode);
        var state = await client.GetFromJsonAsync<DriverDispatchState>("api/driver/dispatch/state"); Assert.False(state!.Enabled);
        var now = DateTimeOffset.UtcNow; var sessionId = Guid.NewGuid(); var trip = DispatchDatabaseTests.Trip();
        trip.CreatedAt = now; trip.DispatchAt = now; trip.NextAttemptAt = now; trip.SearchUntil = now.AddMinutes(3);
        trip.Assignments.Add(new TripAssignment {TripId=trip.Id, DriverId=auth.DriverId, DriverSessionId=sessionId,
            AcceptedAt=now, UpdatedAt=now}); trip.Status = DispatchTripStatus.Assigned;
        await using (var db = postgres.Context())
        {
            db.DriverSessions.Add(new DriverSession {Id = sessionId, DriverId = auth.DriverId, StartedAt = now,
                VerificationResult = new() {ReferenceId = "test-proof", VerifiedAt = now, FaceMatched = true, LivenessPassed = true}});
            db.DispatchTrips.Add(trip); await db.SaveChangesAsync();
        }
        var negotiate = await client.PostAsync("hubs/driver-sessions/negotiate?negotiateVersion=1", new StringContent(""));
        negotiate.EnsureSuccessStatusCode();
        using var negotiation = JsonDocument.Parse(await negotiate.Content.ReadAsStringAsync());
        var token = negotiation.RootElement.GetProperty("connectionToken").GetString()!;
        var uri = new UriBuilder(new Uri(client.BaseAddress!, "hubs/driver-sessions")) {Scheme = "ws", Query = "id=" + Uri.EscapeDataString(token)}.Uri;
        using var socket = new ClientWebSocket(); socket.Options.SetRequestHeader("Authorization", "Bearer " + auth.AccessToken);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await socket.ConnectAsync(uri, deadline.Token);
        await socket.SendAsync(Encoding.UTF8.GetBytes("{\"protocol\":\"json\",\"version\":1}\u001e"), WebSocketMessageType.Text, true, deadline.Token);
        async Task<string> Read()
        {
            var bytes = new byte[8192]; var text = new StringBuilder();
            do {var received = await socket.ReceiveAsync(bytes, deadline.Token); text.Append(Encoding.UTF8.GetString(bytes, 0, received.Count));}
            while (!text.ToString().Contains('\u001e'));
            return text.ToString();
        }
        Assert.Contains("{}", await Read());
        (await client.PostAsync($"api/driver/dispatch/trips/{trip.Id}/arrive", null)).EnsureSuccessStatusCode();
        Assert.Contains("DispatchChanged", await Read());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.DeleteAsync($"api/driver/dispatch/location?sessionId={sessionId}")).StatusCode);
    }
}
