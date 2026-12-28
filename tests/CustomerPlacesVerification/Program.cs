using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;
using YMo_BE.Services.Customers;
using YMo_BE.Middlewares;
using YMo_BE.Controllers.Customers;

static class Verify
{
    static int checks;
    static void Check(bool condition, string name) { if (!condition) throw new Exception(name); checks++; }
    static async Task Fails(Func<Task> action, int status, string code) {
        try { await action(); throw new Exception("Expected rejection"); }
        catch (BusinessException ex) { Check(ex.StatusCode == status && ex.Code == code, "Safe error contract"); Check(!ex.ToString().Contains("fixture-private-key"), "No private key in error"); }
    }
    static readonly string Token = Guid.NewGuid().ToString();
    const string SearchJson = "{\"suggestions\":[{\"placePrediction\":{\"placeId\":\"fixture-place\",\"text\":{\"text\":\"Public landmark\"}}}]}";
    static (CustomerPlacesService Service, ProbeHandler Handler) Service(string response, bool enabled = true, HttpStatusCode status = HttpStatusCode.OK, string type = "application/json", ILogger<CustomerPlacesService>? logger = null, string key = "fixture-private-key") {
        var handler = new ProbeHandler(response, status, type); var settings = Options.Create(new CustomerPlacesOptions { Enabled = enabled, ApiKey = key });
        return (new(new HttpClient(handler), settings, new(settings), logger), handler);
    }
    public static async Task Main() {
        var input = new PlaceSearchInput("Public landmark", Guid.Parse(Token));
        var disabled = Service(SearchJson, false); await Fails(() => disabled.Service.SearchAsync(input, default), 503, "PLACES_UNAVAILABLE"); Check(disabled.Handler.Calls == 0, "Disabled makes zero provider calls");
        foreach (var (enabled, key, expected) in new[] { (false, "fixture-private-key", "FEATURE_DISABLED"), (true, " ", "KEY_MISSING") }) {
            var configurationLog = new CaptureLogger();
            var misconfigured = Service("{}", enabled, logger: configurationLog, key: key);
            await Fails(() => misconfigured.Service.ReverseAsync(new(10.772, 106.698), default), 503, "PLACES_UNAVAILABLE");
            Check(misconfigured.Handler.Calls == 0, "Configuration failure makes zero provider calls");
            Check(configurationLog.Entries.Count == 1 && configurationLog.Entries[0].Contains("Operation=configuration") && configurationLog.Entries[0].Contains(expected), "Configuration 503 has an actionable safe log");
            Check(configurationLog.Entries.All(entry => !entry.Contains("fixture-private-key") && !entry.Contains("10.772") && !entry.Contains("106.698")), "Configuration log excludes key and coordinates");
        }
        var valid = Service(SearchJson); var result = await valid.Service.SearchAsync(input, default); Check(result.Suggestions.Single().PlaceId == "fixture-place", "Search decoding"); Check(valid.Handler.Path == "/v1/places:autocomplete" && valid.Handler.KeyHeader, "Fixed host API-key header"); Check(valid.Handler.Body!.Contains("sessionToken") && valid.Handler.Body.Contains("includedRegionCodes"), "VN session contract");
        foreach (var query in new[] { " ", "a", new string('a', 201), "line\nquery" }) { var service = Service(SearchJson); await Fails(() => service.Service.SearchAsync(new(query, Guid.Parse(Token)), default), 400, "PLACES_INPUT_INVALID"); Check(service.Handler.Calls == 0, "Bad input before transport"); }
        await Fails(() => Service(SearchJson).Service.SearchAsync(new("Good", Guid.Empty), default), 400, "PLACES_INPUT_INVALID");
        foreach (var bad in new[] { "{", "[]", "{\"suggestions\":{}}", "{\"suggestions\":[null]}", "{\"suggestions\":[{\"placePrediction\":null}]}", "{\"suggestions\":[{\"placePrediction\":{\"placeId\":\"x\"}}]}" }) await Fails(() => Service(bad).Service.SearchAsync(input, default), 503, "PLACES_UNAVAILABLE");
        await Fails(() => Service(SearchJson, type: "text/html").Service.SearchAsync(input, default), 503, "PLACES_UNAVAILABLE");
        await Fails(() => Service(new string('x', 131073)).Service.SearchAsync(input, default), 503, "PLACES_UNAVAILABLE");
        foreach (var status in new[] { HttpStatusCode.Forbidden, HttpStatusCode.InternalServerError, HttpStatusCode.Redirect }) { var service = Service("fixture-private-key", status: status); await Fails(() => service.Service.SearchAsync(input, default), 503, "PLACES_UNAVAILABLE"); Check(service.Handler.Calls == 1, "No automatic retry"); }
        await Fails(() => Service("{}", status: HttpStatusCode.TooManyRequests).Service.SearchAsync(input, default), 429, "PLACES_RATE_LIMITED");
        var detail = Service("{\"id\":\"fixture-place\",\"formattedAddress\":\"Public road\",\"location\":{\"latitude\":10,\"longitude\":106}}"); var place = await detail.Service.DetailsAsync(new("fixture-place", Guid.Parse(Token)), default); Check(place.Latitude == 10 && place.Longitude == 106, "Details coordinates"); Check(detail.Handler.FieldMask == "id,formattedAddress,location", "Minimum detail SKU fields");
        await Fails(() => Service("{\"id\":\"x\",\"formattedAddress\":\"A\",\"location\":{\"latitude\":91,\"longitude\":106}}").Service.DetailsAsync(new("x", Guid.Parse(Token)), default), 503, "PLACES_UNAVAILABLE");
        var reverse = Service("{\"status\":\"OK\",\"results\":[{\"place_id\":\"p\",\"formatted_address\":\"Public road\"}]}"); var rev = await reverse.Service.ReverseAsync(new(10, 106), default); Check(rev.Location?.Address == "Public road", "Reverse address"); Check(rev.Location?.Latitude == 10 && rev.Location?.Longitude == 106, "Preserve user chosen coordinate"); Check((await Service("{\"status\":\"ZERO_RESULTS\"}").Service.ReverseAsync(new(10, 106), default)).Location == null, "No invented no-match address");
        await Fails(() => Service("{\"status\":\"REQUEST_DENIED\"}").Service.ReverseAsync(new(10, 106), default), 503, "PLACES_UNAVAILABLE");
        await Fails(() => Service("{}").Service.ReverseAsync(new(double.NaN, 106), default), 400, "PLACES_INPUT_INVALID");
        Check(CustomerPlacesService.CoordinatesValid(-90, 180) && !CustomerPlacesService.CoordinatesValid(0, double.PositiveInfinity), "Coordinate boundaries");
        var budget = new CustomerPlacesBudget(Options.Create(new CustomerPlacesOptions { RequestsPerMinute = 2, RequestsPerDay = 3 })); budget.Take(); budget.Take(); await Fails(() => { budget.Take(); return Task.CompletedTask; }, 429, "PLACES_RATE_LIMITED");
        foreach (var (reason, expected) in new[] { ("API_KEY_IP_ADDRESS_BLOCKED", "SOURCE_IP_BLOCKED"), ("API_KEY_HTTP_REFERRER_BLOCKED", "SOURCE_REFERRER_BLOCKED"), ("API_KEY_ANDROID_APP_BLOCKED", "SOURCE_MOBILE_BLOCKED"), ("API_KEY_IOS_APP_BLOCKED", "SOURCE_MOBILE_BLOCKED"), ("API_KEY_SERVICE_BLOCKED", "API_NOT_ALLOWED"), ("SERVICE_DISABLED", "API_DISABLED"), ("BILLING_DISABLED", "BILLING_DISABLED"), ("API_KEY_INVALID", "KEY_INVALID"), ("fixture-private-key", "UPSTREAM_REJECTED") }) {
            using var json = JsonDocument.Parse(JsonSerializer.Serialize(new { error = new { details = new[] { new { reason, metadata = "fixture-private-key" } } } }));
            Check(CustomerPlacesDiagnostics.Category(json.RootElement) == expected, "Only allowlisted diagnostic enum");
        }
        var diagnosticLog = new CaptureLogger();
        var sourceDenied = Service(JsonSerializer.Serialize(new { status = "REQUEST_DENIED", error_message = "This IP, site or mobile application is not authorized to use this API key. fixture-private-key 10.123.4.5 private-address" }), logger: diagnosticLog);
        await Fails(() => sourceDenied.Service.ReverseAsync(new(10.1234, 106.5678), default), 503, "PLACES_UNAVAILABLE");
        var apiDenied = Service(JsonSerializer.Serialize(new { error = new { message = "fixture-private-key private-address", details = new[] { new { reason = "API_KEY_SERVICE_BLOCKED", metadata = "10.123.4.5" } } } }), status: HttpStatusCode.Forbidden, logger: diagnosticLog);
        await Fails(() => apiDenied.Service.SearchAsync(input, default), 503, "PLACES_UNAVAILABLE");
        Check(diagnosticLog.Entries.Any(x => x.Contains("SOURCE_NOT_ALLOWED")) && diagnosticLog.Entries.Any(x => x.Contains("API_NOT_ALLOWED")), "Operational failure categories logged");
        Check(diagnosticLog.Entries.All(x => !x.Contains("fixture-private-key") && !x.Contains("10.123") && !x.Contains("106.5678") && !x.Contains("private-address")), "Logs exclude key IP coordinates and address");
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = [], EnvironmentName = "Development", ContentRootPath = Path.GetTempPath() }); builder.Logging.ClearProviders(); builder.WebHost.UseUrls("http://127.0.0.1:0"); builder.Configuration.Sources.Clear(); builder.Services.AddCustomerPlaces(builder.Configuration); builder.Services.RemoveAll<ICustomerFareRates>(); builder.Services.AddSingleton<ICustomerFareRates, DisabledFareRates>(); builder.Services.AddSingleton(TimeProvider.System); builder.Services.AddControllers().AddApplicationPart(typeof(CustomerPlacesController).Assembly);
        await using var app = builder.Build(); app.UseMiddleware<ApiExceptionMiddleware>(); app.MapControllers(); await app.StartAsync(); using var client = new HttpClient { BaseAddress = new(app.Urls.Single()) };
        using var response = await client.PostAsJsonAsync("/api/customer/places/autocomplete", input); Check(response.StatusCode == HttpStatusCode.ServiceUnavailable, "Public default-off503 got " + response.StatusCode + ": " + (await response.Content.ReadAsStringAsync()).Replace("fixture-private-key", "[REDACTED]")); Check((await response.Content.ReadAsStringAsync()).Contains("PLACES_UNAVAILABLE"), "Sanitized HTTP error");
        using var invalid = await client.PostAsJsonAsync("/api/customer/places/autocomplete", new { query = "x", sessionToken = Token }); Check(invalid.StatusCode == HttpStatusCode.BadRequest, "Boundary validation400"); foreach (var body in new object[] { new {}, new { latitude = 10 }, new { longitude = 106 } }) { using var missing = await client.PostAsJsonAsync("/api/customer/places/reverse", body); Check(missing.StatusCode == HttpStatusCode.BadRequest, "Missing coordinates rejected, never defaulted to zero"); } await app.StopAsync(); Console.WriteLine($"Customer Places verification PASS: {checks} checks; no live provider requests.");
    }
    sealed class DisabledFareRates : ICustomerFareRates { public Task<CustomerFareSchedule> GetAsync(CancellationToken ct) => Task.FromResult(new CustomerFareSchedule("unavailable","fixture","VND",[])); }
    sealed class CaptureLogger : ILogger<CustomerPlacesService> {
        public List<string> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> format) => Entries.Add(format(state, exception));
    }
    sealed class ProbeHandler(string payload, HttpStatusCode status, string contentType) : HttpMessageHandler {
        public int Calls; public string? Path, Body, FieldMask; public bool KeyHeader;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) { Calls++; Path = request.RequestUri!.AbsolutePath; Check(request.RequestUri.Scheme == "https" && new[] { "places.googleapis.com", "maps.googleapis.com" }.Contains(request.RequestUri.Host), "Fixed HTTPS provider"); KeyHeader = request.Headers.Contains("X-Goog-Api-Key"); FieldMask = request.Headers.TryGetValues("X-Goog-FieldMask", out var mask) ? mask.Single() : null; Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct); return new(status) { Content = new StringContent(payload, Encoding.UTF8, contentType) }; }
    }
}
