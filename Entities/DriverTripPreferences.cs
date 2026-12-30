namespace YMo_BE.Entities;

public sealed class DriverTripPreferences
{
    public Guid DriverId { get; set; }
    public bool AcceptScheduledTrips { get; set; } = true;
    public bool AutoAcceptTrips { get; set; }
    public bool AcceptCash { get; set; } = true;
    public bool AcceptOnlinePayment { get; set; } = true;
}
