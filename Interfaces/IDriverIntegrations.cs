using YMo_BE.Entities;

namespace YMo_BE.Interfaces;

public sealed record FaceVerificationDecision(Guid DriverId, Guid RequestId, string ReferenceId,
    DateTimeOffset VerifiedAt, bool FaceMatched, bool LivenessPassed);

public interface IDriverFaceVerifier
{
    // The adapter validates the provider response server-to-server, including all bindings.
    Task<FaceVerificationDecision> VerifyAsync(Guid driverId, Guid requestId, string providerToken, CancellationToken ct);
}

public interface IDriverVideoFaceVerifier : IDriverFaceVerifier
{
    Task EnsureAvailableAsync(CancellationToken ct);
    Task<FaceVerificationDecision> VerifyVideoAsync(Guid driverId, Guid requestId, string referenceKey, string motion, Stream video, CancellationToken ct);
}

public sealed record DriverTripSnapshot(bool HasInProgressTrip, int CompletedTripCount);

public interface IDriverTripGateway
{
    // Read authoritative Trips with DriverSessionId; never take counters from the client.
    // Booking assignment MUST lock the same DriverProfiles row and require Active + IsOnline.
    Task<DriverTripSnapshot> ReadSessionAsync(Guid driverId, Guid sessionId, CancellationToken ct);
    Task<int> CountCompletedInPeriodAsync(Guid driverId, DateTimeOffset start, DateTimeOffset end, CancellationToken ct);
}

public interface IDriverSessionEvents
{
    Task ChangedAsync(Guid driverId, DTOs.DriverSessionResponse session, CancellationToken ct);
}
