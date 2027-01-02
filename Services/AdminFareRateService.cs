using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Enums;
using YMo_BE.Helpers;
using YMo_BE.Services.Customers;

namespace YMo_BE.Services;

public sealed class AdminFareRateService(AppDbContext db,TimeProvider clock)
{
    private Task<List<FareRateTier>> ActiveAsync(CancellationToken ct)=>db.FareRateTiers.AsNoTracking().Where(x=>x.IsActive)
        .OrderBy(x=>x.VehicleType).ThenBy(x=>x.SeatCount).ThenBy(x=>x.FromDistanceMeters).ToListAsync(ct);

    private static string Version(IReadOnlyList<FareRateTier> rows)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        JsonSerializer.Serialize(rows.OrderBy(x=>x.Id).Select(x=>new{x.Id,x.VehicleType,x.SeatCount,x.FromDistanceMeters,x.ToDistanceMeters,x.PricePerKm})))));

    private static AdminFareRateSettings View(IReadOnlyList<FareRateTier> rows)
    {
        var tiers=rows.Select(CustomerFareRates.ToTier).ToArray();
        var valid=CustomerFarePolicy.IsValidSchedule(tiers);
        return new(Version(rows),valid?"active":rows.Count==0?"missing":"invalid",CustomerFarePolicy.Currency,
            CustomerFarePolicy.MinimumBillableDistanceMeters,rows.Count==0?null:rows.Max(x=>x.UpdatedAt),valid?tiers:CustomerFarePolicy.Approved);
    }

    public async Task<AdminFareRateSettings> GetAsync(CancellationToken ct)=>View(await ActiveAsync(ct));

    public async Task<AdminFareRateSettings> ChangeAsync(Guid actor,ChangeFareRatesInput input,CancellationToken ct)
    {
        if(input.ExpectedVersion is null||input.ExpectedVersion.Length!=64||input.ExpectedVersion.Any(c=>!Uri.IsHexDigit(c))||
            !CustomerFarePolicy.IsValidSchedule(input.Tiers)||input.Note is null||input.Note.Length>500||
            input.Note.Any(c=>char.IsControl(c)&&c is not ('\r' or '\n' or '\t')))
            throw new BusinessException("FARE_RATES_INVALID","Bảng giá phải đủ 3 loại xe, mỗi loại 1–12 bậc km liên tục; đơn giá là số nguyên từ 1 đến 1.000.000đ/km.",400);
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        // Share the existing fare table's statement-trigger lock and DEV initializer lock.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1945728310)",ct);
        var before=await ActiveAsync(ct);
        if(Version(before)!=input.ExpectedVersion)
            throw new BusinessException("FARE_RATES_CONFLICT","Bảng giá đã được người khác thay đổi. Vui lòng tải lại trước khi lưu.",409);
        await db.FareRateTiers.Where(x=>x.IsActive).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.IsActive,false),ct);
        var now=clock.GetUtcNow();
        db.FareRateTiers.AddRange(input.Tiers!.Select(t=>new FareRateTier {
            VehicleType=t.Vehicle=="motorcycle"?VehicleType.Motorcycle:VehicleType.Car,
            SeatCount=t.Vehicle switch {"car4"=>4,"car7"=>7,_=>0},FromDistanceMeters=t.FromDistanceMeters,
            ToDistanceMeters=t.ToDistanceMeters,PricePerKm=t.PricePerKm,IsActive=true,UpdatedAt=now
        }));
        db.AdminAuditLogs.Add(new AdminAuditLog {AdminAccountId=actor,Action="fare-rates.update",EntityType="FareRateTiers",
            OldData=JsonSerializer.SerializeToElement(before.Select(CustomerFareRates.ToTier)),NewData=JsonSerializer.SerializeToElement(input.Tiers),
            Description=input.Note.Trim(),CreatedAt=now});
        await db.SaveChangesAsync(ct);
        var result=await GetAsync(ct);await tx.CommitAsync(ct);return result;
    }
}
