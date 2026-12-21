using System.Text.RegularExpressions;

namespace YMo_BE.Helpers;

public sealed class CloudinaryStorageOptions
{
    public string CloudName { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string ApiSecret { get; set; } = "";
    public bool IsConfigured() => Regex.IsMatch(CloudName, "^[a-zA-Z0-9_-]{1,100}$") &&
        !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(ApiSecret);
}
