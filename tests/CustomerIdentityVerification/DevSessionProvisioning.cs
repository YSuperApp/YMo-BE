using System.Security.Cryptography;
using System.Text.Json;

namespace CustomerIdentityVerification;
internal static class DevSessionProvisioning
{
    public static void Prepare()
    {
        if (!File.Exists("YMo-BE.csproj")) throw new InvalidOperationException("Run only from the backend repository root.");
        var directory = Path.GetFullPath(".local");
        var server = Path.Combine(directory, "customer-dev-session.env");
        var credential = Path.Combine(directory, "customer-dev-credential.json");
        if (File.Exists(server) || File.Exists(credential)) throw new InvalidOperationException("Private DEV files already exist; refusing to replace credentials.");
        Directory.CreateDirectory(directory);
        var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var values = new Dictionary<string, string> {
            ["CustomerJwt__SigningKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)),
            ["CustomerJwt__Issuer"] = "ymo-customer-dev", ["CustomerJwt__Audience"] = "ymo-user-dev",
            ["CustomerDevSessions__Enabled"] = "true", ["CustomerDevSessions__LifetimeSeconds"] = "300", ["CustomerDevSessions__RequestsPerMinute"] = "10",
            ["CustomerDevSessions__Accounts__0__Alias"] = "test-customer-01", ["CustomerDevSessions__Accounts__0__Subject"] = "dev:test-customer-01",
            ["CustomerDevSessions__Accounts__0__SecretHash"] = BCrypt.Net.BCrypt.HashPassword(secret, workFactor: 12)
        };
        WriteNew(credential, JsonSerializer.Serialize(new { Account = "test-customer-01", Secret = secret }, new JsonSerializerOptions { WriteIndented = true }));
        WriteNew(server, string.Join("\n", values.Select(pair => pair.Key + "='" + pair.Value + "'")) + "\n");
        Console.WriteLine("Private DEV files prepared under ignored .local; no values printed. Verify exclusion before any use. Do not upload credential JSON or enable outside Development.");
    }
    private static void WriteNew(string path, string text)
    {
        using var writer = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)); writer.Write(text);
    }
}
