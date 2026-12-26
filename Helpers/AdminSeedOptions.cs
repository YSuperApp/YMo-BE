namespace YMo_BE.Helpers;

public sealed class AdminSeedOptions
{
    public string SuperAdminEmail { get; set; } = "";
    public string SuperAdminPassword { get; set; } = "";
    public string SuperAdminFullName { get; set; } = "Super Admin";
    public string SuperAdminEmployeeCode { get; set; } = "SUPERADMIN";
}
