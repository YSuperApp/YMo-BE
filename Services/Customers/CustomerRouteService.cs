using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;

namespace YMo_BE.Services.Customers;

public sealed class CustomerRouteService(HttpClient http, IOptions<CustomerPlacesOptions> settings,
    CustomerPlacesBudget budget, ILogger<CustomerRouteService>? logger = null)
{
    private const int MaxResponseBytes = 262144;
    public async Task<CustomerRouteResponse> PreviewAsync(CustomerRouteInput input, CancellationToken ct)
    {
        var origin = Normalize(input.Origin); var destination = Normalize(input.Destination);
        if (input.TravelMode is not ("DRIVE" or "TWO_WHEELER") ||
            (origin.Latitude.HasValue && destination.Latitude.HasValue && origin.Latitude == destination.Latitude && origin.Longitude == destination.Longitude) ||
            (origin.Address is not null && destination.Address is not null &&
            string.Equals(string.Join(' ', origin.Address.Split(' ', StringSplitOptions.RemoveEmptyEntries)),
                string.Join(' ', destination.Address.Split(' ', StringSplitOptions.RemoveEmptyEntries)), StringComparison.OrdinalIgnoreCase))) throw Invalid();
        if (!settings.Value.Enabled || string.IsNullOrWhiteSpace(settings.Value.ApiKey)) throw Unavailable();
        ct.ThrowIfCancellationRequested();
        // Share the existing Places process budget: enabling this preview does not increase the configured request cap.
        try { budget.Take(); } catch (BusinessException ex) when (ex.StatusCode == 429) { throw Limited(); }
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://routes.googleapis.com/directions/v2:computeRoutes");
        request.Headers.Add("X-Goog-Api-Key", settings.Value.ApiKey);
        request.Headers.Add("X-Goog-FieldMask", "routes.distanceMeters,routes.duration,routes.polyline.encodedPolyline");
        request.Content = JsonContent.Create(new {
            origin = ProviderWaypoint(origin), destination = ProviderWaypoint(destination),
            travelMode = input.TravelMode, routingPreference = "TRAFFIC_UNAWARE",
            languageCode = "vi", regionCode = "VN", units = "METRIC", computeAlternativeRoutes = false,
            polylineQuality = "OVERVIEW", polylineEncoding = "ENCODED_POLYLINE"
        });
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(8));
        var token = deadline.Token;
        try {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            if (response.StatusCode == HttpStatusCode.TooManyRequests) throw Limited();
            if (response.Content.Headers.ContentLength > MaxResponseBytes || response.Content.Headers.ContentType?.MediaType != "application/json")
                throw Unavailable();
            await using var stream = await response.Content.ReadAsStreamAsync(token);
            using var buffer = new MemoryStream();
            var chunk = new byte[8192]; int count;
            while ((count = await stream.ReadAsync(chunk, token)) > 0) {
                if (buffer.Length + count > MaxResponseBytes) throw Unavailable();
                await buffer.WriteAsync(chunk.AsMemory(0, count), token);
            }
            using var json = JsonDocument.Parse(buffer.ToArray());
            var root = json.RootElement;
            if (!response.IsSuccessStatusCode) {
                logger?.LogWarning("Customer route provider failure: Category={Category} HttpStatus={HttpStatus}",
                    CustomerPlacesDiagnostics.Category(root), (int)response.StatusCode);
                throw Unavailable();
            }
            if (root.ValueKind != JsonValueKind.Object || root.TryGetProperty("error", out _)) throw Unavailable();
            if (!root.TryGetProperty("routes", out var routes)) return new(null);
            if (routes.ValueKind != JsonValueKind.Array || routes.GetArrayLength() > 1) throw Unavailable();
            if (routes.GetArrayLength() == 0) return new(null);
            var route = routes[0];
            var meters = route.GetProperty("distanceMeters").GetInt32();
            var text = route.GetProperty("duration").GetString();
            var polyline = route.GetProperty("polyline").GetProperty("encodedPolyline").GetString();
            if (meters is <= 0 or > 10000000 || text is null || text.Length is < 2 or > 24 ||
                !text.EndsWith('s') || !double.TryParse(text[..^1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds) ||
                !double.IsFinite(seconds) || seconds is <= 0 or > 604800 || !TryPolylineEndpoints(polyline, out var first, out var last)) throw Unavailable();
            return new(new(input.TravelMode, meters, (int)Math.Ceiling(seconds), polyline!,
                origin.Latitude is double a ? new(a, origin.Longitude!.Value) : first,
                destination.Latitude is double b ? new(b, destination.Longitude!.Value) : last));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw Unavailable(); }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException) { throw Unavailable(); }
    }

    private static CustomerRouteWaypoint Normalize(CustomerRouteWaypoint? waypoint)
    {
        if (waypoint is null) throw Invalid();
        if (waypoint.Latitude is double lat && waypoint.Longitude is double lng &&
            waypoint.Address is null && CustomerPlacesService.CoordinatesValid(lat, lng)) return waypoint;
        if (waypoint.Latitude is not null || waypoint.Longitude is not null ||
            waypoint.Address is not string address || address.Any(char.IsControl) || address.Trim().Length is < 1 or > 200) throw Invalid();
        return new(Address: address.Trim());
    }
    private static object ProviderWaypoint(CustomerRouteWaypoint waypoint) => waypoint.Address is string address
        ? new { address } : new { location = new { latLng = new { latitude = waypoint.Latitude!.Value, longitude = waypoint.Longitude!.Value } } };

    // Validate the bounded precision-5 encoded path independently of the browser.
    private static bool TryPolylineEndpoints(string? value, out CustomerRoutePoint? first, out CustomerRoutePoint? last)
    {
        first=null; last=null;
        if (value is null || value.Length is < 4 or > 100000) return false;
        int i = 0, points = 0; long lat = 0, lng = 0;
        bool Read(out long delta) {
            delta = 0; long bits = 0; int shift = 0;
            while (i < value.Length && shift <= 30) {
                int c = value[i++] - 63;
                if (c is < 0 or > 63) return false;
                bits |= (long)(c & 31) << shift;
                if (c < 32) { delta = (bits & 1) != 0 ? ~(bits >> 1) : bits >> 1; return true; }
                shift += 5;
            }
            return false;
        }
        while (i < value.Length) {
            if (!Read(out var a) || !Read(out var b)) return false;
            lat += a; lng += b;
            if (Math.Abs(lat) > 9000000 || Math.Abs(lng) > 18000000 || ++points > 20000) return false;
            if(points==1) first=new(lat/100000d,lng/100000d);
            last=new(lat/100000d,lng/100000d);
        }
        return points >= 2;
    }
    private static BusinessException Invalid() => new("ROUTE_INPUT_INVALID", "Điểm đón, điểm đến hoặc loại phương tiện không hợp lệ.", 400);
    private static BusinessException Unavailable() => new("ROUTING_UNAVAILABLE", "Chưa thể tính tuyến đường. Bạn vẫn có thể chỉnh sửa địa chỉ.", 503);
    private static BusinessException Limited() => new("ROUTING_RATE_LIMITED", "Dịch vụ tuyến đường đang tạm giới hạn. Vui lòng thử lại sau.", 429);
}
