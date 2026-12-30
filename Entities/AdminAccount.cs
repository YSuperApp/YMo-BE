using System.Text.Json.Serialization;
using YMo_BE.Enums;

namespace YMo_BE.Entities;

public sealed class AdminAccount
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = "";
    [JsonIgnore] public string PasswordHash { get; set; } = "";
    public Guid? RoleId { get; set; }
    public bool IsSuperAdmin { get; set; }
    public AdminAccountStatus Status { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public AdminRole? Role { get; set; }
    public AdminProfile Profile { get; set; } = null!;
    public ICollection<AdminAuditLog> AuditLogs { get; set; } = [];
}
