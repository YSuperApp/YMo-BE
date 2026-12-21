using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.Helpers;

namespace YMo_BE.Services;

public sealed class DriverFileCloudMigration(AppDbContext db, LocalDriverFileStorage local, CloudinaryDriverFileStorage cloud)
{
    public async Task<int> RunAsync(CancellationToken ct)
    {
        var references = new HashSet<(Guid DriverId, string Key)>();
        void Add(Guid driver, string? key)
        {
            if (key is null) return;
            DriverFileKeys.ContentType(driver, key); references.Add((driver, key));
        }
        foreach (var profile in await db.DriverProfiles.AsNoTracking().ToListAsync(ct))
        {
            if (Uri.TryCreate(profile.AvatarUrl, UriKind.Absolute, out var uri) && uri.Scheme == "https") continue;
            Add(profile.Id, profile.AvatarUrl);
        }
        foreach (var doc in await db.DriverDocuments.AsNoTracking().ToListAsync(ct))
        {
            Add(doc.DriverId, doc.IdentityCard?.FrontImageUrl); Add(doc.DriverId, doc.IdentityCard?.BackImageUrl);
            Add(doc.DriverId, doc.DrivingLicense?.FrontImageUrl); Add(doc.DriverId, doc.DrivingLicense?.BackImageUrl);
            Add(doc.DriverId, doc.VehicleRegistration?.FrontImageUrl); Add(doc.DriverId, doc.VehicleRegistration?.BackImageUrl);
            Add(doc.DriverId, doc.VehicleInspection?.DocumentUrl); Add(doc.DriverId, doc.Contract?.FileUrl);
        }
        // Check all referenced source files before making the first remote write.
        foreach (var item in references)
        {
            await using var input = (await local.OpenReadAsync(item.DriverId, item.Key, ct)).Stream;
            if (input.Length is <= 0 or > DriverFileKeys.MaxFileBytes) throw new BusinessException("FILE_MIGRATION_SOURCE_INVALID", "File nguồn bị trống hoặc vượt giới hạn 10 MB.", 400);
        }
        var migrated = 0;
        foreach (var item in references)
        {
            await using var input = (await local.OpenReadAsync(item.DriverId, item.Key, ct)).Stream;
            var expected = await SHA256.HashDataAsync(input, ct); input.Position = 0;
            await cloud.SaveAsync(item.DriverId, item.Key, input, ct);
            await using var downloaded = (await cloud.OpenReadAsync(item.DriverId, item.Key, ct)).Stream;
            var actual = await SHA256.HashDataAsync(downloaded, ct);
            if (!expected.AsSpan().SequenceEqual(actual)) throw new BusinessException("FILE_MIGRATION_VERIFY_FAILED", "Không xác nhận được nội dung file sau khi chuyển lên Cloudinary.", 503);
            migrated++;
        }
        return migrated;
    }
}
