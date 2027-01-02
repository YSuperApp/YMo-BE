using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace YMo_BE.DTOs.Customers;

public sealed record CreateCustomerRatingInput(
    [property: JsonRequired] [Range(1,5)] int Stars,
    [StringLength(500)] string? Comment = null);
public sealed record CustomerTripRatingResponse(int Stars, string? Comment, DateTimeOffset CreatedAt);
