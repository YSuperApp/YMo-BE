using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;

namespace YMo_BE.Services;

/// <summary>Single-instance, test-account-only sessions. Restart, logout or re-login revokes the old token.</summary>
public sealed class CustomerDevSessionService(IOptions<CustomerDevSessionOptions> options, IHostEnvironment environment, IConfiguration configuration, TimeProvider? clock = null)
{
    public const string ModeClaim = "customer_session_mode";
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly Dictionary<string, (string Id, DateTimeOffset Expiry)> sessions = new(StringComparer.Ordinal);
    private readonly object gate = new();
    public bool Enabled => environment.IsDevelopment() && options.Value.Enabled;
    public CustomerDevSessionResponse Issue(CustomerDevSessionInput input)
    {
        RequireEnabled();
        if (Encoding.UTF8.GetByteCount(input.Secret) > 72) throw new BusinessException("DEV_SESSION_INPUT", "Thông tin thử nghiệm không hợp lệ.", 400);
        var settings = options.Value;
        var account = settings.Accounts.SingleOrDefault(a => a.Alias == input.Account);
        bool matches;
        try { matches = BCrypt.Net.BCrypt.Verify(input.Secret, account?.SecretHash ?? settings.Accounts[0].SecretHash); }
        catch (Exception ex) when (ex is ArgumentException or BCrypt.Net.SaltParseException) {
            throw new BusinessException("DEV_SESSION_CONFIGURATION", "Phiên thử nghiệm chưa sẵn sàng.", 503);
        }
        if (account is null || !matches) throw new BusinessException("DEV_SESSION_DENIED", "Thông tin thử nghiệm không hợp lệ.", 401);
        var now = DateTimeOffset.FromUnixTimeSeconds(time.GetUtcNow().ToUnixTimeSeconds());
        var expiry = now.AddSeconds(settings.LifetimeSeconds);
        var id = Guid.NewGuid().ToString("N");
        var issuer = configuration["CustomerJwt:Issuer"]!;
        var claims = new[] { new Claim("sub", account.Subject), new Claim("role", "Customer"), new Claim(ModeClaim, "dev"),
            new Claim("jti", id), new Claim("iat", now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), ClaimValueTypes.Integer64) };
        var token = new JwtSecurityToken(issuer, configuration["CustomerJwt:Audience"], claims, now.UtcDateTime, expiry.UtcDateTime,
            new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["CustomerJwt:SigningKey"]!)), SecurityAlgorithms.HmacSha256));
        var encoded = new JwtSecurityTokenHandler().WriteToken(token);
        lock (gate) sessions[account.Subject] = (id, expiry);
        return new(encoded, "Bearer", expiry, new(issuer, account.Subject));
    }
    public bool IsActive(ClaimsPrincipal principal)
    {
        if (!Enabled || !CustomerIdentity.TryRead(principal, out var identity) || identity!.Issuer != configuration["CustomerJwt:Issuer"] ||
            !Single(principal, ModeClaim, out var mode) || mode != "dev" || !Single(principal, "jti", out var id)) return false;
        lock (gate) return sessions.TryGetValue(identity.Subject, out var session) && session.Id == id && time.GetUtcNow() < session.Expiry;
    }
    public void Revoke(ClaimsPrincipal principal)
    {
        RequireEnabled();
        if (!CustomerIdentity.TryRead(principal, out var identity) || !Single(principal, "jti", out var id)) return;
        lock (gate) if (sessions.TryGetValue(identity!.Subject, out var session) && session.Id == id) sessions.Remove(identity.Subject);
    }
    public void RequireEnabled()
    {
        if (!Enabled) throw new BusinessException("DEV_SESSION_UNAVAILABLE", "Không tìm thấy dịch vụ.", 404);
    }
    private static bool Single(ClaimsPrincipal principal, string name, out string value)
    {
        var claims = principal.FindAll(name).ToArray(); value = claims.Length == 1 ? claims[0].Value : ""; return value.Length > 0;
    }
}
