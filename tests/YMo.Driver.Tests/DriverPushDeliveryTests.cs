using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;
using YMo_BE.Entities;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class DriverPushDeliveryTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private sealed class Transport : IDriverPushTransport
    {
        public int Sends, Receipts;
        public DriverPushResult SendResult = new(true, "ticket-id");
        public Task<DriverPushResult> SendAsync(DriverPushMessage message, CancellationToken ct) {Sends++; return Task.FromResult(SendResult);}
        public Task<DriverPushResult> ReceiptAsync(string ticketId, CancellationToken ct) {Receipts++; return Task.FromResult(new DriverPushResult(true));}
    }
    private async Task<(Guid AccountId, Guid DeviceId, TestClock Clock)> Setup()
    {
        var driver = await postgres.SeedAsync(); await using var db = postgres.Context();
        await db.DriverPushDevices.ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false));
        var clock = new TestClock(TestData.Now);
        var token = $"ExpoPushToken[{Guid.NewGuid():N}]";
        await new DriverPushService(db, clock).RegisterAsync(driver.Profile.Id, token, default);
        return (driver.Profile.AccountId, (await db.DriverPushDevices.SingleAsync(x => x.Token == token)).Id, clock);
    }
    private async Task<Guid> Notice(Guid account, DateTimeOffset time, bool read = false, bool deleted = false, bool expired = false)
    {
        await using var db = postgres.Context();
        var notice = new DriverNotification {DriverAccountId = account, Type = DriverNotificationType.System,
            Title = "Thông báo mới", Body = "Nội dung", CreatedAt = time, IdempotencyKey = Guid.NewGuid().ToString(),
            ReadAt = read ? time : null, DeletedAt = deleted ? time : null, ExpiresAt = expired ? time.AddSeconds(1) : null};
        db.DriverNotifications.Add(notice); await db.SaveChangesAsync(); return notice.Id;
    }
    [Fact] public async Task Only_fresh_unread_owned_notices_queue_and_read_changes_cannot_replay_deliveries()
    {
        var (account, device, clock) = await Setup();
        await Notice(account, clock.Now.AddMinutes(-1)); clock.Now = clock.Now.AddMinutes(1);
        var id = await Notice(account, clock.Now); await Notice(account, clock.Now, read: true); await Notice(account, clock.Now, deleted: true);
        await Notice(account, clock.Now.AddSeconds(-5), expired: true);
        var other = await postgres.SeedAsync(); await Notice(other.Profile.AccountId, clock.Now);
        await using var db = postgres.Context(); var transport = new Transport(); var worker = new DriverPushDeliveryService(db, transport, clock);
        Assert.Equal(1, await worker.QueueAsync(default)); Assert.Equal(0, await worker.QueueAsync(default));
        await worker.ProcessAsync(default); Assert.Equal(1, transport.Sends);
        var row = await db.DriverPushDeliveries.SingleAsync(x => x.DeviceId == device);
        Assert.Equal(id, row.NotificationId); Assert.Equal(DriverPushStatus.AwaitingReceipt, row.Status);
        await db.DriverNotifications.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.PublishedAt, (DateTimeOffset?)null));
        Assert.Equal(0, await worker.QueueAsync(default));
        clock.Now = clock.Now.AddMinutes(16); await worker.ProcessAsync(default);
        Assert.Equal(1, transport.Sends); Assert.Equal(1, transport.Receipts); Assert.Equal(DriverPushStatus.Delivered, row.Status);
    }
    [Fact] public async Task Transient_send_failure_retries_and_invalid_token_is_disabled()
    {
        var (account, device, clock) = await Setup(); clock.Now = clock.Now.AddSeconds(1); await Notice(account, clock.Now);
        await using var db = postgres.Context(); var transport = new Transport {SendResult = new(false, ErrorCode: "Network", Retryable: true)};
        var worker = new DriverPushDeliveryService(db, transport, clock); await worker.ProcessAsync(default);
        var row = await db.DriverPushDeliveries.SingleAsync(x => x.DeviceId == device);
        Assert.Equal(DriverPushStatus.Pending, row.Status); Assert.True(row.NextAttemptAt > clock.Now);
        await worker.ProcessAsync(default); Assert.Equal(1, transport.Sends);
        clock.Now = clock.Now.AddMinutes(10); transport.SendResult = new(false, ErrorCode: "DeviceNotRegistered"); await worker.ProcessAsync(default);
        Assert.Equal(DriverPushStatus.Failed, row.Status);
        Assert.False((await db.DriverPushDevices.AsNoTracking().SingleAsync(x => x.Id == device)).IsActive);
    }
    [Fact] public async Task Revoked_device_is_skipped_before_network_send()
    {
        var (account, device, clock) = await Setup(); clock.Now = clock.Now.AddSeconds(1); await Notice(account, clock.Now);
        await using var db = postgres.Context(); var transport = new Transport(); var worker = new DriverPushDeliveryService(db, transport, clock);
        await worker.QueueAsync(default);
        await db.DriverPushDevices.Where(x => x.Id == device).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false));
        await worker.ProcessAsync(default); Assert.Equal(0, transport.Sends);
        Assert.Equal(DriverPushStatus.Skipped, (await db.DriverPushDeliveries.SingleAsync(x => x.DeviceId == device)).Status);
    }
    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => send(request);}
    [Fact] public async Task Expo_payload_uses_native_channel_sound_and_stable_tag_then_consumes_receipt()
    {
        var id = Guid.NewGuid(); var driver = Guid.NewGuid(); var calls = 0;
        using var http = new HttpClient(new Handler(async request => {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync()); calls++;
            if (calls == 1)
            {
                Assert.Equal(ExpoDriverPushTransport.ChannelId, body.RootElement.GetProperty("channelId").GetString());
                Assert.Equal("driver_notification.mp3", body.RootElement.GetProperty("sound").GetString());
                Assert.Equal(id.ToString(), body.RootElement.GetProperty("tag").GetString());
                Assert.Equal(driver, body.RootElement.GetProperty("data").GetProperty("driverId").GetGuid());
            }
            return new HttpResponseMessage(HttpStatusCode.OK) {Content = new StringContent(calls == 1
                ? "{\"data\":{\"status\":\"ok\",\"id\":\"ticket\"}}" : "{\"data\":{\"ticket\":{\"status\":\"ok\"}}}", Encoding.UTF8, "application/json")};
        }));
        var transport = new ExpoDriverPushTransport(http, Options.Create(new DriverPushOptions()));
        Assert.Equal("ticket", (await transport.SendAsync(new("ExpoPushToken[test]", "Title", "Body", id, driver), default)).TicketId);
        Assert.True((await transport.ReceiptAsync("ticket", default)).Success);
    }
}
