using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace YMo_BE.Helpers;

public sealed class CustomerDevSessionOptions
{
    public bool Enabled { get; set; }
    public int LifetimeSeconds { get; set; } = 300;
    public int RequestsPerMinute { get; set; } = 10;
    public List<CustomerDevAccount> Accounts { get; set; } = [];
}
public sealed class CustomerDevAccount
{
    public string Alias { get; set; } = "";
    public string Subject { get; set; } = "";
    public string SecretHash { get; set; } = "";
}
public sealed class CustomerDevSessionValidator(IHostEnvironment environment, IConfiguration configuration) : IValidateOptions<CustomerDevSessionOptions>
{
    public ValidateOptionsResult Validate(string? name, CustomerDevSessionOptions value)
    {
        // Production never issues DEV sessions, even if a stale Enabled flag is present.
        if (!environment.IsDevelopment() || !value.Enabled) return ValidateOptionsResult.Success;
        var accounts = value.Accounts;
        var valid = value.LifetimeSeconds is >= 30 and <= 900 && value.RequestsPerMinute is >= 1 and <= 30 &&
            accounts.Count is >= 1 and <= 10 && accounts.All(a =>
                Regex.IsMatch(a.Alias, @"\A[A-Za-z0-9_-]{1,48}\z") && a.Subject.StartsWith("dev:", StringComparison.Ordinal) &&
                a.Subject.Length is > 4 and <= 128 && a.Subject == a.Subject.Trim() && !a.Subject.Any(char.IsControl) &&
                Regex.IsMatch(a.SecretHash, @"^\$2[aby]\$12\$[./A-Za-z0-9]{53}\z")) &&
            accounts.Select(a => a.Alias).Distinct(StringComparer.Ordinal).Count() == accounts.Count &&
            accounts.Select(a => a.Subject).Distinct(StringComparer.Ordinal).Count() == accounts.Count &&
            Encoding.UTF8.GetByteCount(configuration["CustomerJwt:SigningKey"] ?? "") >= 32 &&
            !string.IsNullOrWhiteSpace(configuration["CustomerJwt:Issuer"]) && !string.IsNullOrWhiteSpace(configuration["CustomerJwt:Audience"]);
        return valid ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail("Enabled CustomerDevSessions requires valid test accounts, bounded lifetime/rate and CustomerJwt configuration.");
    }
}
