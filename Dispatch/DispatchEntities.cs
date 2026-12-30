using YMo_BE.Enums;
using System.ComponentModel.DataAnnotations.Schema;

namespace YMo_BE.Dispatch;

public enum DispatchTripStatus { Searching, Assigned, Arrived, InProgress, Completed, Cancelled, Unmatched, PendingDispatch }
public enum DispatchPayment { Cash, Online }
public enum TripAcceptanceType { Manual = 0, Automatic = 1 }
public enum TripAssignmentStatus { Accepted = 0, Arrived = 1, InProgress = 2, Completed = 3, Cancelled = 4 }
public enum TripCancellationActor { Customer = 1, Driver = 2, System = 3, Admin = 4 }
public enum TripPaymentStatus { Pending = 0, Paid = 1, Failed = 2, Cancelled = 3 }

public sealed class DispatchTrip
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TripCode { get; set; } = "";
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
    // Customer booking metadata. Null on legacy trips; never references DriverSession.
    public int? SeatCount { get; set; }
    public Guid? BookingQuoteNonce { get; set; }
    public string? BookingRequestHash { get; set; }
    public string? BookingTariffVersion { get; set; }
    public int BookingVersion { get; set; }
    public int? DistanceMeters { get; set; }
    public int? DurationSeconds { get; set; }
    public string? PassengerNote { get; set; }
    public TripCancellationActor? CancelledBy { get; set; }
    public string? CancellationReason { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? ScheduledPickupAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset DispatchAt { get; set; }
    public DateTimeOffset SearchUntil { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public DispatchTripStatus Status { get; set; }
    public ICollection<TripAssignment> Assignments { get; set; } = new List<TripAssignment>();
    public TripFare? Fare { get; set; }

    // Compatibility for the existing booking input/response; never a DispatchTrips column.
    [NotMapped]
    public DispatchPayment Payment {
        get => Fare?.PaymentMethod ?? DispatchPayment.Cash;
        set { Fare ??= new TripFare {TripId = Id}; Fare.PaymentMethod = value; }
    }
}

public sealed class TripAssignment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TripId { get; set; }
    public Guid DriverId { get; set; }
    public Guid? VehicleId { get; set; }
    public Guid DriverSessionId { get; set; }
    public TripAcceptanceType? AcceptanceType { get; set; }
    public TripAssignmentStatus Status { get; set; }
    public DateTimeOffset AcceptedAt { get; set; }
    public DateTimeOffset? ArrivedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public TripCancellationActor? CancelledBy { get; set; }
    public string? CancellationReason { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DispatchTrip Trip { get; set; } = null!;
}

public sealed class TripFare
{
    public Guid TripId { get; set; }
    public decimal? FareAmount { get; set; }
    public decimal? PlatformSubsidyAmount { get; set; }
    public Guid? PromotionId { get; set; }
    public decimal? CommissionRate { get; set; }
    public long? PlatformFeePolicyId { get; set; }
    public decimal? CommissionAmount { get; set; }
    public DispatchPayment PaymentMethod { get; set; }
    public TripPaymentStatus PaymentStatus { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public DateTimeOffset? SettledAt { get; set; }
}

public sealed class FareRateTier
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public VehicleType VehicleType { get; set; }
    // 0 = motorcycle or legacy unclassified car tariff; 4/7 = distinct car classes.
    public int SeatCount { get; set; }
    public int FromDistanceMeters { get; set; }
    public int? ToDistanceMeters { get; set; }
    public decimal PricePerKm { get; set; }
    public bool IsActive { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
