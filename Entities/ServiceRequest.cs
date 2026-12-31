using System.Text.Json;
using YMo_BE.Dispatch;

namespace YMo_BE.Entities;

public sealed class ServiceRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string RequestType { get; set; } = "support";
    public string SenderType { get; set; } = "customer";
    public string? CustomerIssuer { get; set; }
    public string? CustomerSubject { get; set; }
    public Guid? DriverId { get; set; }
    public Guid? TripId { get; set; }
    public string Topic { get; set; } = "";
    public string Content { get; set; } = "";
    public JsonElement Attachments { get; set; } = JsonSerializer.SerializeToElement(Array.Empty<object>());
    public string Status { get; set; } = "pending";
    public Guid? AssignedAdminId { get; set; }
    public string Resolution { get; set; } = "";
    public long Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public DriverProfile? Driver { get; set; }
    public DispatchTrip? Trip { get; set; }
    public AdminAccount? AssignedAdmin { get; set; }
}
