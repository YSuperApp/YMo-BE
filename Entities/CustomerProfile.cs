namespace YMo_BE.Entities;

/// <summary>YMo-only optional display name, not a SuperApp identity or credential.</summary>
public sealed class CustomerProfile
{
    public string Issuer { get; set; } = null!;
    public string Subject { get; set; } = null!;
    public string DisplayName { get; set; } = null!;
}
