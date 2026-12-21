using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

public sealed class UnavailableDriverFaceVerifier : IDriverFaceVerifier
{
    public Task<FaceVerificationDecision> VerifyAsync(Guid driverId, Guid requestId, string providerToken, CancellationToken ct) =>
        throw new BusinessException("FACE_PROVIDER_UNAVAILABLE", "Chưa cấu hình dịch vụ xác minh khuôn mặt và người thật.", 503);
}

public sealed class UnavailableDriverTripGateway : IDriverTripGateway
{
    public Task<DriverTripSnapshot> ReadSessionAsync(Guid driverId, Guid sessionId, CancellationToken ct) => throw Unavailable();
    public Task<int> CountCompletedInPeriodAsync(Guid driverId, DateTimeOffset start, DateTimeOffset end, CancellationToken ct) => throw Unavailable();
    private static BusinessException Unavailable() => new("TRIP_INTEGRATION_UNAVAILABLE", "Chưa kết nối dữ liệu chuyến đi để chốt phiên và thống kê.", 503);
}
