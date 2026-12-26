namespace YMo_BE.Helpers;

public sealed class AllowedClientOrigins
{
    public const string PolicyName = "DriverClients";
    private readonly HashSet<string> origins;
    private readonly HashSet<string> adminOrigins;

    public AllowedClientOrigins(IEnumerable<string>? configuredOrigins, IEnumerable<string>? configuredAdminOrigins = null)
    {
        origins = ReadOrigins(configuredOrigins);
        adminOrigins = ReadOrigins(configuredAdminOrigins);
    }

    private static HashSet<string> ReadOrigins(IEnumerable<string>? configuredOrigins)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in (configuredOrigins ?? []).Where(value => !string.IsNullOrWhiteSpace(value)))
        {
            if (!TryNormalize(entry.Trim(), out var origin))
                throw new InvalidOperationException("Mỗi origin CORS cần một URL http(s)://host[:port]; không dùng *, đường dẫn, query hoặc thông tin đăng nhập.");
            result.Add(origin);
        }
        return result;
    }

    public bool IsAllowed(string origin) => TryNormalize(origin, out var normalized) && origins.Contains(normalized);
    public bool IsAdminAllowed(string origin) => IsAllowed(origin) || TryNormalize(origin, out var normalized) && adminOrigins.Contains(normalized);

    public bool AllowsRequest(string origin, HttpRequest request)
    {
        if (!TryNormalize(origin, out var normalized)) return false;
        if (request.Path.StartsWithSegments("/api/admin", StringComparison.OrdinalIgnoreCase) ? IsAdminAllowed(normalized) : origins.Contains(normalized)) return true;
        // Same-origin requests, including Swagger, do not require cross-origin permission.
        return TryNormalize($"{request.Scheme}://{request.Host}", out var apiOrigin) && normalized == apiOrigin;
    }

    private static bool TryNormalize(string value, out string origin)
    {
        origin = "";
        if (string.IsNullOrWhiteSpace(value) || value.Contains('*') || !Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") || string.IsNullOrEmpty(uri.Host) || uri.Port <= 0 ||
            uri.UserInfo.Length != 0 || uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0) return false;
        origin = uri.GetLeftPart(UriPartial.Authority);
        return true;
    }
}
