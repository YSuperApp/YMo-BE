using System.Text.Json;
using System.Text.Json.Serialization;

namespace YMo_BE.DTOs;

public sealed class ServiceRequestQuery
{
    public int Page { get; set; }=1;
    public int PageSize { get; set; }=20;
    public string? Status { get; set; }
    public string? SenderType { get; set; }
    public string? Search { get; set; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ClaimServiceRequest { public string ExpectedVersion { get; set; }=""; }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateServiceRequest
{
    public string ExpectedVersion { get; set; }="";
    public string Status { get; set; }="processing";
    public string Resolution { get; set; }="";
    public Guid AssignedAdminId { get; set; }
}
public sealed record ServiceRequestRow(Guid Id,string RequestType,string SenderType,string SenderName,Guid? TripId,string? TripCode,string Topic,string Status,Guid? AssignedAdminId,string? AssignedAdminName,string Version,DateTimeOffset CreatedAt,DateTimeOffset UpdatedAt,DateTimeOffset? ResolvedAt);
public sealed record ServiceRequestHistory(string Action,string ActorName,string? Note,DateTimeOffset CreatedAt);
public sealed record ServiceRequestDetail(ServiceRequestRow Request,string Content,JsonElement Attachments,string Resolution,IReadOnlyList<ServiceRequestHistory> History);
public sealed record ServiceRequestPage(IReadOnlyList<ServiceRequestRow> Items,int Page,int PageSize,int TotalCount,int PendingCount,int ProcessingCount,int ResolvedCount,int RejectedCount);
public sealed record ServiceRequestAssignee(Guid Id,string Name);
