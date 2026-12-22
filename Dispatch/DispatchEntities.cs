using YMo_BE.Enums;

namespace YMo_BE.Dispatch;

public enum DispatchTripStatus { Searching, Assigned, Arrived, InProgress, Completed, Cancelled, Unmatched }
public enum DispatchPayment { Cash, Online }

public sealed class DispatchTrip
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RequestId { get; set; }
    public string CustomerIssuer { get; set; } = "";
    public string CustomerSubject { get; set; } = "";
    public double PickupLatitude { get; set; }
    public double PickupLongitude { get; set; }
    public double DestinationLatitude { get; set; }
    public double DestinationLongitude { get; set; }
    public string PickupLabel { get; set; } = "";
    public string DestinationLabel { get; set; } = "";
    public string PickupCell { get; set; } = "";
    public VehicleType VehicleType { get; set; }
    public DispatchPayment Payment { get; set; }
    public DateTimeOffset? ScheduledPickupAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset DispatchAt { get; set; }
    public DateTimeOffset SearchUntil { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public DispatchTripStatus Status { get; set; }
    public Guid? DriverId { get; set; }
    public Guid? DriverSessionId { get; set; }
    public DateTimeOffset? AssignedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}
