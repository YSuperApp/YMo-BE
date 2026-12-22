using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using YMo_BE.Entities;
using YMo_BE.Enums;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;
using YMo_BE.Services;

namespace YMo_BE.Data;

public sealed record DriverDemoSeedResult(Guid DriverId, bool Created, int FileCount);

public sealed class DriverDemoSeeder(AppDbContext db, IDriverFileStorage files, IHostEnvironment environment,
    TimeProvider clock, IOptions<DriverSessionOptions> options)
{
    public const string Username = "driver@gmail.com";
    public static readonly Guid DriverId = Guid.Parse("d3e00001-1998-4815-8000-000000000001");
    private static readonly Guid AccountId = Guid.Parse("d3e00001-1998-4815-8000-000000000002");
    private static readonly Guid VehicleId = Guid.Parse("d3e00001-1998-4815-8000-000000000003");
    private const string DemoPassword = "12345678";

    public async Task<DriverDemoSeedResult> SeedAsync(CancellationToken ct)
    {
        if (!environment.IsDevelopment() && !environment.IsEnvironment("Testing"))
            throw new InvalidOperationException("Driver demo seed chỉ được chạy trong Development hoặc Testing.");
        var sourceDirectory = Path.Combine(environment.ContentRootPath, "SeedAssets", "DriverDemo");
        string[] sourceFiles = ["avatar.jpg", "credits.json"];
        if (sourceFiles.Any(name => !File.Exists(Path.Combine(sourceDirectory, name))))
            throw new InvalidOperationException("Thiếu ảnh hoặc thông tin nguồn trong SeedAssets/DriverDemo; không tạo dữ liệu demo không đầy đủ.");
        foreach (var name in sourceFiles.Where(name => name.EndsWith(".jpg", StringComparison.Ordinal)))
        {
            using var image = File.OpenRead(Path.Combine(sourceDirectory, name));
            if (image.ReadByte() != 0xFF || image.ReadByte() != 0xD8) throw new InvalidOperationException("Ảnh demo phải là file JPEG hợp lệ.");
        }
        if ((await db.Database.GetPendingMigrationsAsync(ct)).Any())
            throw new InvalidOperationException("Cần chạy dotnet ef database update trước khi seed demo.");

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // One controlled dataset, serialized across processes without adding a schema/table.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(772031001)", ct);
        var account = await db.DriverAccounts.SingleOrDefaultAsync(x => x.Username == Username || x.Id == AccountId, ct);
        if (account is not null && (account.Id != AccountId || account.Username != Username))
            throw new InvalidOperationException("Tài khoản/email đã tồn tại ngoài bộ demo; không ghi đè tài khoản đó.");
        var created = account is null;
        var profile = await db.DriverProfiles.FromSqlInterpolated($"SELECT * FROM \"DriverProfiles\" WHERE \"Id\"={DriverId} FOR UPDATE").SingleOrDefaultAsync(ct);
        if (profile is not null && profile.AccountId != AccountId) throw new InvalidOperationException("DriverId demo đã được sử dụng bởi tài khoản khác.");
        if (await db.DriverSessions.AnyAsync(x => x.DriverId == DriverId && x.EndedAt == null, ct))
            throw new InvalidOperationException("Tài xế demo còn phiên chưa chốt; hãy kết thúc phiên trước. Seeder không xóa phiên.");

        var now = clock.GetUtcNow(); var today = DriverTime.LocalDate(now); var prefix = $"drivers/{DriverId:D}/demo/";
        foreach (var name in sourceFiles)
        {
            await using var input = File.OpenRead(Path.Combine(sourceDirectory, name));
            await files.SaveAsync(DriverId, prefix + name, input, ct);
        }
        var artwork = DriverDemoArtwork.Create();
        foreach (var (name, content) in artwork)
        {
            await using var input = new MemoryStream(content, writable: false);
            await files.SaveAsync(DriverId, prefix + name, input, ct);
        }
        if (account is null) { account = new() { Id = AccountId, Username = Username }; db.DriverAccounts.Add(account); }
        if (created || !BCrypt.Net.BCrypt.Verify(DemoPassword, account.PasswordHash)) account.PasswordHash = BCrypt.Net.BCrypt.HashPassword(DemoPassword, 12);
        if (profile is null) { profile = new() { Id = DriverId, AccountId = AccountId, Account = account }; db.DriverProfiles.Add(profile); }
        profile.FullName = "Nguyễn Minh Hoàng"; profile.AvatarUrl = prefix + "avatar.jpg"; profile.DateOfBirth = new(1998, 8, 15);
        profile.Gender = Gender.Male; profile.OperatingArea = "TP. Hồ Chí Minh"; profile.Status = DriverStatus.Active; profile.IsOnline = false;
        if (profile.RatingCount == 0) profile.AverageRating = 5m;

        var vehicle = await db.DriverVehicles.SingleOrDefaultAsync(x => x.DriverId == DriverId || x.Id == VehicleId, ct);
        if (vehicle is not null && (vehicle.DriverId != DriverId || vehicle.Id != VehicleId)) throw new InvalidOperationException("Phương tiện demo có liên kết khác; không ghi đè.");
        if (vehicle is null) { vehicle = new() { Id = VehicleId, DriverId = DriverId, CreatedAt = now }; db.DriverVehicles.Add(vehicle); }
        vehicle.VehicleType = VehicleType.Motorcycle; vehicle.Brand = "Honda"; vehicle.Color = "Xanh dương";
        vehicle.LicensePlate = "59-X1 000.00"; vehicle.SeatCount = 2; vehicle.Status = VehicleStatus.Approved; vehicle.UpdatedAt = now;

        var personal = await db.DriverDocuments.SingleOrDefaultAsync(x => x.DriverId == DriverId, ct);
        if (personal is null) { personal = new() { DriverId = DriverId, CreatedAt = now }; db.DriverDocuments.Add(personal); }
        var issued = today.AddYears(-2); var expires = today.AddYears(10);
        personal.IdentityCard = new() { Number = "DEMO-CCCD-000001", FullName = profile.FullName, DateOfBirth = profile.DateOfBirth,
            Address = "Địa chỉ DEMO, TP. Hồ Chí Minh", IssuedDate = issued, ExpiryDate = expires,
            FrontImageUrl = prefix + "identity-front.svg", BackImageUrl = prefix + "identity-back.svg", Status = DocumentStatus.Approved };
        personal.DrivingLicense = new() { LicenseNumber = "DEMO-A1-000001", LicenseClass = "A1", IssuedDate = issued, ExpiryDate = expires,
            FrontImageUrl = prefix + "license-front.svg", BackImageUrl = prefix + "license-back.svg", Status = DocumentStatus.Approved };
        personal.Contract = new() { ContractNumber = "DEMO-YMO-DRIVER-000001", Version = options.Value.ContractVersion,
            FileUrl = prefix + "contract-demo.pdf", SignedAt = now, IsAccepted = true }; personal.UpdatedAt = now;
        personal.VehicleRegistration = new() { RegistrationNumber = "DEMO-DKX-000001", OwnerName = profile.FullName, LicensePlate = vehicle.LicensePlate,
            EngineNumber = "DEMO-ENGINE-000001", ChassisNumber = "DEMO-CHASSIS-000001", IssuedDate = issued,
            FrontImageUrl = prefix + "registration-front.svg", BackImageUrl = prefix + "registration-back.svg", Status = DocumentStatus.Approved };
        personal.VehicleInspection = null;
        var issues = new DriverEligibilityPolicy(options).ForActivation(new(profile, vehicle, personal, null), now);
        if (issues.Count > 0) throw new InvalidOperationException("Bộ demo không đạt kiểm tra nghiệp vụ: " + string.Join(", ", issues.Select(x => x.Code)));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(DriverId, created, sourceFiles.Length + artwork.Count);
    }
}
