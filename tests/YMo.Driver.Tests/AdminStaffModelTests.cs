using Microsoft.EntityFrameworkCore;
using Xunit;
using YMo_BE.Data;
using YMo_BE.Entities;
using YMo_BE.Enums;
using YMo_BE.Helpers;

namespace YMo.Driver.Tests;

public sealed class AdminStaffModelTests
{
    [Fact] public void Five_admin_tables_are_separate_with_shared_profile_key_and_restricted_relationships()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=metadata_only;Username=not_used").Options);
        var types = new[] {typeof(AdminAccount), typeof(AdminProfile), typeof(Department), typeof(AdminRole), typeof(AdminAuditLog)};
        Assert.Equal(new[] {"AdminAccounts", "AdminProfiles", "Departments", "AdminRoles", "AdminAuditLogs"},
            types.Select(t => db.Model.FindEntityType(t)!.GetTableName()));
        var profile = db.Model.FindEntityType(typeof(AdminProfile))!;
        Assert.Equal(nameof(AdminProfile.AdminAccountId), Assert.Single(profile.FindPrimaryKey()!.Properties).Name);
        Assert.True(Assert.Single(profile.GetForeignKeys()).IsUnique);
        Assert.All(types.SelectMany(t => db.Model.FindEntityType(t)!.GetForeignKeys()), fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));
        Assert.Null(db.Model.FindEntityType(typeof(AdminAccount))!.FindProperty("DepartmentId"));
        foreach (var name in new[] {"Email", "PasswordHash", "Status", "RoleId", "DepartmentId", "JobTitle"}) Assert.Null(profile.FindProperty(name));
        Assert.Equal("jsonb", db.Model.FindEntityType(typeof(AdminRole))!.FindProperty(nameof(AdminRole.Permissions))!.GetColumnType());
        Assert.Equal("smallint", db.Model.FindEntityType(typeof(AdminAccount))!.FindProperty(nameof(AdminAccount.Status))!.GetColumnType());
        Assert.Equal("inet", db.Model.FindEntityType(typeof(AdminAuditLog))!.FindProperty(nameof(AdminAuditLog.IpAddress))!.GetColumnType());
    }

    [Fact] public void Permission_catalog_covers_existing_admin_operations_only_and_never_management_permissions()
    {
        Assert.Equal(7, AdminPermissionCodes.All.Count);
        Assert.Equal(AdminPermissionCodes.All.Count, AdminPermissionCodes.All.Distinct(StringComparer.Ordinal).Count());
        Assert.All(AdminPermissionCodes.All, code => Assert.True(code.StartsWith("drivers.", StringComparison.Ordinal) || code == AdminPermissionCodes.ConsultationsManage));
        Assert.DoesNotContain("roles.manage", AdminPermissionCodes.All);
        Assert.Equal(new short[] {0, 1, 2, 3}, Enum.GetValues<AdminAccountStatus>().Select(x => (short)x));
    }
}
