using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace YMo_BE.DTOs.Customers;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CustomerDevSessionInput
{
    [Required, StringLength(48)] public string Account { get; set; } = "";
    [Required, StringLength(72)] public string Secret { get; set; } = "";
}
public sealed record CustomerDevSessionResponse(string AccessToken, string TokenType, DateTimeOffset ExpiresAt, CustomerIdentityResponse Identity);
