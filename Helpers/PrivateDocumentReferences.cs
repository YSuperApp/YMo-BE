namespace YMo_BE.Helpers;

public static class PrivateDocumentReferences
{
    public static bool IsOwned(Guid driverId, string? key) =>
        !string.IsNullOrWhiteSpace(key) && key.Length <= 512 &&
        key.StartsWith($"drivers/{driverId:D}/", StringComparison.Ordinal) &&
        !key.Contains("..", StringComparison.Ordinal) && !key.Contains('\\') &&
        !key.Contains('?') && !key.Contains('#') && !key.Any(char.IsControl) &&
        !key.Contains('%') && !Uri.TryCreate(key, UriKind.Absolute, out _);

    public static void ValidateOptional(Guid driverId, params string?[] keys)
    {
        if (keys.Any(key => key is not null && !IsOwned(driverId, key)))
            throw new BusinessException("INVALID_PRIVATE_REFERENCE", "Giấy tờ phải dùng storage key riêng của tài xế; không chấp nhận URL công khai.", 400);
    }
}
