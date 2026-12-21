namespace YMo_BE.Helpers;

public static class DriverFileKeys
{
    public const int MaxFileBytes = 10 * 1024 * 1024;
    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase) {
        [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".png"] = "image/png", [".webp"] = "image/webp",
        [".svg"] = "image/svg+xml", [".pdf"] = "application/pdf", [".json"] = "application/json"
    };
    public static string ContentType(Guid driverId, string key)
    {
        if (!PrivateDocumentReferences.IsOwned(driverId, key) || key.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('/' or '.' or '-' or '_')))
            throw new BusinessException("FILE_NOT_OWNED", "Không được truy cập file ngoài phạm vi tài xế.", 403);
        if (!Types.TryGetValue(Path.GetExtension(key), out var type))
            throw new BusinessException("FILE_TYPE_INVALID", "Loại file không được hỗ trợ.", 400);
        return type;
    }

    public static async Task<MemoryStream> ReadBoundedAsync(Stream source, CancellationToken ct)
    {
        var output = new MemoryStream();
        try
        {
            var buffer = new byte[81920]; int count;
            while ((count = await source.ReadAsync(buffer, ct)) != 0)
            {
                if (output.Length + count > MaxFileBytes) throw new BusinessException("FILE_TOO_LARGE", "File tối đa 10 MB.", 413);
                await output.WriteAsync(buffer.AsMemory(0, count), ct);
            }
            if (output.Length == 0) throw new BusinessException("FILE_EMPTY", "File không có nội dung.", 400);
            output.Position = 0; return output;
        }
        catch { output.Dispose(); throw; }
    }
}
