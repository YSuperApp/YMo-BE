namespace YMo_BE.Entities;

public class DriverAccount
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public DateTimeOffset? LastLoginAt { get; set; }
    public LoginDevice? LastLoginDevice { get; set; }
    public DriverProfile Profile { get; set; } = null!;
}
