using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

public sealed class SelfHostedDriverFaceVerifier : IDriverVideoFaceVerifier
{
    private readonly HttpClient http;
    private readonly IDriverFileStorage files;
    private readonly string token;
    public SelfHostedDriverFaceVerifier(IOptions<DriverFaceOptions> options, HttpClient http, IDriverFileStorage files)
    {
        if (!options.Value.IsConfigured()) throw new InvalidOperationException("Cần cấu hình DriverFace:ServiceUrl và ServiceToken cho dịch vụ nội bộ.");
        http.BaseAddress = new(options.Value.ServiceUrl.TrimEnd('/') + "/");
        this.http = http; this.files = files; token = options.Value.ServiceToken;
    }

    public Task<FaceVerificationDecision> VerifyAsync(Guid driverId, Guid requestId, string providerToken, CancellationToken ct) =>
        throw new BusinessException("FACE_VIDEO_REQUIRED", "Cần quét khuôn mặt bằng camera trước.", 400);

    public async Task EnsureAvailableAsync(CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(3));
        try { using var response = await http.GetAsync("health", timeout.Token); if (!response.IsSuccessStatusCode) throw Unavailable(); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { throw Unavailable(); }
    }

    public async Task<FaceVerificationDecision> VerifyVideoAsync(Guid driverId, Guid requestId, string referenceKey, string motion, Stream video, CancellationToken ct)
    {
        DriverFileKeys.ContentType(driverId, referenceKey);
        if (motion is not ("steady" or "closer" or "farther")) throw new BusinessException("FACE_CHALLENGE_INVALID", "Yêu cầu quét không hợp lệ.", 400);
        var reference = await files.OpenReadAsync(driverId, referenceKey, ct);
        await using var referenceStream = reference.Stream;
        if (reference.ContentType is not ("image/jpeg" or "image/png" or "image/webp") || referenceStream.Length > 5 * 1024 * 1024)
            throw new BusinessException("FACE_REFERENCE_INVALID", "Ảnh chân dung đã duyệt chưa phù hợp để xác minh.");
        await using var content = await DriverFileKeys.ReadBoundedAsync(video, ct);
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(driverId.ToString("D")), "driver_id"); form.Add(new StringContent(requestId.ToString("D")), "request_id");
        form.Add(new StringContent(motion), "motion");
        var clip = new StreamContent(content); clip.Headers.ContentType = new("video/mp4"); form.Add(clip, "video", "capture.mp4");
        var photo = new StreamContent(referenceStream); photo.Headers.ContentType = new(reference.ContentType); form.Add(photo, "reference", Path.GetFileName(referenceKey));
        using var request = new HttpRequestMessage(HttpMethod.Post, "verify") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            await response.Content.LoadIntoBufferAsync(8192);
            if (response.StatusCode == HttpStatusCode.UnprocessableEntity)
            {
                var failure = await response.Content.ReadFromJsonAsync<Failure>(ct);
                throw new BusinessException(failure?.Detail is "FACE_NO_MATCH" ? "FACE_NO_MATCH" : "FACE_VERIFICATION_FAILED", failure?.Detail switch {
                    "REFERENCE_INVALID" => "Ảnh chân dung đã duyệt chưa phù hợp để xác minh.",
                    "FACE_NO_MATCH" => "Khuôn mặt chưa khớp ảnh chân dung đã duyệt.",
                    "FACE_MOTION_REQUIRED" => "Hãy di chuyển theo hướng dẫn rồi nhìn thẳng trở lại.",
                    "FACE_SPOOF_DETECTED" => "Chưa xác nhận được người thật. Hãy quét trực tiếp bằng camera.",
                    "FACE_COUNT_INVALID" => "Chỉ để một khuôn mặt xuất hiện rõ trong khung hình.",
                    _ => "Video chưa đạt yêu cầu. Hãy thử lại ở nơi đủ sáng, không che mặt."
                });
            }
            if (response.StatusCode == HttpStatusCode.Conflict) throw new BusinessException("FACE_VIDEO_REUSED", "Video đã được sử dụng. Vui lòng quét lại.", 409);
            if (!response.IsSuccessStatusCode) throw Unavailable();
            var result = await response.Content.ReadFromJsonAsync<LocalResult>(ct) ?? throw Unavailable();
            if (result.DriverId != driverId || result.RequestId != requestId) throw new BusinessException("VERIFICATION_BINDING_INVALID", "Kết quả xác minh không thuộc yêu cầu này.", 403);
            if (!result.FaceMatched || !result.LivenessPassed || result.Similarity is < 0.5 or > 1 || result.RealScore is < 0.9 or > 1)
                throw new BusinessException("FACE_VERIFICATION_FAILED", "Xác minh khuôn mặt hoặc người thật không thành công.");
            return new(driverId, requestId, result.ReferenceId, result.VerifiedAt, true, true);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { throw Unavailable(); }
    }
    private sealed record Failure(string? Detail);
    private sealed record LocalResult(Guid DriverId, Guid RequestId, string ReferenceId, DateTimeOffset VerifiedAt, bool FaceMatched, bool LivenessPassed, double Similarity, double RealScore);
    private static BusinessException Unavailable() => new("FACE_PROVIDER_UNAVAILABLE", "Dịch vụ xác minh tạm thời chưa sẵn sàng. Vui lòng thử lại sau.", 503);
}
