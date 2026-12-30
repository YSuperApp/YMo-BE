namespace YMo_BE.Entities;

public sealed class DriverConsultationRequest
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = "";
    public string PhoneNumber { get; set; } = "";
    public string AreaCode { get; set; } = "";
    public string VehicleType { get; set; } = "";
    public string Status { get; set; } = "New";
    public Guid? HandledByAdminId { get; set; }
    public AdminAccount? HandledByAdmin { get; set; }
    public string Note { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? ConsultedAt { get; set; }
}
