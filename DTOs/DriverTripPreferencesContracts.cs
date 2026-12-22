using System.Text.Json.Serialization;

namespace YMo_BE.DTOs;

public sealed record DriverTripPreferencesResponse(bool AcceptScheduledTrips, bool AutoAcceptTrips, bool AcceptCash, bool AcceptOnlinePayment);

public sealed record DriverTripPreferencesInput(
    [property: JsonRequired] bool AcceptScheduledTrips,
    [property: JsonRequired] bool AutoAcceptTrips,
    [property: JsonRequired] bool AcceptCash,
    [property: JsonRequired] bool AcceptOnlinePayment);
