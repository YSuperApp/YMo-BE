using System.ComponentModel.DataAnnotations;
using YMo_BE.Enums;

namespace YMo_BE.DTOs;

public sealed record BusinessIssue(string Code, string Message);
public sealed record EligibilityRequest(Guid VehicleId);
public sealed record FaceVerificationRequest(Guid RequestId, [Required, MaxLength(4096)] string ProviderToken);
public sealed record StartDriverSessionRequest(Guid RequestId, Guid VerificationToken);
public sealed record StopDriverSessionRequest(Guid SessionId);
public sealed record VehicleSummary(Guid Id, VehicleType VehicleType, string? Brand, string? Color, string? LicensePlate, int? SeatCount);
public sealed record FaceCaptureChallenge(string Motion, int DurationSeconds = 6);
public sealed record EligibilityResponse(bool Eligible, IReadOnlyList<BusinessIssue> Issues, Guid? RequestId, DateTimeOffset? ExpiresAt, VehicleSummary? Vehicle,
    FaceCaptureChallenge? FaceCapture = null);
public sealed record FaceVerificationResponse(Guid RequestId, Guid VerificationToken, DateTimeOffset ExpiresAt);
public sealed record DriverSessionResponse(Guid SessionId, DateTimeOffset StartedAt, DateTimeOffset? EndedAt,
    bool IsOnline, SessionStatus Status, long TotalOnlineSeconds, int CompletedTripCount,
    bool SummaryIsFinal, string? PendingReason, VehicleSummary? Vehicle);
public sealed record PageResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);
public sealed record DailySessionSummary(DateOnly Date, string TimeZone, long TotalOnlineSeconds, int? CompletedTripCount, bool TripStatisticsAvailable);

public sealed class PageQuery
{
    [Range(1, int.MaxValue)] public int Page { get; set; } = 1;
    [Range(1, 100)] public int PageSize { get; set; } = 20;
}
