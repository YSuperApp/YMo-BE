using System.Text.Json;
using Xunit;
using YMo_BE.Entities;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class ServiceRequestRulesTests
{
    private static ServiceRequest Valid() => new() { RequestType="complaint",SenderType="customer",CustomerIssuer="fixture",CustomerSubject="user-1",Topic="driver",Content="Nội dung khiếu nại hợp lệ",CreatedAt=DateTimeOffset.UtcNow,UpdatedAt=DateTimeOffset.UtcNow };
    [Fact] public void RequiresExactlyOneSenderAndValidRequestType()
    {
        var row=Valid(); ServiceRequestRules.Validate(row);
        row.DriverId=Guid.NewGuid(); Assert.ThrowsAny<Exception>(()=>ServiceRequestRules.Validate(row));
        row.CustomerIssuer=null;row.CustomerSubject=null;row.SenderType="driver";ServiceRequestRules.Validate(row);
        row.RequestType="invalid";Assert.ThrowsAny<Exception>(()=>ServiceRequestRules.Validate(row));
    }
    [Fact] public void AttachmentsAreBoundedTypedJsonMetadata()
    {
        var row=Valid();row.Attachments=JsonSerializer.SerializeToElement(new[]{new{type="image",storageKey=$"service-requests/{row.Id:D}/photo.png",fileName="photo.png",contentType="image/png",sizeBytes=1024}});ServiceRequestRules.Validate(row);
        foreach(var json in new[]{"{}","null","[{}, {}, {}, {}]","[{\"type\":\"image\",\"storageKey\":\"https://evil.invalid/a.png\",\"fileName\":\"a.png\",\"contentType\":\"image/png\",\"sizeBytes\":100}]"})
        {row.Attachments=JsonDocument.Parse(json).RootElement.Clone();Assert.ThrowsAny<Exception>(()=>ServiceRequestRules.Validate(row));}
    }
    [Fact] public void TopicAndContentAreValidatedWithoutSeparateTopicTable()
    {
        var row=Valid();row.Content="abcd";Assert.ThrowsAny<Exception>(()=>ServiceRequestRules.Validate(row));
        row.Content="😊😊a";Assert.ThrowsAny<Exception>(()=>ServiceRequestRules.Validate(row));
        row.Content=new string('a',1001);Assert.ThrowsAny<Exception>(()=>ServiceRequestRules.Validate(row));
        row.Content="Valid content";row.Topic="";Assert.ThrowsAny<Exception>(()=>ServiceRequestRules.Validate(row));
        row.Topic="driver";row.SenderType="customer";ServiceRequestRules.Validate(row);
    }
}
