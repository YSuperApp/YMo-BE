using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;

namespace YMo_BE.Services.Customers;

public sealed partial class CustomerProfileService(AppDbContext db, IHostEnvironment env, IConfiguration config)
{
    private static BusinessException Unavailable() => new("PROFILE_UNAVAILABLE", "Hồ sơ YMo chưa khả dụng.", 503);
    private async Task RequireEnabledAsync(CancellationToken ct)
    {
        if (!env.IsDevelopment() || !config.GetValue<bool>("CustomerProfiles:Enabled")) throw Unavailable();
        try
        {
            if (!(await db.Database.GetAppliedMigrationsAsync(ct)).Contains(CustomerProfileInitialization.Migration)) throw Unavailable();
        }
        catch (DbException) { throw Unavailable(); }
    }

    // Minimal names only: no control/bidi characters, invisible format characters or arbitrary markup.
    // Combining marks support Vietnamese without forcing an identity normalization.
    [GeneratedRegex(@"\A[\p{L}\p{M}\p{Nd} .’'\-]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();
    public static string? Normalize(string? input)
    {
        if (input is null) return null;
        var name = input.Trim(' ');
        if (input.Length > 80 || name.Length == 0 || !NamePattern().IsMatch(name) || !name.Any(char.IsLetterOrDigit))
            throw new BusinessException("PROFILE_INVALID", "Tên hiển thị không hợp lệ (tối đa 80 ký tự).", 400);
        return name;
    }

    public async Task<CustomerProfileResponse> ReadAsync(CustomerIdentity owner, CancellationToken ct)
    {
        await RequireEnabledAsync(ct);
        var name = await db.Set<YMo_BE.Entities.CustomerProfile>().AsNoTracking()
            .Where(p => p.Issuer == owner.Issuer && p.Subject == owner.Subject)
            .Select(p => p.DisplayName).SingleOrDefaultAsync(ct);
        return new(name);
    }

    public async Task<CustomerProfileResponse> UpdateAsync(CustomerIdentity owner, UpdateCustomerProfileInput input, CancellationToken ct)
    {
        await RequireEnabledAsync(ct);
        var name = Normalize(input.DisplayName);
        // Parameterized, atomic owner-key operations; no race between a first read and insert.
        if (name is null)
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"CustomerProfiles\" WHERE \"Issuer\"={owner.Issuer} AND \"Subject\"={owner.Subject}", ct);
        else
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"CustomerProfiles\" (\"Issuer\", \"Subject\", \"DisplayName\") VALUES ({owner.Issuer}, {owner.Subject}, {name}) ON CONFLICT (\"Issuer\", \"Subject\") DO UPDATE SET \"DisplayName\"=EXCLUDED.\"DisplayName\"", ct);
        return new(name);
    }
}
