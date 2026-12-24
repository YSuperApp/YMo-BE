namespace YMo_BE.DTOs.Customers;

public sealed record CustomerFareTier(string Vehicle, int FromDistanceMeters, int? ToDistanceMeters, decimal PricePerKm);
public sealed record CustomerFareSchedule(string Status, string Source, string Currency, IReadOnlyList<CustomerFareTier> Tiers);
public sealed record CustomerQuote(string QuoteId, string ServiceId, long Amount, string Currency, DateTimeOffset ExpiresAt);
public sealed record CustomerQuoteResponse(CustomerRoute? Route, IReadOnlyList<CustomerQuote> Quotes, string FareStatus, string FareSource);
