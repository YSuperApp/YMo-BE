using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using YMo_BE.DTOs.Customers;

namespace YMo_BE.DTOs;

public sealed class ChangeFareRatesInput
{
    [JsonRequired] public string ExpectedVersion { get; set; }="";
    [JsonRequired] public List<CustomerFareTier>? Tiers { get; set; }
    [StringLength(500)] public string Note { get; set; }="";
}
public sealed record AdminFareRateSettings(string Version,string Status,string Currency,int MinimumBillableDistanceMeters,
    DateTimeOffset? UpdatedAt,IReadOnlyList<CustomerFareTier> Tiers);
