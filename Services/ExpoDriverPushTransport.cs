using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace YMo_BE.Services;

public sealed record DriverPushMessage(string Token, string Title, string Body, Guid NotificationId, Guid DriverId);
public sealed record DriverPushResult(bool Success, string? TicketId = null, string? ErrorCode = null, bool Retryable = false);
public interface IDriverPushTransport
{
    Task<DriverPushResult> SendAsync(DriverPushMessage message, CancellationToken ct);
    Task<DriverPushResult> ReceiptAsync(string ticketId, CancellationToken ct);
}
public sealed class ExpoDriverPushTransport(HttpClient http, IOptions<DriverPushOptions> options) : IDriverPushTransport
{
    public const string ChannelId = "driver_notifications_v1";
    public const string Sound = "driver_notification.mp3";
    public Task<DriverPushResult> SendAsync(DriverPushMessage message, CancellationToken ct) => PostAsync("send", new {
        to = message.Token, title = message.Title, body = message.Body[..Math.Min(400, message.Body.Length)], sound = Sound,
        channelId = ChannelId, priority = "high", ttl = 600, tag = message.NotificationId.ToString("D"), collapseId = message.NotificationId.ToString("D"),
        data = new {notificationId = message.NotificationId, driverId = message.DriverId}
    }, null, ct);
    public Task<DriverPushResult> ReceiptAsync(string ticketId, CancellationToken ct) => PostAsync("getReceipts", new {ids = new[] {ticketId}}, ticketId, ct);
    private async Task<DriverPushResult> PostAsync(string action, object payload, string? ticket, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://exp.host/--/api/v2/push/" + action) {Content = JsonContent.Create(payload)};
            if (!string.IsNullOrWhiteSpace(options.Value.AccessToken)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Value.AccessToken);
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) return new(false, ErrorCode: "Http" + (int)response.StatusCode,
                Retryable: response.StatusCode == System.Net.HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500);
            using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            if (!json.RootElement.TryGetProperty("data", out var data)) return new(false, ErrorCode: "InvalidResponse", Retryable: true);
            if (ticket is not null)
            {
                if (!data.TryGetProperty(ticket, out data)) return new(false, ErrorCode: "ReceiptPending", Retryable: true);
            }
            else if (data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0) data = data[0];
            if (data.TryGetProperty("status", out var status) && status.GetString() == "ok")
            {
                var id = data.TryGetProperty("id", out var receipt) ? receipt.GetString() : null;
                return ticket is not null || !string.IsNullOrWhiteSpace(id) && id.Length <= 200
                    ? new(true, id) : new(false, ErrorCode: "InvalidTicket", Retryable: true);
            }
            var code = data.TryGetProperty("details", out var details) && details.TryGetProperty("error", out var error) ? error.GetString() : "PushRejected";
            // Retain only known provider codes, never raw messages that can contain device tokens.
            code = code is "DeviceNotRegistered" or "MessageTooBig" or "MessageRateExceeded" or "InvalidCredentials" or "MismatchSenderId" ? code : "PushRejected";
            return new(false, ErrorCode: code, Retryable: code == "MessageRateExceeded");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) {return new(false, ErrorCode: "Timeout", Retryable: true);}
        catch (HttpRequestException) {return new(false, ErrorCode: "Network", Retryable: true);}
        catch (JsonException) {return new(false, ErrorCode: "InvalidResponse", Retryable: true);}
        catch (InvalidOperationException) {return new(false, ErrorCode: "InvalidResponse", Retryable: true);}
    }
}
