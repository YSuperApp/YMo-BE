namespace YMo_BE.Entities;

public sealed class CustomerSupportRequest
{
    public string Issuer { get; set; } = null!;
    public string Subject { get; set; } = null!;
    public Guid RequestId { get; set; }
    public Guid? TripId { get; set; }
    public string Category { get; set; } = null!;
    public string Message { get; set; } = null!;
    public DateTimeOffset CreatedAt { get; set; }
}
