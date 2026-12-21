using System.ComponentModel.DataAnnotations;
using YMo_BE.Enums;

namespace YMo_BE.DTOs;

public sealed class RegisterDriverRequest
{
    [Required, EmailAddress, MaxLength(100)] public string Username { get; set; } = "";
    [Required, StringLength(72, MinimumLength = 12)] public string Password { get; set; } = "";
}

public sealed class LoginDriverRequest
{
    [Required, EmailAddress, MaxLength(100)] public string Username { get; set; } = "";
    [Required, MaxLength(72)] public string Password { get; set; } = "";
    public LoginDeviceInput? Device { get; set; }
}

public sealed class LoginDeviceInput
{
    [MaxLength(120)] public string? DeviceId { get; set; }
    [MaxLength(150)] public string? DeviceName { get; set; }
    [MaxLength(30)] public string? Platform { get; set; }
    [MaxLength(60)] public string? OSVersion { get; set; }
}

public sealed record DriverAuthResponse(string AccessToken, DateTimeOffset ExpiresAt, Guid DriverId, DriverStatus Status);
