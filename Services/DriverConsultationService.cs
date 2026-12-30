using System.Data;
using System.Globalization;
using System.Linq.Expressions;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Helpers;

namespace YMo_BE.Services;

public sealed class DriverConsultationService(AppDbContext db, TimeProvider clock)
{
    private static BusinessException Invalid(string message) => new("CONSULTATION_INVALID", message, 400);
    private static BusinessException Conflict() => new("CONSULTATION_CONFLICT", "Yêu cầu đã được nhân viên khác nhận hoặc trạng thái đã thay đổi. Vui lòng tải lại.", 409);
    private static bool InvalidText(string text, bool multiline = false) => text.Any(c =>
        (char.IsControl(c) && !(multiline && c is '\n' or '\r')) || char.GetUnicodeCategory(c) == UnicodeCategory.Format);
    private static readonly Expression<Func<DriverConsultationRequest, DriverConsultationRow>> Row = x => new(x.Id, x.FullName, x.PhoneNumber,
        x.AreaCode, x.VehicleType, x.Status, x.HandledByAdminId, x.HandledByAdmin == null ? null : x.HandledByAdmin.Profile == null ? x.HandledByAdmin.Email : x.HandledByAdmin.Profile.FullName,
        x.Note, x.CreatedAt, x.UpdatedAt, x.ConsultedAt);

    public async Task<DriverConsultationReceipt> SubmitAsync(CreateDriverConsultation input, CancellationToken ct)
    {
        if (input.RequestId == Guid.Empty || input.FullName is null || input.FullName.Length > 100 || input.FullName.Trim().Length < 2 || InvalidText(input.FullName) ||
            input.PhoneNumber is null || input.PhoneNumber.Length > 30 || input.AreaCode is not ("hcm" or "hanoi" or "danang" or "other") || input.VehicleType is not ("bike" or "car"))
            throw Invalid("Vui lòng kiểm tra họ tên, số điện thoại, khu vực và phương tiện.");
        var phone = Regex.Replace(input.PhoneNumber, @"[\s().-]", "");
        if (phone.StartsWith("+84", StringComparison.Ordinal)) phone = "0" + phone[3..];
        if (!Regex.IsMatch(phone, @"\A0[35789][0-9]{8}\z")) throw Invalid("Vui lòng nhập số di động Việt Nam hợp lệ.");
        var name = input.FullName.Trim(); var now = clock.GetUtcNow();
        // A request token survives network retries; no public lookup by phone or name.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "DriverConsultationRequests" ("Id","FullName","PhoneNumber","AreaCode","VehicleType","Status","Note","CreatedAt","UpdatedAt")
            VALUES ({input.RequestId},{name},{phone},{input.AreaCode},{input.VehicleType},'New','',{now},{now}) ON CONFLICT ("Id") DO NOTHING
            """, ct);
        var row = await db.DriverConsultationRequests.AsNoTracking().SingleAsync(x => x.Id == input.RequestId, ct);
        if (row.FullName != name || row.PhoneNumber != phone || row.AreaCode != input.AreaCode || row.VehicleType != input.VehicleType)
            throw new BusinessException("CONSULTATION_TOKEN_CONFLICT", "Mã gửi yêu cầu đã được sử dụng cho nội dung khác.", 409);
        return new(row.Id, row.CreatedAt);
    }

    public async Task<DriverConsultationPage> ListAsync(DriverConsultationQuery input, CancellationToken ct)
    {
        if (input.Page is < 1 or > 1000000 || input.PageSize is < 1 or > 50 || (input.Search?.Length ?? 0) > 100 ||
            !string.IsNullOrEmpty(input.Status) && input.Status is not ("New" or "InProgress" or "Completed")) throw Invalid("Bộ lọc tư vấn không hợp lệ.");
        var query = db.DriverConsultationRequests.AsNoTracking(); var search = input.Search?.Trim();
        if (!string.IsNullOrEmpty(search)) { var lower = search.ToLowerInvariant(); var phone = Regex.Replace(search, @"[\s().-]", "").Replace("+84", "0");
            query = query.Where(x => x.FullName.ToLower().Contains(lower) || x.PhoneNumber.Contains(phone)); }
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var counts = await query.GroupBy(x => x.Status).Select(g => new { Status = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Status, x => x.Count, ct);
        var total = string.IsNullOrEmpty(input.Status) ? counts.Values.Sum() : counts.GetValueOrDefault(input.Status);
        if (!string.IsNullOrEmpty(input.Status)) query = query.Where(x => x.Status == input.Status);
        var items = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((input.Page - 1) * input.PageSize).Take(input.PageSize).Select(Row).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return new(items, input.Page, input.PageSize, total, counts.GetValueOrDefault("New"), counts.GetValueOrDefault("InProgress"), counts.GetValueOrDefault("Completed"));
    }

    public async Task<DriverConsultationRow> ClaimAsync(Guid id, Guid adminId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await db.DriverConsultationRequests.Where(x => x.Id == id && x.Status == "New" && x.HandledByAdminId == null)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.HandledByAdminId, adminId).SetProperty(x => x.Status, "InProgress").SetProperty(x => x.UpdatedAt, now), ct);
        var row = await GetAsync(id, ct);
        if (row.HandledByAdminId != adminId || row.Status != "InProgress") throw Conflict();
        return row;
    }

    public async Task<DriverConsultationRow> UpdateAsync(Guid id, Guid adminId, UpdateDriverConsultation input, CancellationToken ct)
    {
        if (input.Note is null || input.Note.Length > 2000 || InvalidText(input.Note, true)) throw Invalid("Ghi chú tối đa 2.000 ký tự.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var row = await db.DriverConsultationRequests.FromSqlInterpolated($"""SELECT * FROM "DriverConsultationRequests" WHERE "Id" = {id} FOR UPDATE""").AsNoTracking().SingleOrDefaultAsync(ct)
            ?? throw new BusinessException("CONSULTATION_NOT_FOUND", "Không tìm thấy yêu cầu tư vấn.", 404);
        var note = input.Note.Trim();
        if (row.HandledByAdminId != adminId || row.Status == "New" || row.Status == "Completed" && (!input.Complete || row.Note != note)) throw Conflict();
        if (row.Status != "Completed") {
            var now = clock.GetUtcNow(); var status = input.Complete ? "Completed" : "InProgress";
            DateTimeOffset? consultedAt = input.Complete ? now : null;
            await db.DriverConsultationRequests.Where(x => x.Id == id).ExecuteUpdateAsync(set =>
                set.SetProperty(x => x.Note, note).SetProperty(x => x.UpdatedAt, now)
                    .SetProperty(x => x.Status, status).SetProperty(x => x.ConsultedAt, consultedAt), ct);
        }
        await tx.CommitAsync(ct); return await GetAsync(id, ct);
    }
    private async Task<DriverConsultationRow> GetAsync(Guid id, CancellationToken ct) =>
        await db.DriverConsultationRequests.AsNoTracking().Where(x => x.Id == id).Select(Row).SingleOrDefaultAsync(ct)
        ?? throw new BusinessException("CONSULTATION_NOT_FOUND", "Không tìm thấy yêu cầu tư vấn.", 404);
}
