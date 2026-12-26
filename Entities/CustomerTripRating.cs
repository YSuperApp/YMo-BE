namespace YMo_BE.Entities;

// One immutable, owner-submitted review for a completed customer trip.
// Legacy totals are recorded once per driver only if pre-existing ratings predate this table.
public sealed class CustomerTripRating
{
    public Guid TripId { get; set; }
    public Guid DriverId { get; set; }
    public int Stars { get; set; }
    public string? Comment { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public int LegacyRatingCount { get; set; }
    public decimal LegacyRatingTotal { get; set; }
}
