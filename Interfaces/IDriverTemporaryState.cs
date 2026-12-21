using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Enums;

namespace YMo_BE.Interfaces;

public sealed record StartChallenge(Guid DriverId, Guid VehicleId, Guid RequestId, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt,
    string? ReferenceKey = null, string Motion = "closer");
public sealed record VerifiedSessionGrant(StartChallenge Challenge, VerificationResult Result);
public sealed record ClosingIntent(SessionStatus FinalStatus, DateTimeOffset? EndedAt);

public interface IDriverVerificationStore
{
    StartChallenge Begin(Guid driverId, Guid vehicleId, DateTimeOffset now, string? referenceKey = null);
    StartChallenge Get(Guid driverId, Guid requestId, DateTimeOffset now);
    FaceVerificationResponse Verify(Guid driverId, Guid requestId, FaceVerificationDecision decision, DateTimeOffset now);
    VerifiedSessionGrant Consume(Guid driverId, Guid requestId, Guid token, DateTimeOffset now);
}

public interface IDriverConnectionTracker
{
    void Observe(Guid sessionId, DateTimeOffset now);
    DateTimeOffset? LastSeen(Guid sessionId);
    void Closing(Guid sessionId, ClosingIntent intent);
    ClosingIntent? Intent(Guid sessionId);
    void Remove(Guid sessionId);
}
