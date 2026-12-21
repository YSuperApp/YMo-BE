namespace YMo_BE.Helpers;

public sealed class AllowedClientOrigins
{
    public const string PolicyName = "DriverClients";
    private readonly HashSet<string> origins = new(StringComparer.Ordinal);

    public AllowedClientOrigins(IEnumerable<string>? configuredOrigins)
    {
        foreach (var entry in (configuredOrigins ?? []).Where(value => !string.IsNullOrWhiteSpace(value)))
        {
            if (!TryNormalize(entry.Trim(), out var origin))
                throw new InvalidOperationException("Mỗi Cors:AllowedOrigins:<số> cần một URL http(s)://host[:port]; không dùng *, đường dẫn, query hoặc thông tin đăng nhập.");
            origins.Add(origin);
        }
    }

    public bool IsAllowed(string origin) => TryNormalize(origin, out var normalized) && origins.Contains(normalized);

    public bool AllowsRequest(string origin, HttpRequest request)
    {
        if (!TryNormalize(origin, out var normalized)) return false;
        if (origins.Contains(normalized)) return true;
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
