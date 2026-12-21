namespace YMo_BE.Helpers;

public sealed class DriverFaceOptions
{
    public string Provider { get; set; } = "Unavailable";
    public string ServiceUrl { get; set; } = "http://127.0.0.1:8091/";
    public string ServiceToken { get; set; } = "";
    public bool IsConfigured() => ServiceToken.Length >= 32 && Uri.TryCreate(ServiceUrl, UriKind.Absolute, out var uri) &&
        uri.Scheme is "http" or "https" && string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment) &&
        (uri.IsLoopback || uri.Host == "face-verifier" || uri.Scheme == "https");
}
