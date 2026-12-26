namespace YMo_BE.Helpers;

public sealed class AdminAuthOptions
{
    public int SessionHours { get; set; } = 8;
    public int RememberDays { get; set; } = 7;
}
