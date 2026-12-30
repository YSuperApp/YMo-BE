using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using YMo_BE.Enums;
using YMo_BE.Dispatch;
using Xunit;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Helpers;
using YMo_BE.Repositories;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class DriverNotificationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private DriverNotificationService Service(YMo_BE.Data.AppDbContext db) => new(new DriverNotificationRepository(db), new QuietEvents(), TimeProvider.System);

    [Fact]
    public async Task Owner_scoped_reads_mutations_and_read_all_include_unloaded_pages()
    {
        var driver = await postgres.SeedAsync(); var other = await postgres.SeedAsync();
        await using var db = postgres.Context(); var service = Service(db);
        for (var i = 0; i < 3; i++) await service.SendAsync(driver.Profile.Id, new() { RequestId = Guid.NewGuid(), Type = DriverNotificationType.System, Title = $"Notice {i}", Body = "Body" }, default);
        var first = await service.ListAsync(driver.Profile.Id, new() { PageSize = 2 }, default);
        Assert.Equal(2, first.Items.Count); Assert.Equal(3, first.UnreadCount); Assert.True(first.HasMore);
        Assert.Empty((await service.ListAsync(other.Profile.Id, new(), default)).Items);
        var id = first.Items[0].Id;
        var denied = await Assert.ThrowsAsync<BusinessException>(() => service.ReadAsync(other.Profile.Id, id, default));
        Assert.Equal(404, denied.StatusCode);
        await Assert.ThrowsAsync<BusinessException>(() => service.SetReadAsync(other.Profile.Id, id, true, default));
        await Assert.ThrowsAsync<BusinessException>(() => service.DeleteAsync(other.Profile.Id, id, default));
        await service.ReadAllAsync(driver.Profile.Id, default);
        Assert.Equal(0, await service.UnreadCountAsync(driver.Profile.Id, default));
        await service.SetReadAsync(driver.Profile.Id, id, false, default);
        Assert.Single((await service.ListAsync(driver.Profile.Id, new() { UnreadOnly = true }, default)).Items);
        await service.DeleteAsync(driver.Profile.Id, id, default);
        Assert.Equal(2, (await service.ListAsync(driver.Profile.Id, new(), default)).TotalCount);
    }

    [Fact]
    public async Task Replayed_send_is_deduplicated_and_conflicting_payload_is_rejected()
    {
        var driver = await postgres.SeedAsync(); await using var db = postgres.Context(); var service = Service(db);
        var input = new SendDriverNotificationInput { RequestId = Guid.NewGuid(), Type = DriverNotificationType.Policy, Title = "Policy", Body = "Details", ExpiresAt = DateTimeOffset.UtcNow.AddDays(1).ToOffset(TimeSpan.FromHours(7)) };
        var first = await service.SendAsync(driver.Profile.Id, input, default);
        Assert.Equal(TimeSpan.Zero, first.ExpiresAt!.Value.Offset);
        Assert.Equal(first.Id, (await service.SendAsync(driver.Profile.Id, input, default)).Id);
        input.Body = "Different";
        Assert.Equal(409, (await Assert.ThrowsAsync<BusinessException>(() => service.SendAsync(driver.Profile.Id, input, default))).StatusCode);
        Assert.Single(await db.DriverNotifications.Where(x => x.DriverAccountId == driver.Profile.AccountId).ToArrayAsync());
    }

    [Fact]
    public async Task Domain_notice_rolls_back_with_business_transaction()
    {
        var driver = await postgres.SeedAsync(); await using var db = postgres.Context();
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            db.DriverNotifications.Add(new() { DriverAccountId = driver.Profile.AccountId, Type = DriverNotificationType.Profile, Title = "Review", Body = "Updated", CreatedAt = DateTimeOffset.UtcNow, IdempotencyKey = Guid.NewGuid().ToString() });
            await db.SaveChangesAsync(); await tx.RollbackAsync();
        }
        Assert.Empty(await db.DriverNotifications.Where(x => x.DriverAccountId == driver.Profile.AccountId).ToArrayAsync());
    }

    private sealed class QuietEvents : IDriverNotificationEvents
    {
        public Task ChangedAsync(Guid driverId, CancellationToken ct) => Task.CompletedTask;
    }

    [Fact]
    public async Task Publisher_failure_keeps_committed_notice_queued_and_read_changes_requeue_it()
    {
        var driver = await postgres.SeedAsync(); await using var db = postgres.Context(); var service = Service(db);
        var notice = await service.SendAsync(driver.Profile.Id, new() {RequestId = Guid.NewGuid(), Title = "Delivery", Body = "Body"}, default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => DriverNotificationPublisher.PublishBatchAsync(db, new BrokenEvents(), default));
        db.ChangeTracker.Clear();
        Assert.Null((await db.DriverNotifications.FindAsync(notice.Id))!.PublishedAt);
        Assert.True(await DriverNotificationPublisher.PublishBatchAsync(db, new QuietEvents(), default) >= 1);
        db.ChangeTracker.Clear();
        Assert.NotNull((await db.DriverNotifications.FindAsync(notice.Id))!.PublishedAt);
        await service.SetReadAsync(driver.Profile.Id, notice.Id, true, default); db.ChangeTracker.Clear();
        Assert.Null((await db.DriverNotifications.FindAsync(notice.Id))!.PublishedAt);
    }

    [Fact]
    public async Task Profile_transition_produces_one_notice_and_failed_business_action_produces_none()
    {
        var driver = await postgres.SeedAsync(); await using var db = postgres.Context(); var repository = new DriverRepository(db);
        await repository.WithDriverLockAsync(driver.Profile.Id, d => {d.Profile.Status = DriverStatus.RequiresUpdate; return Task.FromResult(0);}, default);
        await repository.WithDriverLockAsync(driver.Profile.Id, d => {d.Profile.Status = DriverStatus.RequiresUpdate; return Task.FromResult(0);}, default);
        Assert.Single(await db.DriverNotifications.Where(x => x.DriverAccountId == driver.Profile.AccountId).ToArrayAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.WithDriverLockAsync<int>(driver.Profile.Id, d => {
            d.Profile.Status = DriverStatus.Suspended; throw new InvalidOperationException("Business failure");
        }, default));
        Assert.Single(await db.DriverNotifications.AsNoTracking().Where(x => x.DriverAccountId == driver.Profile.AccountId).ToArrayAsync());
    }

    [Fact]
    public async Task Http_authorization_crud_and_websocket_delivery_work_end_to_end()
    {
        await using var server = await ApiProcess.StartAsync(postgres.ConnectionString);
        var client = server.Client;
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("api/driver/notifications")).StatusCode);
        var register = await client.PostAsJsonAsync("api/driver/auth/register", new RegisterDriverRequest {Username = $"{Guid.NewGuid():N}@example.test", Password = "Test-only-password-123!"});
        register.EnsureSuccessStatusCode(); var auth = (await register.Content.ReadFromJsonAsync<DriverAuthResponse>())!;
        using var socket = new ClientWebSocket();
        var address = new UriBuilder(client.BaseAddress!) {Scheme = "ws", Path = "/hubs/driver-sessions", Query = $"access_token={Uri.EscapeDataString(auth.AccessToken)}"};
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await socket.ConnectAsync(address.Uri, timeout.Token);
        await socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes("{\"protocol\":\"json\",\"version\":1}\u001e")), WebSocketMessageType.Text, true, timeout.Token);
        var buffer = new byte[4096];
        var handshake = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
        Assert.Contains("{}", Encoding.UTF8.GetString(buffer, 0, handshake.Count));
        client.DefaultRequestHeaders.Authorization = new("Bearer", auth.AccessToken);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("api/driver/notifications?pageSize=1000")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync($"api/admin/drivers/{auth.DriverId}/notifications", new SendDriverNotificationInput {RequestId = Guid.NewGuid(), Title = "Forbidden", Body = "Body"})).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", server.AdminToken());
        var sent = await client.PostAsJsonAsync($"api/admin/drivers/{auth.DriverId}/notifications", new SendDriverNotificationInput {RequestId = Guid.NewGuid(), Title = "Realtime", Body = "Live notification"});
        sent.EnsureSuccessStatusCode(); var notice = (await sent.Content.ReadFromJsonAsync<DriverNotificationResponse>())!;
        var received = new StringBuilder();
        while (!received.ToString().Contains("NotificationsChanged"))
        {
            var frame = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
            Assert.NotEqual(WebSocketMessageType.Close, frame.MessageType); received.Append(Encoding.UTF8.GetString(buffer, 0, frame.Count));
        }
        client.DefaultRequestHeaders.Authorization = new("Bearer", auth.AccessToken);
        Assert.Equal(notice.Id, (await client.GetFromJsonAsync<DriverNotificationResponse>($"api/driver/notifications/{notice.Id}"))!.Id);
        (await client.PutAsJsonAsync($"api/driver/notifications/{notice.Id}/read", new {isRead = true})).EnsureSuccessStatusCode();
        Assert.Equal(0, (await client.GetFromJsonAsync<NotificationUnreadCount>("api/driver/notifications/unread-count"))!.UnreadCount);
        (await client.DeleteAsync($"api/driver/notifications/{notice.Id}")).EnsureSuccessStatusCode();
        (await client.DeleteAsync($"api/driver/notifications/{notice.Id}")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"api/driver/notifications/{notice.Id}")).StatusCode);
    }

    private sealed class BrokenEvents : IDriverNotificationEvents
    {
        public Task ChangedAsync(Guid driverId, CancellationToken ct) => throw new InvalidOperationException("Transport unavailable");
    }

    [Fact]
    public async Task Completed_trip_creates_one_linked_notice_even_when_completion_is_retried()
    {
        var h = new DispatchTestHarness(postgres); var driver = await h.Online(); var trip = await h.Book();
        var offer = (await h.Run(s => s.TryOfferAsync(trip.Id, new(driver.DriverId, 120, 700), default)))!;
        await h.Run(s => s.AcceptAsync(driver.DriverId, offer.Id, default));
        await h.Run(s => s.TransitionAsync(driver.DriverId, trip.Id, DispatchTripStatus.Arrived, default));
        await h.Run(s => s.TransitionAsync(driver.DriverId, trip.Id, DispatchTripStatus.InProgress, default));
        for (var i = 0; i < 2; i++) await h.Run(s => s.TransitionAsync(driver.DriverId, trip.Id, DispatchTripStatus.Completed, default));
        await using var db = postgres.Context();
        var notice = Assert.Single(await db.DriverNotifications.Where(x => x.TripId == trip.Id).ToArrayAsync());
        Assert.Equal(DriverNotificationType.Trip, notice.Type); Assert.Null(notice.ReadAt);
        Assert.Equal((await db.DriverProfiles.FindAsync(driver.DriverId))!.AccountId, notice.DriverAccountId);
    }
}
