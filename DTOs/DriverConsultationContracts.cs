namespace YMo_BE.DTOs;

public sealed class CreateDriverConsultation
{
    public Guid RequestId { get; set; }
    public string FullName { get; set; } = "";
    public string PhoneNumber { get; set; } = "";
    public string AreaCode { get; set; } = "";
    public string VehicleType { get; set; } = "";
}
public sealed class DriverConsultationQuery
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public string? Search { get; set; }
    public string? Status { get; set; }
}
public sealed class UpdateDriverConsultation
{
    public string Note { get; set; } = "";
    public bool Complete { get; set; }
}
public sealed record DriverConsultationReceipt(Guid Id, DateTimeOffset CreatedAt);
public sealed record DriverConsultationRow(Guid Id, string FullName, string PhoneNumber, string AreaCode, string VehicleType,
    string Status, Guid? HandledByAdminId, string? HandledByName, string Note, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? ConsultedAt);
public sealed record DriverConsultationPage(IReadOnlyList<DriverConsultationRow> Items, int Page, int PageSize, int TotalCount, int NewCount, int InProgressCount, int CompletedCount);
