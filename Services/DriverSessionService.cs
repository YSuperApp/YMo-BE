using Microsoft.Extensions.Options;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Enums;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

public sealed class DriverSessionService(IDriverRepository repository, DriverEligibilityPolicy policy,
    IDriverVerificationStore verification, IDriverFaceVerifier faces, IDriverTripGateway trips,
    IDriverConnectionTracker connections, IDriverSessionEvents events, TimeProvider clock,
    IOptions<DriverSessionOptions> options, ILogger<DriverSessionService> logger) : IDriverSessionService
{
    public async Task<EligibilityResponse> EligibilityAsync(Guid driverId, EligibilityRequest request, CancellationToken ct)
    {
        var driver = await ReadAsync(driverId, ct);
        if (driver.OpenSession is { Status: SessionStatus.Closing } closing)
        {
            await SweepAsync(driverId, closing.Id, ct);
            driver = await ReadAsync(driverId, ct);
        }
        var issues = policy.Evaluate(driver, clock.GetUtcNow()).ToList();
        if (request.VehicleId == Guid.Empty || driver.Vehicle?.Id != request.VehicleId)
            issues.Add(new("VEHICLE_NOT_OWNED", "Phương tiện không thuộc tài xế.") );
        if (faces is IDriverVideoFaceVerifier && !PrivateDocumentReferences.IsOwned(driverId, driver.Profile.AvatarUrl))
            issues.Add(new("FACE_REFERENCE_REQUIRED", "Cần ảnh chân dung riêng tư đã được duyệt trước khi xác minh."));
        if (issues.Count == 0 && faces is IDriverVideoFaceVerifier local) await local.EnsureAvailableAsync(ct);
        var challenge = issues.Count == 0 ? verification.Begin(driverId, request.VehicleId, clock.GetUtcNow(), driver.Profile.AvatarUrl) : null;
        return new(issues.Count == 0, issues, challenge?.RequestId, challenge?.ExpiresAt, driver.Vehicle is null ? null : Vehicle(driver.Vehicle),
            challenge is not null && faces is IDriverVideoFaceVerifier ? new(challenge.Motion) : null);
    }

    public async Task<FaceVerificationResponse> VerifyFaceAsync(Guid driverId, FaceVerificationRequest request, CancellationToken ct)
    {
        var challenge = verification.Get(driverId, request.RequestId, clock.GetUtcNow());
        var driver = await ReadAsync(driverId, ct);
        RequireEligible(driver);
        if (driver.Vehicle?.Id != challenge.VehicleId) throw new BusinessException("VEHICLE_CHANGED", "Phương tiện đã thay đổi.", 409);
        EnsureFaceReference(driver, challenge);
        var result = await faces.VerifyAsync(driverId, request.RequestId, request.ProviderToken, ct);
        return verification.Verify(driverId, request.RequestId, result, clock.GetUtcNow());
    }

    public async Task<FaceVerificationResponse> VerifyFaceVideoAsync(Guid driverId, Guid requestId, Stream video, CancellationToken ct)
    {
        var challenge = verification.Get(driverId, requestId, clock.GetUtcNow());
        var driver = await ReadAsync(driverId, ct); RequireEligible(driver); EnsureFaceReference(driver, challenge);
        if (driver.Vehicle?.Id != challenge.VehicleId) throw new BusinessException("VEHICLE_CHANGED", "Phương tiện đã thay đổi.", 409);
        if (faces is not IDriverVideoFaceVerifier local) throw new BusinessException("FACE_PROVIDER_UNAVAILABLE", "Dịch vụ xác minh tạm thời chưa sẵn sàng.", 503);
        if (!PrivateDocumentReferences.IsOwned(driverId, challenge.ReferenceKey)) throw new BusinessException("FACE_REFERENCE_REQUIRED", "Cần ảnh chân dung riêng tư đã được duyệt.");
        var result = await local.VerifyVideoAsync(driverId, requestId, challenge.ReferenceKey!, challenge.Motion, video, ct);
        return verification.Verify(driverId, requestId, result, clock.GetUtcNow());
    }

    public async Task<DriverSessionResponse> StartAsync(Guid driverId, StartDriverSessionRequest request, CancellationToken ct)
    {
        var session = await repository.WithDriverLockAsync(driverId, driver => {
            RequireEligible(driver);
            var now = clock.GetUtcNow();
            var grant = verification.Consume(driverId, request.RequestId, request.VerificationToken, now);
            if (grant.Challenge.VehicleId != driver.Vehicle!.Id) throw new BusinessException("VEHICLE_CHANGED", "Phương tiện đã thay đổi.", 409);
            EnsureFaceReference(driver, grant.Challenge);
            var created = new DriverSession { DriverId = driverId, StartedAt = now,
                VerificationResult = grant.Result, Driver = driver.Profile };
            driver.Profile.IsOnline = true;
            repository.AddSession(created);
            return Task.FromResult(created);
        }, ct);
        connections.Observe(session.Id, session.StartedAt);
        return await PublishAsync(session, ct);
    }

    public async Task<DriverSessionResponse> StopAsync(Guid driverId, StopDriverSessionRequest request, CancellationToken ct)
    {
        var closed = await repository.WithDriverLockAsync(driverId, async driver => {
            var session = driver.OpenSession?.Id == request.SessionId ? driver.OpenSession :
                await repository.FindSessionAsync(driverId, request.SessionId, ct) ?? throw NotFound();
            if (session.EndedAt is not null) return session;
            if (session.Status == SessionStatus.Closing) { driver.Profile.IsOnline = false; return session; }
            var timeout = TimeoutAt(session);
            var intent = clock.GetUtcNow() >= timeout ? new ClosingIntent(SessionStatus.Terminated, timeout) : new(SessionStatus.Completed, null);
            Fence(driver, session, intent);
            return session;
        }, ct);
        if (closed.EndedAt is not null) return Map(closed);
        // Commit the dispatch fence before querying the external Trips integration.
        await PublishAsync(closed, ct);
        return await FinalizeAsync(driverId, request.SessionId, ct);
    }

    public async Task<DriverSessionResponse?> CurrentAsync(Guid driverId, CancellationToken ct)
    {
        var session = await repository.CurrentSessionAsync(driverId, ct);
        if (session is null) return null;
        if (session.Status == SessionStatus.Active && clock.GetUtcNow() >= TimeoutAt(session))
        {
            await SweepAsync(driverId, session.Id, ct);
            session = await repository.FindSessionAsync(driverId, session.Id, ct);
        }
        return session is null ? null : Map(session);
    }
    public async Task<DriverSessionResponse> GetAsync(Guid driverId, Guid sessionId, CancellationToken ct) =>
        Map(await repository.FindSessionAsync(driverId, sessionId, ct) ?? throw NotFound());
    public async Task<PageResult<DriverSessionResponse>> HistoryAsync(Guid driverId, PageQuery query, CancellationToken ct)
    {
        if (query.Page < 1 || query.PageSize is < 1 or > 100 || (long)(query.Page - 1) * query.PageSize > int.MaxValue)
            throw new BusinessException("PAGINATION_INVALID", "Phân trang không hợp lệ.", 400);
        var page = await repository.HistoryAsync(driverId, query.Page, query.PageSize, ct);
        return new(page.Items.Select(Map).ToList(), page.Page, page.PageSize, page.TotalCount);
    }
    public async Task<DailySessionSummary> DailyAsync(Guid driverId, DateOnly day, CancellationToken ct)
    {
        var (start, end) = DriverTime.DayBounds(day);
        var sessions = await repository.SessionsOverlappingAsync(driverId, start, end, ct);
        var total = sessions.Sum(s => DriverTime.OverlapSeconds(s.StartedAt, EffectiveEnd(s), day));
        try { return new(day, "Asia/Ho_Chi_Minh", total, await trips.CountCompletedInPeriodAsync(driverId, start, end, ct), true); }
        catch (BusinessException ex) when (ex.StatusCode == 503) { return new(day, "Asia/Ho_Chi_Minh", total, null, false); }
    }

    public async Task HeartbeatAsync(Guid driverId, CancellationToken ct)
    {
        var expired = await repository.WithDriverLockAsync(driverId, driver => {
            var session = driver.OpenSession;
            if (session is null || session.Status != SessionStatus.Active || !driver.Profile.IsOnline)
                throw new BusinessException("SESSION_NOT_ACTIVE", "Không có phiên đang nhận chuyến.", 409);
            if (clock.GetUtcNow() >= TimeoutAt(session))
            {
                Fence(driver, session, new(SessionStatus.Terminated, TimeoutAt(session)));
                return Task.FromResult<Guid?>(session.Id);
            }
            connections.Observe(session.Id, clock.GetUtcNow());
            return Task.FromResult<Guid?>(null);
        }, ct);
        if (expired is { } id)
        {
            await FinalizeAsync(driverId, id, ct);
            throw new BusinessException("SESSION_TIMED_OUT", "Phiên đã hết hạn do mất kết nối. Cần xác minh lại.", 409);
        }
    }

    public async Task SweepAsync(Guid driverId, Guid sessionId, CancellationToken ct)
    {
        var closing = await repository.WithDriverLockAsync(driverId, driver => {
            var session = driver.OpenSession;
            if (session?.Id != sessionId) return Task.FromResult(false);
            if (session.Status == SessionStatus.Active && clock.GetUtcNow() >= TimeoutAt(session))
                Fence(driver, session, new(SessionStatus.Terminated, TimeoutAt(session)));
            return Task.FromResult(session.Status == SessionStatus.Closing);
        }, ct);
        if (closing) await FinalizeAsync(driverId, sessionId, ct);
    }
    public async Task TripSettledAsync(Guid driverId, Guid sessionId, CancellationToken ct)
    {
        var session = await repository.FindSessionAsync(driverId, sessionId, ct) ?? throw NotFound();
        if (session.Status == SessionStatus.Closing) await FinalizeAsync(driverId, sessionId, ct);
    }
    public async Task SuspendAsync(Guid driverId, CancellationToken ct)
    {
        var id = await repository.WithDriverLockAsync(driverId, driver => {
            driver.Profile.IsOnline = false;
            if (driver.OpenSession is not { } session) return Task.FromResult<Guid?>(null);
            Fence(driver, session, new(SessionStatus.Terminated, Min(clock.GetUtcNow(), TimeoutAt(session))));
            return Task.FromResult<Guid?>(session.Id);
        }, ct);
        if (id is { } sessionId) await FinalizeAsync(driverId, sessionId, ct);
    }

    private async Task<DriverSessionResponse> FinalizeAsync(Guid driverId, Guid sessionId, CancellationToken ct)
    {
        string? pendingReason = null;
        var result = await repository.WithDriverLockAsync(driverId, async driver => {
            var session = driver.OpenSession?.Id == sessionId ? driver.OpenSession :
                await repository.FindSessionAsync(driverId, sessionId, ct) ?? throw NotFound();
            if (session.EndedAt is not null || session.Status != SessionStatus.Closing) return session;
            DriverTripSnapshot snapshot;
            try { snapshot = await trips.ReadSessionAsync(driverId, sessionId, ct); }
            catch (BusinessException ex) when (ex.StatusCode == 503) { pendingReason = ex.Code; return session; }
            if (snapshot.HasInProgressTrip) { pendingReason = "TRIP_IN_PROGRESS"; return session; }
            if (snapshot.CompletedTripCount < 0) throw new BusinessException("TRIP_SNAPSHOT_INVALID", "Dữ liệu tổng kết chuyến không hợp lệ.", 503);
            // A process restart loses ephemeral intent. Conservatively terminate at the last known cutoff.
            var intent = connections.Intent(sessionId) ?? new(SessionStatus.Terminated, Min(clock.GetUtcNow(), TimeoutAt(session)));
            var endedAt = intent.EndedAt ?? clock.GetUtcNow();
            if (endedAt < session.StartedAt) endedAt = session.StartedAt;
            session.EndedAt = endedAt;
            session.TotalOnlineSeconds = DriverTime.Seconds(session.StartedAt, endedAt);
            session.CompletedTripCount = snapshot.CompletedTripCount;
            session.Status = intent.FinalStatus;
            driver.Profile.IsOnline = false;
            return session;
        }, ct);
        var response = await PublishAsync(result, ct, pendingReason);
        if (result.EndedAt is not null) connections.Remove(sessionId);
        return response;
    }
    private void Fence(DriverAggregate driver, DriverSession session, ClosingIntent intent)
    {
        driver.Profile.IsOnline = false;
        session.Status = SessionStatus.Closing;
        connections.Closing(session.Id, intent);
    }
    private DateTimeOffset TimeoutAt(DriverSession session) =>
        (connections.LastSeen(session.Id) ?? session.StartedAt).AddSeconds(options.Value.HeartbeatTimeoutSeconds);
    private DateTimeOffset EffectiveEnd(DriverSession session) => session.EndedAt ?? connections.Intent(session.Id)?.EndedAt ??
        (session.Status == SessionStatus.Closing && connections.Intent(session.Id)?.FinalStatus == SessionStatus.Completed
            ? clock.GetUtcNow() : Min(clock.GetUtcNow(), TimeoutAt(session)));
    private async Task<DriverAggregate> ReadAsync(Guid driverId, CancellationToken ct) =>
        await repository.ReadAsync(driverId, ct) ?? throw new BusinessException("DRIVER_NOT_FOUND", "Không tìm thấy tài xế.", 404);
    private void RequireEligible(DriverAggregate driver)
    {
        var issues = policy.Evaluate(driver, clock.GetUtcNow());
        if (issues.Count != 0) throw new BusinessException(issues[0].Code, issues[0].Message, 409);
    }
    private static void EnsureFaceReference(DriverAggregate driver, StartChallenge challenge)
    {
        if (challenge.ReferenceKey is not null && challenge.ReferenceKey != driver.Profile.AvatarUrl)
            throw new BusinessException("FACE_REFERENCE_CHANGED", "Ảnh chân dung đã thay đổi. Vui lòng bắt đầu xác minh lại.", 409);
    }
    private async Task<DriverSessionResponse> PublishAsync(DriverSession session, CancellationToken ct, string? pendingReason = null)
    {
        var response = Map(session);
        if (pendingReason is not null) response = response with { PendingReason = pendingReason };
        try { await events.ChangedAsync(session.DriverId, response, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning("Session notification failed ({ErrorType})", ex.GetType().Name); }
        return response;
    }
    private static DriverSessionResponse Map(DriverSession s) => new(s.Id, s.StartedAt, s.EndedAt,
        s.EndedAt is null && s.Status == SessionStatus.Active && s.Driver.IsOnline, s.Status,
        s.TotalOnlineSeconds, s.CompletedTripCount, s.EndedAt is not null,
        s.Status == SessionStatus.Closing ? "WAITING_FOR_AUTHORITATIVE_TRIP_SUMMARY" : null,
        s.Driver.Vehicle is { } vehicle ? Vehicle(vehicle) : null);
    public static VehicleSummary Vehicle(DriverVehicle v) => new(v.Id, v.VehicleType, v.Brand, v.Color, v.LicensePlate, v.SeatCount);
    private static BusinessException NotFound() => new("SESSION_NOT_FOUND", "Không tìm thấy phiên của tài xế.", 404);
    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;
}
