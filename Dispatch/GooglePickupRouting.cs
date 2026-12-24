using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using YMo_BE.Enums;
using YMo_BE.Helpers;

namespace YMo_BE.Dispatch;

public sealed class GooglePickupRouting(HttpClient http, IOptions<DispatchOptions> settings,
    ILogger<GooglePickupRouting>? logger = null) : IPickupRouting
{
    public async Task<IReadOnlyList<PickupRoute>> RoutesAsync(IReadOnlyList<DriverPresence> drivers, DispatchTrip trip, CancellationToken ct)
    {
        if (drivers.Count == 0) return [];
        if (drivers.Count > settings.Value.MaxCandidates || string.IsNullOrWhiteSpace(settings.Value.GoogleRoutesApiKey)) throw Unavailable();
        static object Location(double latitude, double longitude) => new { location = new { latLng = new { latitude, longitude } } };
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://routes.googleapis.com/distanceMatrix/v2:computeRouteMatrix");
        request.Headers.Add("X-Goog-Api-Key", settings.Value.GoogleRoutesApiKey);
        request.Headers.Add("X-Goog-FieldMask", "originIndex,destinationIndex,status,condition,distanceMeters,duration");
        request.Content = JsonContent.Create(new {
            origins = drivers.Select(d => new { waypoint = Location(d.Latitude, d.Longitude) }),
            destinations = new[] { new { waypoint = Location(trip.PickupLatitude, trip.PickupLongitude) } },
            travelMode = trip.VehicleType == VehicleType.Motorcycle ? "TWO_WHEELER" : "DRIVE", routingPreference = "TRAFFIC_AWARE"
        });
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (response.Content.Headers.ContentLength > 262144) throw Unavailable();
            await using var source = await response.Content.ReadAsStreamAsync(ct); using var buffer = new MemoryStream();
            var chunk = new byte[8192]; int count;
            while ((count = await source.ReadAsync(chunk, ct)) > 0)
            { if (buffer.Length + count > 262144) throw Unavailable(); await buffer.WriteAsync(chunk.AsMemory(0, count), ct); }
            if (!response.IsSuccessStatusCode)
            {
                var category = "UPSTREAM_REJECTED";
                try
                {
                    using var error = JsonDocument.Parse(buffer.ToArray());
                    category = FailureCategory(error.RootElement);
                }
                catch (JsonException) { /* An upstream error body need not contain JSON. */ }
                logger?.LogWarning("Pickup routing failed: Category={Category} HttpStatus={HttpStatus}", category, (int)response.StatusCode);
                throw Unavailable();
            }
            using var document = JsonDocument.Parse(buffer.ToArray());
            if (document.RootElement.ValueKind != JsonValueKind.Array || document.RootElement.GetArrayLength() > drivers.Count) throw Unavailable();
            List<PickupRoute> routes = []; HashSet<int> seen = [];
            foreach (var element in document.RootElement.EnumerateArray())
            {
                var index = element.TryGetProperty("originIndex", out var origin) ? origin.GetInt32() : 0;
                var destination = element.TryGetProperty("destinationIndex", out var dest) ? dest.GetInt32() : 0;
                if (index < 0 || index >= drivers.Count || destination != 0 || !seen.Add(index)) throw Unavailable();
                if (element.TryGetProperty("status", out var status) && status.TryGetProperty("code", out var code) && code.GetInt32() != 0) continue;
                if (!element.TryGetProperty("condition", out var condition) || condition.GetString() != "ROUTE_EXISTS") continue;
                var meters = element.TryGetProperty("distanceMeters", out var distance) ? distance.GetInt32() : 0;
                if (meters < 0 ||
                    !element.TryGetProperty("duration", out var duration) || duration.ValueKind != JsonValueKind.String) throw Unavailable();
                var text = duration.GetString()!;
                if (text.Length is < 2 or > 24 || !text.EndsWith('s') ||
                    !double.TryParse(text[..^1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds) ||
                    !double.IsFinite(seconds) || seconds is < 0 or > 86400) throw Unavailable();
                routes.Add(new(drivers[index].DriverId, (int)Math.Ceiling(seconds), meters));
            }
            return routes;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or FormatException or OverflowException)
        {
            logger?.LogWarning("Pickup routing failed: Category={Category}", ex is HttpRequestException ? "NETWORK_ERROR" : "INVALID_RESPONSE");
            throw Unavailable();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            logger?.LogWarning("Pickup routing failed: Category={Category}", "TIMEOUT");
            throw Unavailable();
        }
    }
    private static string FailureCategory(JsonElement root)
    {
        // Matrix failures can be wrapped in an array. Log only recognized reasons,
        // never provider messages or metadata, which may contain private values.
        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in root.EnumerateArray())
            {
                var category = FailureCategory(item);
                if (category != "UPSTREAM_REJECTED") return category;
            }
            return "UPSTREAM_REJECTED";
        }
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("error", out var error) || error.ValueKind != JsonValueKind.Object ||
            !error.TryGetProperty("details", out var details) || details.ValueKind != JsonValueKind.Array) return "UPSTREAM_REJECTED";
        foreach (var detail in details.EnumerateArray())
        {
            if (detail.ValueKind != JsonValueKind.Object || !detail.TryGetProperty("reason", out var reason) || reason.ValueKind != JsonValueKind.String) continue;
            var category = reason.GetString() switch {
                "ACCESS_DENIED" => "ACCESS_DENIED",
                "API_KEY_SERVICE_BLOCKED" => "API_NOT_ALLOWED",
                "SERVICE_DISABLED" => "API_DISABLED",
                "BILLING_DISABLED" => "BILLING_DISABLED",
                "API_KEY_INVALID" => "KEY_INVALID",
                "API_KEY_IP_ADDRESS_BLOCKED" => "SOURCE_IP_BLOCKED",
                "API_KEY_HTTP_REFERRER_BLOCKED" => "SOURCE_REFERRER_BLOCKED",
                "API_KEY_ANDROID_APP_BLOCKED" or "API_KEY_IOS_APP_BLOCKED" => "SOURCE_MOBILE_BLOCKED",
                _ => null,
            };
            if (category is not null) return category;
        }
        return "UPSTREAM_REJECTED";
    }
    private static BusinessException Unavailable() => new("ROUTING_UNAVAILABLE", "Dịch vụ tính đường đi chưa sẵn sàng. Vui lòng thử lại.", 503);
}
