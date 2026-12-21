using YMo_BE.Enums;

namespace YMo_BE.Entities;

public class DriverSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DriverId { get; set; }
    public Guid VehicleId { get; set; }
    public VerificationResult VerificationResult { get; set; } = new();
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public long TotalOnlineSeconds { get; set; }
    public int CompletedTripCount { get; set; }
    public SessionStatus Status { get; set; } = SessionStatus.Active;
    public DriverProfile Driver { get; set; } = null!;
    public DriverVehicle Vehicle { get; set; } = null!;
}
