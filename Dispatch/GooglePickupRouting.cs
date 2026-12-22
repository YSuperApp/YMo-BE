using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using YMo_BE.Enums;
using YMo_BE.Helpers;

namespace YMo_BE.Dispatch;

public sealed class GooglePickupRouting(HttpClient http, IOptions<DispatchOptions> settings) : IPickupRouting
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
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > 262144) throw Unavailable();
            await using var source = await response.Content.ReadAsStreamAsync(ct); using var buffer = new MemoryStream();
            var chunk = new byte[8192]; int count;
            while ((count = await source.ReadAsync(chunk, ct)) > 0)
            { if (buffer.Length + count > 262144) throw Unavailable(); await buffer.WriteAsync(chunk.AsMemory(0, count), ct); }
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
        { throw Unavailable(); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw Unavailable(); }
    }
    private static BusinessException Unavailable() => new("ROUTING_UNAVAILABLE", "Dịch vụ tính đường đi chưa sẵn sàng. Vui lòng thử lại.", 503);
}
