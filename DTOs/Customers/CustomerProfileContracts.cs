using System.Text.Json.Serialization;

namespace YMo_BE.DTOs.Customers;

public sealed record CustomerProfileResponse(string? DisplayName);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateCustomerProfileInput
{
    // Explicit null clears the optional name; missing property is invalid.
    public required string? DisplayName { get; init; }
}
