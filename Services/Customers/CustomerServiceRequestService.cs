using System.Security.Cryptography;
using System.Text.Json;
using System.Text;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.DTOs.Customers;
using YMo_BE.Entities;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Services.Customers;

public sealed class CustomerServiceRequestService(AppDbContext db,IServiceRequestFileStorage storage,TimeProvider clock,ILogger<CustomerServiceRequestService> logger)
{
    private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    private static readonly string[] ComplaintTopics=["trip","payment","technical","driver","route","belongings","safety","other"];
    private static readonly string[] SupportTopics=["booking-help","pickup-help","driver-contact","payment-help","receipt-help","lost-item-help","app-help","other-help"];
    private sealed record Upload(string Name,string Extension,string Mime,MemoryStream Content,string Hash);
    private static BusinessException Missing()=>new("SERVICE_REQUEST_NOT_FOUND","Không tìm thấy yêu cầu của bạn.",404);
    private async Task ReadyAsync(CancellationToken ct)
    {
        if(!(await db.Database.GetAppliedMigrationsAsync(ct)).Contains("20261231022839_AddServiceRequests"))
            throw new BusinessException("SERVICE_REQUEST_UNAVAILABLE","Tính năng tiếp nhận yêu cầu chưa sẵn sàng. Vui lòng thử lại sau.",503);
    }
    private static CustomerServiceRequestReceipt Receipt(ServiceRequest row)=>new(row.Id,row.RequestType,row.Topic,row.TripId,row.Status,row.Attachments.GetArrayLength(),row.CreatedAt);
    public async Task<CustomerServiceRequestReceipt> GetAsync(CustomerIdentity owner,Guid id,CancellationToken ct)
    {
        await ReadyAsync(ct);
        var row=await db.ServiceRequests.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id&&x.SenderType=="customer"&&x.CustomerIssuer==owner.Issuer&&x.CustomerSubject==owner.Subject,ct)??throw Missing();
        return Receipt(row);
    }
    private static async Task<Upload> ReadAsync(IFormFile file,CancellationToken ct)
    {
        if(file.Length is <=0 or >10485760)throw new BusinessException("REQUEST_FILE_SIZE_INVALID","Mỗi tệp phải có nội dung và tối đa 10 MB.",400);
        var name=file.FileName.Replace('\\','/').Split('/').Last();var extension=Path.GetExtension(name).ToLowerInvariant();
        var mime=extension switch{".jpg" or ".jpeg"=>"image/jpeg",".png"=>"image/png",".mp4"=>"video/mp4",_=>throw ServiceRequestRules.Invalid()};
        if(!ServiceRequestRules.ValidText(name,255,true)||file.ContentType!=mime)throw new BusinessException("REQUEST_FILE_TYPE_INVALID","Chỉ nhận ảnh JPG, PNG hoặc video MP4 đúng định dạng.",400);
        await using var source=file.OpenReadStream();var bytes=await DriverFileKeys.ReadBoundedAsync(source,ct);
        try{
            if(bytes.Length!=file.Length||!ServiceRequestFiles.ValidSignature(extension,bytes.GetBuffer().AsSpan(0,(int)bytes.Length)))throw new BusinessException("REQUEST_FILE_CONTENT_INVALID","Nội dung tệp không đúng định dạng ảnh/video.",400);
            return new(name,extension,mime,bytes,Convert.ToHexString(SHA256.HashData(bytes.GetBuffer().AsSpan(0,(int)bytes.Length))).ToLowerInvariant());
        }catch{await bytes.DisposeAsync();throw;}
    }
    private static bool SameFiles(JsonElement existing,List<Upload> uploads)
    {
        if(existing.ValueKind!=JsonValueKind.Array||existing.GetArrayLength()!=uploads.Count)return false;
        for(var i=0;i<uploads.Count;i++){
            var item=existing[i];var file=uploads[i];
            if(item.ValueKind!=JsonValueKind.Object||!item.TryGetProperty("sha256",out var hash)||hash.GetString()!=file.Hash||!item.TryGetProperty("fileName",out var name)||name.GetString()!=file.Name||!item.TryGetProperty("contentType",out var mime)||mime.GetString()!=file.Mime)return false;
        }
        return true;
    }
    public async Task<CustomerServiceRequestReceipt> SubmitAsync(CustomerIdentity owner,CreateCustomerServiceRequest input,CancellationToken ct)
    {
        ServiceRequestRules.ValidateType(input.RequestType);
        if(input.RequestId==Guid.Empty||input.TripId==Guid.Empty||!ServiceRequestRules.ValidText(input.Content,1000,true)||input.Content.Trim().EnumerateRunes().Count()<5||!(input.RequestType=="support"?SupportTopics:ComplaintTopics).Contains(input.Topic)||input.Files is null||input.Files.Count>3||input.AttachmentCount!=input.Files.Count)throw ServiceRequestRules.Invalid();
        await ReadyAsync(ct);var uploads=new List<Upload>();var written=new List<string>();var committed=false;var commitAttempted=false;
        try{
            foreach(var file in input.Files)uploads.Add(await ReadAsync(file,ct));
            await using var tx=await db.Database.BeginTransactionAsync(ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({input.RequestId.ToString()},0))",ct);
            var existing=await db.ServiceRequests.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==input.RequestId,ct);
            if(existing!=null){
                if(existing.SenderType!="customer"||existing.CustomerIssuer!=owner.Issuer||existing.CustomerSubject!=owner.Subject)throw Missing();
                if(existing.RequestType!=input.RequestType||existing.Topic!=input.Topic||existing.TripId!=input.TripId||existing.Content!=input.Content.Trim()||!SameFiles(existing.Attachments,uploads))throw new BusinessException("SERVICE_REQUEST_ID_CONFLICT","Mã gửi đã được dùng cho nội dung khác. Vui lòng đóng biểu mẫu và thử lại.",409);
                await tx.CommitAsync(ct);committed=true;return Receipt(existing);
            }
            if(input.TripId is Guid trip&&!await db.DispatchTrips.AsNoTracking().AnyAsync(x=>x.Id==trip&&x.CustomerIssuer==owner.Issuer&&x.CustomerSubject==owner.Subject&&x.BookingQuoteNonce!=null,ct))throw new BusinessException("SERVICE_REQUEST_TRIP_NOT_FOUND","Không tìm thấy chuyến đi của bạn.",404);
            var attachments=new List<ServiceRequestAttachment>();
            foreach(var upload in uploads){
                var key=$"service-requests/{input.RequestId:D}/{Guid.NewGuid():N}{upload.Extension}";written.Add(key);
                await storage.SaveAsync(input.RequestId,key,upload.Content,ct);
                attachments.Add(new(upload.Mime=="video/mp4"?"video":"image",key,upload.Name,upload.Mime,upload.Content.Length,upload.Hash));
            }
            var instant=clock.GetUtcNow();var now=new DateTimeOffset(instant.UtcTicks-instant.UtcTicks%10,TimeSpan.Zero);
            var row=new ServiceRequest{Id=input.RequestId,RequestType=input.RequestType,SenderType="customer",CustomerIssuer=owner.Issuer,CustomerSubject=owner.Subject,TripId=input.TripId,Topic=input.Topic,Content=input.Content.Trim(),Attachments=JsonSerializer.SerializeToElement(attachments,Json),CreatedAt=now,UpdatedAt=now};
            ServiceRequestRules.Validate(row);db.ServiceRequests.Add(row);await db.SaveChangesAsync(ct);commitAttempted=true;await tx.CommitAsync(ct);committed=true;return Receipt(row);
        }
        catch{
            // A failed commit acknowledgement can still mean the row committed. Retain evidence until retry reconciles it.
            if(!committed&&!commitAttempted)foreach(var key in written){using var cleanup=new CancellationTokenSource(TimeSpan.FromSeconds(10));try{await storage.DeleteAsync(input.RequestId,key,cleanup.Token);}catch{logger.LogWarning("Could not remove an uncommitted service request attachment for {RequestId}",input.RequestId);}}
            throw;
        }
        finally{foreach(var upload in uploads)await upload.Content.DisposeAsync();}
    }
}
