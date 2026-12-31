namespace YMo_BE.Helpers;

// Only operations already present in Controllers/Admin. Management/configuration is Super Admin only.
public static class AdminPermissionCodes
{
    public const string DriversView = "drivers.view";
    public const string DriversOfficeRegister = "drivers.office.register";
    public const string DriverDocumentsReview = "drivers.documents.review";
    public const string DriverVehiclesReview = "drivers.vehicles.review";
    public const string DriversReview = "drivers.review";
    public const string DriverNotificationsSend = "drivers.notifications.send";
    public const string ConsultationsManage = "consultations.manage";
    public const string SupportManage = "support.manage";
    public const string ComplaintsManage = "complaints.manage";

    public static IReadOnlyList<string> All { get; } = Array.AsReadOnly(new[] {
        DriversView, DriversOfficeRegister, DriverDocumentsReview, DriverVehiclesReview, DriversReview, DriverNotificationsSend, ConsultationsManage, SupportManage, ComplaintsManage
    });
}
