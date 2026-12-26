using System.Net;
using System.Text.Json;

namespace YMo_BE.Entities;

public sealed class AdminAuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AdminAccountId { get; set; }
    public string Action { get; set; } = "";
    public string EntityType { get; set; } = "";
    public string? EntityId { get; set; }
    public JsonElement? OldData { get; set; }
    public JsonElement? NewData { get; set; }
    public string? Description { get; set; }
    public IPAddress? IpAddress { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public AdminAccount Account { get; set; } = null!;
}
