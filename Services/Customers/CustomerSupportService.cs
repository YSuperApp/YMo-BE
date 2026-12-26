using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;

namespace YMo_BE.Services.Customers;

public sealed class CustomerSupportService(AppDbContext db, IHostEnvironment env, IConfiguration config, TimeProvider clock)
{
    private static BusinessException Unavailable() => new("SUPPORT_UNAVAILABLE", "Hỗ trợ YMo chưa khả dụng.", 503);
    private async Task RequireEnabledAsync(CancellationToken ct)
    {
        if (!env.IsDevelopment() || !config.GetValue<bool>("CustomerSupport:Enabled")) throw Unavailable();
        try
        {
            if (!(await db.Database.GetAppliedMigrationsAsync(ct)).Contains(CustomerSupportInitialization.Migration)) throw Unavailable();
        }
        catch (DbException) { throw Unavailable(); }
    }

    public static string Validate(CreateCustomerSupportInput input)
    {
        if (input.RequestId == Guid.Empty || input.TripId == Guid.Empty ||
            input.Category is not ("trip" or "payment" or "technical" or "feedback") ||
            input.Message is null || input.Message.Length > 1000 ||
            input.Message.Any(c => (char.IsControl(c) && c != '\n' && c != '\r') ||
                char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format) ||
            input.Message.Trim().Length < 5)
            throw new BusinessException("SUPPORT_INVALID", "Nội dung phản hồi không hợp lệ (5–1000 ký tự).", 400);
        return input.Message.Trim();
    }

    public async Task<CustomerSupportReceipt[]> ListAsync(CustomerIdentity owner, CancellationToken ct)
    {
        await RequireEnabledAsync(ct);
        return await db.Set<YMo_BE.Entities.CustomerSupportRequest>().AsNoTracking()
            .Where(x => x.Issuer == owner.Issuer && x.Subject == owner.Subject)
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.RequestId).Take(20)
            .Select(x => new CustomerSupportReceipt(x.RequestId, x.Category, x.CreatedAt)).ToArrayAsync(ct);
    }

    public async Task<CustomerSupportReceipt> SubmitAsync(CustomerIdentity owner, CreateCustomerSupportInput input, CancellationToken ct)
    {
        await RequireEnabledAsync(ct);
        var message = Validate(input);
        var existing = db.Set<YMo_BE.Entities.CustomerSupportRequest>().AsNoTracking()
            .Where(x => x.Issuer == owner.Issuer && x.Subject == owner.Subject && x.RequestId == input.RequestId);
        // A replay can recover a committed request even if a trip was later removed.
        var row = await existing.SingleOrDefaultAsync(ct);
        if (row is null)
        {
            if (input.TripId is Guid tripId && !await db.DispatchTrips.AsNoTracking().AnyAsync(x =>
                x.Id == tripId && x.CustomerIssuer == owner.Issuer && x.CustomerSubject == owner.Subject && x.BookingQuoteNonce != null, ct))
                throw new BusinessException("SUPPORT_TRIP_NOT_FOUND", "Không tìm thấy chuyến đi.", 404);
            var now = clock.GetUtcNow();
            await db.Database.ExecuteSqlInterpolatedAsync($"""INSERT INTO "CustomerSupportRequests" ("Issuer","Subject","RequestId","TripId","Category","Message","CreatedAt") VALUES ({owner.Issuer},{owner.Subject},{input.RequestId},{input.TripId},{input.Category},{message},{now}) ON CONFLICT ("Issuer","Subject","RequestId") DO NOTHING""", ct);
            row = await existing.SingleAsync(ct);
        }
        if (row.Category != input.Category || row.TripId != input.TripId || row.Message != message)
            throw new BusinessException("SUPPORT_REQUEST_CONFLICT", "Mã phản hồi đã được dùng cho nội dung khác.", 409);
        return new(row.RequestId, row.Category, row.CreatedAt);
    }
}
