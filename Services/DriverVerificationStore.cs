using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

// Single-instance adapter. Replace with a shared atomic cache for multiple replicas.
public sealed class DriverVerificationStore(IOptions<DriverSessionOptions> options) : IDriverVerificationStore
{
    private sealed class Entry
    {
        public readonly object Gate = new();
        public StartChallenge? Challenge;
        public VerificationResult? Result;
        public Guid Token;
        public bool Consumed;
    }
    private readonly ConcurrentDictionary<Guid, Entry> entries = new();

    public StartChallenge Begin(Guid driverId, Guid vehicleId, DateTimeOffset now, string? referenceKey = null)
    {
        var entry = entries.GetOrAdd(driverId, _ => new());
        lock (entry.Gate)
        {
            entry.Challenge = new(driverId, vehicleId, Guid.NewGuid(), now, now.AddSeconds(options.Value.VerificationLifetimeSeconds),
                referenceKey, RandomNumberGenerator.GetInt32(2) == 0 ? "closer" : "farther");
            entry.Result = null; entry.Token = Guid.Empty; entry.Consumed = false;
            return entry.Challenge;
        }
    }

    public StartChallenge Get(Guid driverId, Guid requestId, DateTimeOffset now)
    {
        var entry = EntryFor(driverId);
        lock (entry.Gate) return Validate(entry, requestId, now);
    }

    public FaceVerificationResponse Verify(Guid driverId, Guid requestId, FaceVerificationDecision decision, DateTimeOffset now)
    {
        var entry = EntryFor(driverId);
        lock (entry.Gate)
        {
            var challenge = Validate(entry, requestId, now);
            if (decision.DriverId != driverId || decision.RequestId != requestId)
                throw new BusinessException("VERIFICATION_BINDING_INVALID", "Kết quả xác minh không thuộc yêu cầu hoặc tài xế này.", 403);
            if (!decision.FaceMatched || !decision.LivenessPassed)
                throw new BusinessException("FACE_VERIFICATION_FAILED", "Xác minh khuôn mặt hoặc người thật không thành công.");
            if (string.IsNullOrWhiteSpace(decision.ReferenceId) || decision.ReferenceId.Length > 200 ||
                decision.VerifiedAt < challenge.CreatedAt.AddSeconds(-5) || decision.VerifiedAt > now.AddSeconds(30))
                throw new BusinessException("VERIFICATION_RESULT_INVALID", "Kết quả xác minh không hợp lệ hoặc đã cũ.");
            if (entry.Result is not null || entry.Consumed)
                throw new BusinessException("VERIFICATION_ALREADY_USED", "Yêu cầu xác minh đã được xử lý.", 409);
            entry.Result = new() { ReferenceId = decision.ReferenceId, VerifiedAt = decision.VerifiedAt.ToUniversalTime(), FaceMatched = true, LivenessPassed = true };
            entry.Token = Guid.NewGuid();
            return new(requestId, entry.Token, challenge.ExpiresAt);
        }
    }

    public VerifiedSessionGrant Consume(Guid driverId, Guid requestId, Guid token, DateTimeOffset now)
    {
        var entry = EntryFor(driverId);
        lock (entry.Gate)
        {
            var challenge = Validate(entry, requestId, now);
            if (entry.Consumed || entry.Result is null || token == Guid.Empty || entry.Token != token)
                throw new BusinessException("VERIFICATION_REQUIRED", "Cần xác minh mới, hợp lệ và chưa sử dụng cho phiên này.", 409);
            entry.Consumed = true;
            return new(challenge, entry.Result);
        }
    }

    private Entry EntryFor(Guid driverId) => entries.TryGetValue(driverId, out var entry) ? entry
        : throw new BusinessException("VERIFICATION_REQUIRED", "Cần kiểm tra điều kiện và xác minh trước khi bắt đầu phiên.", 409);
    private static StartChallenge Validate(Entry entry, Guid requestId, DateTimeOffset now) =>
        entry.Challenge is { } challenge && challenge.RequestId == requestId && now < challenge.ExpiresAt
            ? challenge : throw new BusinessException("VERIFICATION_EXPIRED", "Yêu cầu bắt đầu phiên không còn hiệu lực.", 409);
}
