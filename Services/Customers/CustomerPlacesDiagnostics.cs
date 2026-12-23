using System.Text.Json;
namespace YMo_BE.Services.Customers;
// Whitelisted categories only. Never return/log provider messages, metadata, URLs, keys or IPs.
public static class CustomerPlacesDiagnostics
{
    public static string Category(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return "INVALID_RESPONSE";
        if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object &&
            error.TryGetProperty("details", out var details) && details.ValueKind == JsonValueKind.Array)
        {
            foreach (var detail in details.EnumerateArray())
            {
                if (detail.ValueKind != JsonValueKind.Object || !detail.TryGetProperty("reason", out var reason) || reason.ValueKind != JsonValueKind.String) continue;
                var known = reason.GetString() switch {
                    "API_KEY_IP_ADDRESS_BLOCKED" => "SOURCE_IP_BLOCKED",
                    "API_KEY_HTTP_REFERRER_BLOCKED" => "SOURCE_REFERRER_BLOCKED",
                    "API_KEY_ANDROID_APP_BLOCKED" or "API_KEY_IOS_APP_BLOCKED" => "SOURCE_MOBILE_BLOCKED",
                    "API_KEY_SERVICE_BLOCKED" => "API_NOT_ALLOWED",
                    "SERVICE_DISABLED" => "API_DISABLED",
                    "BILLING_DISABLED" => "BILLING_DISABLED",
                    "API_KEY_INVALID" => "KEY_INVALID",
                    _ => null,
                };
                if (known is not null) return known;
            }
        }
        if (root.TryGetProperty("error_message", out var message) && message.ValueKind == JsonValueKind.String)
        {
            var text = message.GetString() ?? "";
            if (text.Contains("This IP, site or mobile application is not authorized", StringComparison.OrdinalIgnoreCase)) return "SOURCE_NOT_ALLOWED";
            if (text.Contains("API keys with referer restrictions", StringComparison.OrdinalIgnoreCase)) return "KEY_WEB_RESTRICTION";
            if (text.Contains("not authorized to use this API", StringComparison.OrdinalIgnoreCase)) return "API_NOT_ALLOWED";
            if (text.Contains("enable Billing", StringComparison.OrdinalIgnoreCase)) return "BILLING_REQUIRED";
            if (text.Contains("API key is invalid", StringComparison.OrdinalIgnoreCase)) return "KEY_INVALID";
        }
        return "UPSTREAM_REJECTED";
    }
}
