using System.ComponentModel.DataAnnotations;

namespace YMo_BE.DTOs;

public sealed class AdminLoginRequest
{
    [Required, MaxLength(255)] public string Email { get; set; } = "";
    [Required, MaxLength(72)] public string Password { get; set; } = "";
    public bool RememberMe { get; set; }
}

public sealed record AdminUserResponse(Guid Id, string Email, string FullName, string? AvatarUrl, string EmployeeCode,
    bool IsSuperAdmin, string? RoleCode, string RoleName, string? DepartmentName, IReadOnlyList<string> Permissions);
public sealed record AdminSessionResponse(AdminUserResponse User, DateTimeOffset ExpiresAt);
