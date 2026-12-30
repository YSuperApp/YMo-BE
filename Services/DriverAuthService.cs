using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using YMo_BE.Data;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Helpers;

namespace YMo_BE.Services;

public sealed class DriverAuthService(AppDbContext db, TimeProvider clock, IOptions<DriverJwtOptions> options)
{
    // Ensures unknown usernames still incur password verification work.
    private static readonly string DummyHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString("N"), 12);

    public async Task<DriverAuthResponse> RegisterAsync(RegisterDriverRequest request, CancellationToken ct)
    {
        var username = Normalize(request.Username);
        Password(request.Password, registering: true);
        if (await db.DriverAccounts.AnyAsync(x => x.Username == username, ct))
            throw new BusinessException("USERNAME_UNAVAILABLE", "Email này đã được đăng ký.", 409);
        var account = new DriverAccount { Username = username, PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password, 12) };
        var profile = new DriverProfile { AccountId = account.Id, Account = account };
        account.Profile = profile;
        db.DriverAccounts.Add(account);
        db.DriverTripPreferences.Add(new() { DriverId = profile.Id });
        db.DriverWallets.Add(new() { DriverId = profile.Id });
        await db.SaveChangesAsync(ct);
        return Token(profile);
    }

    public async Task<DriverAuthResponse> LoginAsync(LoginDriverRequest request, string? remoteIp, CancellationToken ct)
    {
        var username = Normalize(request.Username);
        Password(request.Password, registering: false);
        var account = await db.DriverAccounts.Include(x => x.Profile).SingleOrDefaultAsync(x => x.Username == username, ct);
        var valid = BCrypt.Net.BCrypt.Verify(request.Password, account?.PasswordHash ?? DummyHash);
        if (!valid || account is null) throw new BusinessException("INVALID_CREDENTIALS", "Email hoặc mật khẩu không đúng.", 401);
        if (account.Profile.Status == YMo_BE.Enums.DriverStatus.Locked)
            throw new BusinessException("DRIVER_ACCOUNT_LOCKED", "Tài khoản tài xế đã bị khóa. Vui lòng liên hệ bộ phận quản lý.", 403);
        account.LastLoginAt = clock.GetUtcNow();
        account.LastLoginDevice = new() { DeviceId = request.Device?.DeviceId, DeviceName = request.Device?.DeviceName,
            Platform = request.Device?.Platform, OSVersion = request.Device?.OSVersion, IPAddress = remoteIp };
        await db.SaveChangesAsync(ct);
        return Token(account.Profile);
    }
    private DriverAuthResponse Token(DriverProfile profile)
    {
        var settings = options.Value;
        var now = clock.GetUtcNow(); var expires = now.AddMinutes(settings.LifetimeMinutes);
        Claim[] claims = [new("sub", profile.AccountId.ToString()), new("driver_id", profile.Id.ToString()), new("role", "Driver"), new("jti", Guid.NewGuid().ToString("N"))];
        var jwt = new JwtSecurityToken(settings.Issuer, settings.Audience, claims, now.UtcDateTime, expires.UtcDateTime,
            new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey)), SecurityAlgorithms.HmacSha256));
        return new(new JwtSecurityTokenHandler().WriteToken(jwt), expires, profile.Id, profile.Status);
    }
    private static string Normalize(string value)
    {
        var username = value.Trim().ToLowerInvariant();
        if (username.Length > 100 || !new EmailAddressAttribute().IsValid(username))
            throw new BusinessException("USERNAME_INVALID", "Username phải là email hợp lệ, tối đa 100 ký tự.", 400);
        return username;
    }
    private static void Password(string value, bool registering)
    {
        if (string.IsNullOrEmpty(value) || Encoding.UTF8.GetByteCount(value) > 72 || registering && value.Length < 12)
            throw new BusinessException("PASSWORD_INVALID", "Mật khẩu đăng ký cần tối thiểu 12 ký tự và không quá 72 byte UTF-8.", 400);
    }
}
