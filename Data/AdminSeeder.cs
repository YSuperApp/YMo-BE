using System.Net.Mail;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using YMo_BE.Entities;
using YMo_BE.Enums;
using YMo_BE.Helpers;

namespace YMo_BE.Data;

public sealed record AdminSeedResult(int DepartmentsCreated, int RolesCreated, bool AccountCreated, bool ProfileCreated);

public sealed class AdminSeeder(AppDbContext db, IOptions<AdminSeedOptions> options, TimeProvider clock)
{
    private static readonly (string Code, string Name)[] Departments = [
        ("OPERATIONS", "Vận hành"), ("DRIVER", "Quản lý tài xế"), ("SUPPORT", "Chăm sóc & An toàn"),
        ("FINANCE", "Tài chính & Báo cáo"), ("MARKETING", "Marketing & Khuyến mãi")
    ];
    private static readonly (string Code, string Name, string Department, string[] Permissions)[] Roles = [
        ("OPS_MANAGER", "Trưởng bộ phận vận hành", "OPERATIONS", []),
        ("OPS_STAFF", "Nhân viên vận hành", "OPERATIONS", []),
        ("DRIVER_MANAGER", "Trưởng bộ phận quản lý tài xế", "DRIVER", AdminPermissionCodes.All.Where(p => p.StartsWith("drivers.",StringComparison.Ordinal)).ToArray()),
        ("DRIVER_STAFF", "Nhân viên quản lý tài xế", "DRIVER", [AdminPermissionCodes.DriversView, AdminPermissionCodes.DriverDocumentsReview, AdminPermissionCodes.DriverVehiclesReview]),
        ("SUPPORT_MANAGER", "Trưởng bộ phận chăm sóc & an toàn", "SUPPORT", [AdminPermissionCodes.ConsultationsManage,AdminPermissionCodes.SupportManage,AdminPermissionCodes.ComplaintsManage]),
        ("SUPPORT_STAFF", "Nhân viên chăm sóc & an toàn", "SUPPORT", [AdminPermissionCodes.ConsultationsManage,AdminPermissionCodes.SupportManage,AdminPermissionCodes.ComplaintsManage]),
        ("FINANCE_MANAGER", "Trưởng bộ phận tài chính", "FINANCE", []),
        ("FINANCE_STAFF", "Nhân viên tài chính", "FINANCE", []),
        ("MARKETING_MANAGER", "Trưởng bộ phận marketing", "MARKETING", []),
        ("MARKETING_STAFF", "Nhân viên marketing", "MARKETING", [])
    ];

    public async Task<AdminSeedResult> SeedAsync(CancellationToken ct)
    {
        var settings = options.Value;
        var email = settings.SuperAdminEmail.Trim().ToLowerInvariant();
        if (email.Length > 255 || !MailAddress.TryCreate(email, out var parsed) || parsed.Address != email)
            throw new InvalidOperationException("Cần cấu hình AdminSeed:SuperAdminEmail hợp lệ trước khi seed admin.");
        if ((await db.Database.GetPendingMigrationsAsync(ct)).Any())
            throw new InvalidOperationException("Cần áp dụng migration đã được duyệt trước khi chạy --seed-admin. Seeder không tự chạy migration.");

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(772031020)", ct);
        var account = await db.AdminAccounts.Include(x => x.Profile).SingleOrDefaultAsync(x => x.Email == email, ct);
        if (account is not null && !account.IsSuperAdmin)
            throw new InvalidOperationException("Email bootstrap đã thuộc tài khoản nhân viên; không tự nâng quyền tài khoản đó.");
        if (account is null && await db.AdminAccounts.AnyAsync(x => x.IsSuperAdmin, ct))
            throw new InvalidOperationException("Đã có Super Admin. Bootstrap không tạo thêm Super Admin bằng email khác.");
        var accountCreated = account is null;
        var profileCreated = account?.Profile is null;
        if (accountCreated && (settings.SuperAdminPassword.Length < 12 || Encoding.UTF8.GetByteCount(settings.SuperAdminPassword) > 72))
            throw new InvalidOperationException("Mật khẩu bootstrap phải được cấu hình an toàn, tối thiểu 12 ký tự và tối đa 72 byte UTF-8.");
        var fullName = settings.SuperAdminFullName.Trim(); var employeeCode = settings.SuperAdminEmployeeCode.Trim();
        if (profileCreated && (fullName.Length is < 1 or > 150 || employeeCode.Length is < 1 or > 30))
            throw new InvalidOperationException("Tên hoặc mã nhân viên Super Admin không hợp lệ.");
        if (profileCreated && await db.AdminProfiles.AnyAsync(x => x.EmployeeCode == employeeCode, ct))
            throw new InvalidOperationException("Mã nhân viên bootstrap đã được sử dụng; không ghi đè hồ sơ đó.");

        var now = clock.GetUtcNow();
        var departments = await db.Departments.ToDictionaryAsync(x => x.Code, ct); var departmentsCreated = 0; var rolesCreated = 0;
        foreach (var item in Departments)
            if (!departments.ContainsKey(item.Code))
            {
                var department = new Department {Code = item.Code, Name = item.Name, CreatedAt = now, UpdatedAt = now};
                db.Departments.Add(department); departments.Add(item.Code, department); departmentsCreated++;
            }
        var roles = await db.AdminRoles.ToDictionaryAsync(x => x.Code, ct);
        foreach (var item in Roles)
        {
            if (roles.TryGetValue(item.Code, out var existing))
            {
                if (existing.DepartmentId != departments[item.Department].Id)
                    throw new InvalidOperationException("Vai trò mặc định đã được chuyển bộ phận. Cần kiểm tra thủ công; seeder không tự ghi đè.");
                continue;
            }
            db.AdminRoles.Add(new() {Code = item.Code, Name = item.Name, Department = departments[item.Department],
                Permissions = [.. item.Permissions], CreatedAt = now, UpdatedAt = now});
            rolesCreated++;
        }
        if (account is null)
        {
            account = new AdminAccount {Email = email, IsSuperAdmin = true, Status = AdminAccountStatus.Active,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(settings.SuperAdminPassword, 12), CreatedAt = now, UpdatedAt = now};
            db.AdminAccounts.Add(account);
        }
        if (profileCreated)
            db.AdminProfiles.Add(new() {AdminAccountId = account.Id, Account = account, EmployeeCode = employeeCode,
                FullName = fullName, CreatedAt = now, UpdatedAt = now});
        if (accountCreated || profileCreated)
            db.AdminAuditLogs.Add(new() {AdminAccountId = account.Id, Account = account, Action = "admin.bootstrap", EntityType = "AdminAccount",
                EntityId = account.Id.ToString("D"), NewData = JsonSerializer.SerializeToElement(new {accountCreated, profileCreated}),
                Description = "Khởi tạo tài khoản và hồ sơ Super Admin.", CreatedAt = now});
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(departmentsCreated, rolesCreated, accountCreated, profileCreated);
    }
}
