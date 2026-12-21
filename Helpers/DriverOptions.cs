namespace YMo_BE.Helpers;

public sealed class DriverSessionOptions
{
    public int HeartbeatTimeoutSeconds { get; set; } = 90;
    public int SweepIntervalSeconds { get; set; } = 15;
    public int VerificationLifetimeSeconds { get; set; } = 180;
    public bool RequireCarInspection { get; set; } = true;
    public string ContractVersion { get; set; } = "1.0";
}

public sealed class DriverJwtOptions
{
    public string Issuer { get; set; } = "ymo-backend";
    public string Audience { get; set; } = "ymo-driver";
    public string SigningKey { get; set; } = "";
    public int LifetimeMinutes { get; set; } = 60;
}

public sealed class BusinessException(string code, string message, int statusCode = 422) : Exception(message)
{
    public string Code { get; } = code;
    public int StatusCode { get; } = statusCode;
}
