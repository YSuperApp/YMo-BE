namespace YMo_BE.DTOs.Customers;

public sealed class CreateCustomerServiceRequest
{
    public Guid RequestId { get; set; }
    public string RequestType { get; set; }="";
    public Guid? TripId { get; set; }
    public string Topic { get; set; }="";
    public string Content { get; set; }="";
    public int AttachmentCount { get; set; }
    public List<IFormFile> Files { get; set; }=[];
}
public sealed record CustomerServiceRequestReceipt(Guid Id,string RequestType,string Topic,Guid? TripId,string Status,int AttachmentCount,DateTimeOffset CreatedAt);
public sealed record ServiceRequestAttachment(string Type,string StorageKey,string FileName,string ContentType,long SizeBytes,string Sha256);
