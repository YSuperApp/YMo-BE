namespace YMo_BE.Helpers;

public sealed class DriverFileStorageOptions
{
    public string Provider { get; set; } = "Local";
    public string RootPath { get; set; } = ".local/private-files";
}
