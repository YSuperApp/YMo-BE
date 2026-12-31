using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;
using YMo_BE.Entities;
using YMo_BE.Helpers;

namespace YMo_BE.Services;

public static class ServiceRequestRules
{
    public static bool ValidText(string? value,int max,bool required=false)=>value is not null&&value.Length<=max&&(!required||!string.IsNullOrWhiteSpace(value))&&!value.Any(c=>(char.IsControl(c)&&c is not ('\n' or '\r'))||char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format);
    public static void ValidateType(string type){if(type is not ("support" or "complaint"))throw Invalid();}
    public static BusinessException Invalid()=>new("SERVICE_REQUEST_INVALID","Thông tin yêu cầu không hợp lệ.",400);
    public static void Validate(ServiceRequest row)
    {
        ValidateType(row.RequestType);
        if(row.Id==Guid.Empty||!ValidText(row.Topic,50,true)||!ValidText(row.Content,1000,true)||row.Content.Trim().EnumerateRunes().Count()<5)throw Invalid();
        var customer=row.SenderType=="customer"&&ValidText(row.CustomerIssuer,256,true)&&ValidText(row.CustomerSubject,256,true)&&row.DriverId is null;
        var driver=row.SenderType=="driver"&&row.DriverId.HasValue&&row.DriverId!=Guid.Empty&&row.CustomerIssuer is null&&row.CustomerSubject is null;
        if(!customer&&!driver)throw Invalid();
        if(row.Attachments.ValueKind!=JsonValueKind.Array||row.Attachments.GetArrayLength()>3)throw Invalid();
        foreach(var file in row.Attachments.EnumerateArray())
        {
            if(file.ValueKind!=JsonValueKind.Object||!file.TryGetProperty("type",out var type)||type.ValueKind!=JsonValueKind.String||
               !file.TryGetProperty("storageKey",out var key)||key.ValueKind!=JsonValueKind.String||
               !file.TryGetProperty("fileName",out var name)||name.ValueKind!=JsonValueKind.String||!ValidText(name.GetString(),255,true)||
               !file.TryGetProperty("contentType",out var mime)||mime.ValueKind!=JsonValueKind.String||
               !file.TryGetProperty("sizeBytes",out var size)||size.ValueKind!=JsonValueKind.Number||!size.TryGetInt64(out var bytes)||bytes is <=0 or >10485760)throw Invalid();
            var extension=mime.GetString() switch{"image/jpeg"=>@"jpe?g","image/png"=>"png","video/mp4"=>"mp4",_=>throw Invalid()};
            if(type.GetString()!=(mime.GetString()=="video/mp4"?"video":"image")||!Regex.IsMatch(key.GetString()!,$@"\Aservice-requests/{row.Id:D}/[a-zA-Z0-9_-]+\.{extension}\z",RegexOptions.CultureInvariant))throw Invalid();
        }
    }
}
