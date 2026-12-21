using System.Net;
using System.Security.Cryptography;
using System.Text;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Microsoft.Extensions.Options;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

public sealed class CloudinaryDriverFileStorage : IDriverFileStorage
{
    private readonly Cloudinary cloud;
    private readonly HttpClient http;
    private readonly TimeProvider clock;
    public CloudinaryDriverFileStorage(IOptions<CloudinaryStorageOptions> options, HttpClient http, TimeProvider clock)
    {
        var settings = options.Value;
        if (!settings.IsConfigured()) throw new InvalidOperationException("Cần cấu hình Cloudinary:CloudName, ApiKey và ApiSecret ở Backend.");
        cloud = new(new Account(settings.CloudName, settings.ApiKey, settings.ApiSecret));
        cloud.Api.Secure = true; cloud.Api.Client = http;
        this.http = http; this.clock = clock;
    }

    public async Task SaveAsync(Guid driverId, string key, Stream source, CancellationToken ct)
    {
        DriverFileKeys.ContentType(driverId, key);
        await using var buffer = await DriverFileKeys.ReadBoundedAsync(source, ct);
        var publicId = PublicId(driverId, key);
        try
        {
            var result = await cloud.UploadAsync(new RawUploadParams {
                File = new FileDescription(Path.GetFileName(key), buffer), PublicId = publicId,
                Type = "authenticated", Overwrite = true, Invalidate = true,
            }, "raw", ct);
            if (result.Error is not null || (int)result.StatusCode is < 200 or >= 300 || result.PublicId != publicId || result.Type != "authenticated")
                throw Unavailable();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or Newtonsoft.Json.JsonException) { throw Unavailable(); }
    }

    public async Task<DriverStoredFile> OpenReadAsync(Guid driverId, string key, CancellationToken ct)
    {
        var contentType = DriverFileKeys.ContentType(driverId, key);
        var uri = new Uri(cloud.DownloadPrivate(PublicId(driverId, key), attachment: false,
            type: "authenticated", expiresAt: clock.GetUtcNow().AddSeconds(60).ToUnixTimeSeconds(), resourceType: "raw"));
        try
        {
            for (var redirect = 0; redirect < 4; redirect++)
            {
                if (uri.Scheme != "https" || uri.Host is not ("api.cloudinary.com" or "res.cloudinary.com")) throw Unavailable();
                using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
                if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Redirect or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect or HttpStatusCode.SeeOther)
                {
                    if (response.Headers.Location is not { } location) throw Unavailable();
                    uri = new Uri(uri, location); continue;
                }
                if (response.StatusCode == HttpStatusCode.NotFound) throw new BusinessException("FILE_NOT_FOUND", "Không tìm thấy file của tài xế.", 404);
                if (!response.IsSuccessStatusCode) throw Unavailable();
                if (response.Content.Headers.ContentLength > DriverFileKeys.MaxFileBytes) throw new BusinessException("FILE_TOO_LARGE", "File tối đa 10 MB.", 413);
                await using var input = await response.Content.ReadAsStreamAsync(ct);
                return new(await DriverFileKeys.ReadBoundedAsync(input, ct), contentType);
            }
            throw Unavailable();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { throw Unavailable(); }
    }

    // Root-level ID: no Cloudinary folders; the existing private database key stays unchanged.
    private static string PublicId(Guid driverId, string key) => $"{driverId:N}-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant()}{Path.GetExtension(key).ToLowerInvariant()}";
    private static BusinessException Unavailable() => new("FILE_STORAGE_UNAVAILABLE", "Dịch vụ lưu file chưa sẵn sàng. Vui lòng thử lại sau.", 503);
}
