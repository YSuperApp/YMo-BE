using System.Text.Json.Serialization;

namespace YMo_BE.DTOs.Customers;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateCustomerSupportInput
{
    public required Guid RequestId { get; init; }
    public Guid? TripId { get; init; }
    public required string Category { get; init; }
    public required string Message { get; init; }
}

// No owner key or message reproduced in the acknowledgement/history.
public sealed record CustomerSupportReceipt(Guid RequestId, string Category, DateTimeOffset CreatedAt);
