using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Mail;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using YMo_BE.Data;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Enums;
using YMo_BE.Helpers;

namespace YMo_BE.Services;

public sealed record AdminLoginResult([property: JsonIgnore] string AccessToken, AdminSessionResponse Session);

public sealed class AdminAuthService(AppDbContext db, TimeProvider clock, IOptions<AdminAuthOptions> options, IOptions<DriverJwtOptions> jwt)
{
    private static readonly string DummyHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString("N"), 12);

    public async Task<AdminLoginResult> LoginAsync(AdminLoginRequest request, string? ip, CancellationToken ct)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        if (!MailAddress.TryCreate(email, out var address) || address.Address != email || email.Length > 255)
            throw new BusinessException("EMAIL_INVALID", "Vui lòng sử dụng email đăng nhập quản trị hợp lệ.", 400);
        if (request.Password.Length == 0 || Encoding.UTF8.GetByteCount(request.Password) > 72)
            throw new BusinessException("PASSWORD_INVALID", "Mật khẩu không được để trống hoặc vượt quá 72 byte UTF-8.", 400);
        var settings = jwt.Value; var lifetime = options.Value;
        if (Encoding.UTF8.GetByteCount(settings.SigningKey) < 32 || string.IsNullOrWhiteSpace(settings.Issuer) || string.IsNullOrWhiteSpace(settings.Audience))
            throw new BusinessException("ADMIN_AUTH_NOT_CONFIGURED", "Đăng nhập quản trị chưa được cấu hình đầy đủ.", 503);
        if (lifetime.SessionHours is < 1 or > 24 || lifetime.RememberDays is < 1 or > 14)
            throw new BusinessException("ADMIN_AUTH_NOT_CONFIGURED", "Thời hạn phiên quản trị chưa được cấu hình hợp lệ.", 503);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var account = await db.AdminAccounts.FromSqlInterpolated($"SELECT * FROM \"AdminAccounts\" WHERE \"Email\"={email} FOR UPDATE").SingleOrDefaultAsync(ct);
        var valid = BCrypt.Net.BCrypt.Verify(request.Password, account?.PasswordHash ?? DummyHash);
        if (!valid || account is null) throw InvalidCredentials();
        await LoadDetails(account, ct);
        if (!CanAccess(account)) throw InvalidCredentials();
        var now = clock.GetUtcNow();
        var stamp = new DateTimeOffset(now.UtcTicks - now.UtcTicks % 10, TimeSpan.Zero);
        if (account.LastLoginAt is { } previous && stamp <= previous) stamp = previous.AddTicks(10);
        account.LastLoginAt = stamp; account.UpdatedAt = stamp;
        db.AdminAuditLogs.Add(Audit(account.Id, "admin.login", ip, now,
            JsonSerializer.SerializeToElement(new {rememberMe = request.RememberMe})));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        var expires = request.RememberMe ? now.AddDays(lifetime.RememberDays) : now.AddHours(lifetime.SessionHours);
        Claim[] claims = [new("sub", account.Id.ToString("D")), new("admin_id", account.Id.ToString("D")),
            new("admin_stamp", stamp.UtcTicks.ToString(CultureInfo.InvariantCulture)), new("role", "YMoAdmin"), new("jti", Guid.NewGuid().ToString("N"))];
        var token = new JwtSecurityToken(settings.Issuer, settings.Audience, claims, now.UtcDateTime, expires.UtcDateTime,
            new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey)), SecurityAlgorithms.HmacSha256));
        return new(new JwtSecurityTokenHandler().WriteToken(token), new(User(account), expires));
    }

    public async Task<AdminUserResponse?> ValidateAsync(Guid id, string? stamp, CancellationToken ct)
    {
        if (!long.TryParse(stamp, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)) return null;
        var account = await db.AdminAccounts.AsNoTracking().Include(x => x.Profile).Include(x => x.Role).ThenInclude(x => x!.Department)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        return account is not null && account.LastLoginAt?.UtcTicks == ticks && CanAccess(account) ? User(account) : null;
    }

    public async Task LogoutAsync(Guid id, string? stamp, string? ip, CancellationToken ct)
    {
        if (!long.TryParse(stamp, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)) return;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var account = await db.AdminAccounts.FromSqlInterpolated($"SELECT * FROM \"AdminAccounts\" WHERE \"Id\"={id} FOR UPDATE").SingleOrDefaultAsync(ct);
        if (account?.LastLoginAt?.UtcTicks == ticks)
        {
            account.LastLoginAt = null; account.UpdatedAt = clock.GetUtcNow();
            db.AdminAuditLogs.Add(Audit(id, "admin.logout", ip, clock.GetUtcNow(), null));
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    private async Task LoadDetails(AdminAccount account, CancellationToken ct)
    {
        await db.Entry(account).Reference(x => x.Profile).LoadAsync(ct);
        if (account.RoleId is not null)
        {
            await db.Entry(account).Reference(x => x.Role).LoadAsync(ct);
            if (account.Role is not null) await db.Entry(account.Role).Reference(x => x.Department).LoadAsync(ct);
        }
    }
    private static bool CanAccess(AdminAccount a) => a.Status == AdminAccountStatus.Active && a.Profile is not null &&
        (a.IsSuperAdmin && a.RoleId is null || !a.IsSuperAdmin && a.Role is {IsActive: true, Department.IsActive: true});
    private static AdminUserResponse User(AdminAccount a) => new(a.Id, a.Email, a.Profile.FullName, a.Profile.AvatarUrl, a.Profile.EmployeeCode,
        a.IsSuperAdmin, a.Role?.Code, a.IsSuperAdmin ? "Super Admin" : a.Role!.Name, a.Role?.Department.Name,
        a.IsSuperAdmin ? AdminPermissionCodes.All : a.Role!.Permissions.ToArray());
    private static BusinessException InvalidCredentials() => new("INVALID_CREDENTIALS", "Email hoặc mật khẩu không đúng, hoặc tài khoản chưa được phép truy cập.", 401);
    private static AdminAuditLog Audit(Guid id, string action, string? ip, DateTimeOffset now, JsonElement? data) => new() {
        AdminAccountId = id, Action = action, EntityType = "AdminAccount", EntityId = id.ToString("D"),
        IpAddress = IPAddress.TryParse(ip, out var parsed) ? parsed : null, CreatedAt = now, NewData = data
    };
}
