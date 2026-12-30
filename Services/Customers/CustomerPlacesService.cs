using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;
namespace YMo_BE.Services.Customers;
public sealed class CustomerPlacesService(HttpClient http, IOptions<CustomerPlacesOptions> settings, CustomerPlacesBudget budget, ILogger<CustomerPlacesService>? logger = null)
{
    public async Task<PlaceSuggestionsResponse> SearchAsync(PlaceSearchInput input, CancellationToken ct)
    {
        var query = input.Query?.Trim();
        if (query is null || query.Length is < 2 or > 200 || query.Any(char.IsControl) || input.SessionToken == Guid.Empty) throw Invalid();
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://places.googleapis.com/v1/places:autocomplete");
        request.Content = JsonContent.Create(new { input = query, sessionToken = input.SessionToken.ToString(), languageCode = "vi", includedRegionCodes = new[] { "vn" } });
        request.Headers.Add("X-Goog-FieldMask", "suggestions.placePrediction.placeId,suggestions.placePrediction.text.text");
        using var json = await SendAsync(request, ct);
        if (!json.RootElement.TryGetProperty("suggestions", out var suggestions)) return new([]);
        if (suggestions.ValueKind != JsonValueKind.Array || suggestions.GetArrayLength() > 10) throw Unavailable();
        var results = new List<PlaceSuggestion>();
        foreach (var suggestion in suggestions.EnumerateArray()) {
            if (suggestion.ValueKind != JsonValueKind.Object) throw Unavailable();
            if (!suggestion.TryGetProperty("placePrediction", out var prediction)) continue;
            var id = Text(prediction, "placeId", 512);
            if (!prediction.TryGetProperty("text", out var text)) throw Unavailable();
            results.Add(new(id, Text(text, "text", 1000)));
        }
        return new(results);
    }
    public async Task<PlaceLocation> DetailsAsync(PlaceDetailsInput input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.PlaceId) || input.PlaceId.Length > 512 || input.PlaceId.Any(char.IsControl) || input.SessionToken == Guid.Empty) throw Invalid();
        var url = "https://places.googleapis.com/v1/places/" + Uri.EscapeDataString(input.PlaceId) +
            "?languageCode=vi&sessionToken=" + input.SessionToken;
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("X-Goog-FieldMask", "id,formattedAddress,location");
        using var json = await SendAsync(request, ct);
        try {
            var root = json.RootElement;
            var location = root.GetProperty("location");
            var lat = location.GetProperty("latitude").GetDouble(); var lng = location.GetProperty("longitude").GetDouble();
            if (!CoordinatesValid(lat, lng)) throw Unavailable();
            return new(Text(root, "id", 512), Text(root, "formattedAddress", 1000), lat, lng);
        } catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException) { throw Unavailable(); }
    }
    public async Task<PlaceReverseResponse> ReverseAsync(PlaceReverseInput input, CancellationToken ct)
    {
        if (!CoordinatesValid(input.Latitude, input.Longitude)) throw Invalid();
        RequireEnabled();
        var lat = input.Latitude.ToString("R", CultureInfo.InvariantCulture); var lng = input.Longitude.ToString("R", CultureInfo.InvariantCulture);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://maps.googleapis.com/maps/api/geocode/json?latlng=" + lat + "," + lng +
            "&language=vi&key=" + Uri.EscapeDataString(settings.Value.ApiKey));
        using var json = await SendAsync(request, ct);
        try {
            var root = json.RootElement; var status = Text(root, "status", 64);
            if (status == "ZERO_RESULTS") return new(null);
            if (status == "OVER_QUERY_LIMIT") { LogFailure("reverse", "PROVIDER_RATE_LIMIT", 200); throw Limited(); }
            if (status != "OK") { LogFailure("reverse", CustomerPlacesDiagnostics.Category(root), 200); throw Unavailable(); }
            var first = root.GetProperty("results").EnumerateArray().FirstOrDefault();
            if (first.ValueKind != JsonValueKind.Object) throw Unavailable();
            return new(new(Text(first, "place_id", 512), Text(first, "formatted_address", 1000), input.Latitude, input.Longitude));
        } catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException) { throw Unavailable(); }
    }
    private async Task<JsonDocument> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        RequireEnabled(); ct.ThrowIfCancellationRequested(); budget.Take();
        if (request.RequestUri?.Host == "places.googleapis.com") request.Headers.Add("X-Goog-Api-Key", settings.Value.ApiKey);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(6));
        var providerToken = deadline.Token;
        try {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, providerToken);
            var operation = request.RequestUri?.Host == "maps.googleapis.com" ? "reverse" : request.Method == HttpMethod.Post ? "autocomplete" : "details";
            if (response.StatusCode == HttpStatusCode.TooManyRequests) { LogFailure(operation, "PROVIDER_RATE_LIMIT", 429); throw Limited(); }
            JsonDocument json;
            try { json = await ReadJsonAsync(response.Content, providerToken); }
            catch (BusinessException) { LogFailure(operation, "INVALID_RESPONSE", (int)response.StatusCode); throw; }
            if (!response.IsSuccessStatusCode || json.RootElement.ValueKind != JsonValueKind.Object || json.RootElement.TryGetProperty("error", out _)) {
                LogFailure(operation, CustomerPlacesDiagnostics.Category(json.RootElement), (int)response.StatusCode);
                json.Dispose(); throw Unavailable();
            }
            return json;
        } catch (OperationCanceledException) when (!ct.IsCancellationRequested) { LogFailure("transport", "TIMEOUT", null); throw Unavailable(); }
        catch (JsonException) { LogFailure("transport", "INVALID_JSON", null); throw Unavailable(); }
        catch (Exception ex) when (ex is HttpRequestException or IOException) { LogFailure("transport", "NETWORK_ERROR", null); throw Unavailable(); }
    }
    private static async Task<JsonDocument> ReadJsonAsync(HttpContent content, CancellationToken ct)
    {
        if (!string.Equals(content.Headers.ContentType?.MediaType, "application/json", StringComparison.OrdinalIgnoreCase) || content.Headers.ContentLength > 131072) throw Unavailable();
        using var stream = await content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream(); var chunk = new byte[8192];
        int length; while ((length = await stream.ReadAsync(chunk, ct)) > 0) {
            if (buffer.Length + length > 131072) throw Unavailable();
            await buffer.WriteAsync(chunk.AsMemory(0, length), ct);
        }
        return JsonDocument.Parse(buffer.ToArray());
    }
    private void LogFailure(string operation, string category, int? status) =>
        logger?.LogWarning("CustomerPlaces provider failure Operation={Operation} Category={Category} HttpStatus={HttpStatus}", operation, category, status);
    private void RequireEnabled()
    {
        var category = !settings.Value.Enabled ? "FEATURE_DISABLED" :
            string.IsNullOrWhiteSpace(settings.Value.ApiKey) ? "KEY_MISSING" : null;
        if (category is null) return;
        LogFailure("configuration", category, null);
        throw Unavailable();
    }
    public static bool CoordinatesValid(double lat, double lng) => double.IsFinite(lat) && double.IsFinite(lng) && lat is >= -90 and <= 90 && lng is >= -180 and <= 180;
    private static string Text(JsonElement element, string name, int max) {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String) throw Unavailable();
        var text = property.GetString();
        return !string.IsNullOrWhiteSpace(text) && text.Length <= max && !text.Any(char.IsControl) ? text : throw Unavailable();
    }
    private static BusinessException Invalid() => new("PLACES_INPUT_INVALID", "Thông tin tìm địa điểm không hợp lệ.", 400);
    private static BusinessException Unavailable() => new("PLACES_UNAVAILABLE", "Chưa kết nối được dịch vụ địa điểm. Bạn vẫn có thể nhập địa chỉ.", 503);
    private static BusinessException Limited() => new("PLACES_RATE_LIMITED", "Dịch vụ địa điểm đang tạm giới hạn. Vui lòng thử lại sau.", 429);
}
