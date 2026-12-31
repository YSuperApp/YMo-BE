using Xunit;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Hosting.Internal;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class CustomerServiceRequestFileTests
{
    [Fact] public void EvidenceMustMatchItsDeclaredExtensionAndSupportedSignature()
    {
        Assert.True(ServiceRequestFiles.ValidSignature(".jpg",new byte[]{255,216,255,217}));
        Assert.True(ServiceRequestFiles.ValidSignature(".mp4",new byte[]{0,0,0,24,102,116,121,112,105,115,111,109}));
        Assert.False(ServiceRequestFiles.ValidSignature(".png","<svg>not an image</svg>"u8));
        Assert.False(ServiceRequestFiles.ValidSignature(".mp4","not an mp4 file"u8));
        Assert.False(ServiceRequestFiles.ValidSignature(".html","<html>"u8));
    }
    [Fact] public void StorageKeysAreStrictlyRequestScopedAndNeverExternalPaths()
    {
        var id=Guid.NewGuid();Assert.Equal("image/png",ServiceRequestFiles.ContentType(id,$"service-requests/{id:D}/{Guid.NewGuid():N}.png"));
        foreach(var key in new[]{"https://evil.invalid/a.png",$"service-requests/{id:D}/../a.png",$"service-requests/{Guid.NewGuid():D}/a.png",$"service-requests/{id:D}/a.svg"})Assert.ThrowsAny<Exception>(()=>ServiceRequestFiles.ContentType(id,key));
    }
    [Fact] public async Task LocalEvidenceCanBeReadOnlyThroughItsScopedKeyAndDeleted()
    {
        var root=Path.Combine(Path.GetTempPath(),"ymo_request_files_"+Guid.NewGuid().ToString("N"));var id=Guid.NewGuid();var key=$"service-requests/{id:D}/photo.png";using var http=new HttpClient();
        var storage=new ServiceRequestFileStorage(Options.Create(new DriverFileStorageOptions{RootPath=root}),Options.Create(new CloudinaryStorageOptions()),new HostingEnvironment{ContentRootPath=Path.GetTempPath()},http,TimeProvider.System);
        try{
            await storage.SaveAsync(id,key,new MemoryStream([1,2,3]),default);var stored=await storage.ReadAsync(id,key,default);await using(var stream=stored.Stream){Assert.Equal("image/png",stored.ContentType);Assert.Equal(3,stream.Length);}
            await Assert.ThrowsAsync<BusinessException>(()=>storage.ReadAsync(Guid.NewGuid(),key,default));await storage.DeleteAsync(id,key,default);await Assert.ThrowsAsync<BusinessException>(()=>storage.ReadAsync(id,key,default));
        }finally{
            var resolved=Path.GetFullPath(root);Assert.StartsWith(Path.GetFullPath(Path.GetTempPath()),resolved);Assert.StartsWith("ymo_request_files_",Path.GetFileName(resolved));if(Directory.Exists(resolved))Directory.Delete(resolved,true);
        }
    }
    [Fact] public async Task CloudinaryUsesPrivateRawResourcesForUploadReadAndDelete()
    {
        var id=Guid.NewGuid();var key=$"service-requests/{id:D}/photo.png";var publicId=$"service-request-{id:N}-photo.png";var seen=new List<string>();
        using var http=new HttpClient(new FakeCloudHandler(async request=>{
            seen.Add(request.RequestUri!.AbsolutePath);
            if(request.RequestUri.AbsolutePath.EndsWith("/download")){Assert.Contains("type=authenticated",request.RequestUri.Query);return new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent([1,2,3])};}
            var body=await request.Content!.ReadAsStringAsync();Assert.Contains("authenticated",body);
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(request.RequestUri.AbsolutePath.EndsWith("/destroy")?"{\"result\":\"ok\"}":JsonSerializer.Serialize(new{public_id=publicId,type="authenticated",resource_type="raw"}))};
        }));
        var storage=new ServiceRequestFileStorage(Options.Create(new DriverFileStorageOptions{Provider="Cloudinary",RootPath="private"}),Options.Create(new CloudinaryStorageOptions{CloudName="fixture-cloud",ApiKey="fixture-key",ApiSecret="fixture-secret"}),new HostingEnvironment{ContentRootPath=Path.GetTempPath()},http,TimeProvider.System);
        await storage.SaveAsync(id,key,new MemoryStream([1,2,3]),default);var file=await storage.ReadAsync(id,key,default);await file.Stream.DisposeAsync();await storage.DeleteAsync(id,key,default);Assert.Equal(3,seen.Count);Assert.All(seen,path=>Assert.Contains("/raw/",path));
    }
    private sealed class FakeCloudHandler(Func<HttpRequestMessage,Task<HttpResponseMessage>> reply):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>reply(request);
    }
}
