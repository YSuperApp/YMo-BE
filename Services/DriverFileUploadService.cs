using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

public sealed record DriverFileUploadResponse(string Key, string ContentType, long Size);

public sealed class DriverFileUploadService(IDriverFileStorage storage)
{
    public async Task<DriverFileUploadResponse> UploadAsync(Guid driverId, IFormFile file, CancellationToken ct)
    {
        if (file.Length <= 0) throw new BusinessException("FILE_EMPTY", "Vui lòng chọn file có nội dung.", 400);
        if (file.Length > DriverFileKeys.MaxFileBytes) throw new BusinessException("FILE_TOO_LARGE", "File tối đa 10 MB.", 413);
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension is not (".jpg" or ".jpeg" or ".png" or ".webp" or ".pdf"))
            throw new BusinessException("FILE_TYPE_INVALID", "Chỉ hỗ trợ JPEG, PNG, WebP và PDF.", 400);
        await using var input = file.OpenReadStream();
        await using var content = await DriverFileKeys.ReadBoundedAsync(input, ct);
        if (!ValidSignature(extension, content.GetBuffer().AsSpan(0, checked((int)content.Length))))
            throw new BusinessException("FILE_CONTENT_INVALID", "Nội dung file không đúng định dạng.", 400);
        var key = $"drivers/{driverId:D}/uploads/{Guid.NewGuid():N}{extension}";
        await storage.SaveAsync(driverId, key, content, ct);
        return new(key, DriverFileKeys.ContentType(driverId, key), content.Length);
    }

    private static bool ValidSignature(string extension, ReadOnlySpan<byte> bytes) => extension switch {
        ".jpg" or ".jpeg" => bytes.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }),
        ".png" => bytes.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
        ".webp" => bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes.Slice(8, 4).SequenceEqual("WEBP"u8),
        ".pdf" => bytes.StartsWith("%PDF-"u8), _ => false
    };
}
