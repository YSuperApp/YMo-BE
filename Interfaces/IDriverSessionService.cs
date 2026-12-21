using YMo_BE.DTOs;

namespace YMo_BE.Interfaces;

public interface IDriverSessionService
{
    Task<EligibilityResponse> EligibilityAsync(Guid driverId, EligibilityRequest request, CancellationToken ct);
    Task<FaceVerificationResponse> VerifyFaceAsync(Guid driverId, FaceVerificationRequest request, CancellationToken ct);
    Task<FaceVerificationResponse> VerifyFaceVideoAsync(Guid driverId, Guid requestId, Stream video, CancellationToken ct);
    Task<DriverSessionResponse> StartAsync(Guid driverId, StartDriverSessionRequest request, CancellationToken ct);
    Task<DriverSessionResponse> StopAsync(Guid driverId, StopDriverSessionRequest request, CancellationToken ct);
    Task<DriverSessionResponse?> CurrentAsync(Guid driverId, CancellationToken ct);
    Task<DriverSessionResponse> GetAsync(Guid driverId, Guid sessionId, CancellationToken ct);
    Task<PageResult<DriverSessionResponse>> HistoryAsync(Guid driverId, PageQuery query, CancellationToken ct);
    Task<DailySessionSummary> DailyAsync(Guid driverId, DateOnly day, CancellationToken ct);
    Task HeartbeatAsync(Guid driverId, CancellationToken ct);
    Task SweepAsync(Guid driverId, Guid sessionId, CancellationToken ct);
    Task TripSettledAsync(Guid driverId, Guid sessionId, CancellationToken ct);
    Task SuspendAsync(Guid driverId, CancellationToken ct);
}
