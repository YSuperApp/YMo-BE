using System.Net;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Microsoft.Extensions.Options;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

public sealed class ServiceRequestFileStorage:IServiceRequestFileStorage
{
    private readonly string root;
    private readonly Cloudinary? cloud;
    private readonly HttpClient http;
    private readonly TimeProvider clock;
    private static readonly StringComparison Comparison=OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
    public ServiceRequestFileStorage(IOptions<DriverFileStorageOptions> options,IOptions<CloudinaryStorageOptions> cloudOptions,IHostEnvironment env,HttpClient http,TimeProvider clock)
    {
        this.http=http;this.clock=clock;
        root=Path.GetFullPath(options.Value.RootPath,env.ContentRootPath);
        var webRoot=Path.GetFullPath("wwwroot",env.ContentRootPath);
        if(root.Equals(webRoot,Comparison)||root.StartsWith(webRoot+Path.DirectorySeparatorChar,Comparison))throw new InvalidOperationException("Kho tệp yêu cầu phải nằm ngoài wwwroot.");
        if(options.Value.Provider.Equals("Cloudinary",StringComparison.OrdinalIgnoreCase))
        {
            var settings=cloudOptions.Value;if(!settings.IsConfigured())throw Unavailable();
            cloud=new(new Account(settings.CloudName,settings.ApiKey,settings.ApiSecret));cloud.Api.Secure=true;cloud.Api.Client=http;
        }
    }
    private static BusinessException Unavailable()=>new("REQUEST_FILE_UNAVAILABLE","Không lưu hoặc tải được tệp đính kèm. Vui lòng thử lại.",503);
    private string Resolve(Guid id,string key)
    {
        ServiceRequestFiles.ContentType(id,key);var path=Path.GetFullPath(Path.Combine(root,key.Replace('/',Path.DirectorySeparatorChar)));
        if(!path.StartsWith(root+Path.DirectorySeparatorChar,Comparison))throw Unavailable();
        if(new FileInfo(path).LinkTarget!=null)throw Unavailable();
        for(var directory=new DirectoryInfo(Path.GetDirectoryName(path)!);directory!=null&&(directory.FullName.Equals(root,Comparison)||directory.FullName.StartsWith(root+Path.DirectorySeparatorChar,Comparison));directory=directory.Parent)
            if(directory.LinkTarget!=null)throw Unavailable();
        return path;
    }
    private static string PublicId(Guid id,string key)=>$"service-request-{id:N}-{Path.GetFileName(key)}";
    public async Task SaveAsync(Guid requestId,string key,Stream input,CancellationToken ct)
    {
        ServiceRequestFiles.ContentType(requestId,key);
        await using var buffer=await DriverFileKeys.ReadBoundedAsync(input,ct);
        if(cloud!=null)
        {
            try{
                var result=await cloud.UploadAsync(new RawUploadParams{File=new FileDescription(Path.GetFileName(key),buffer),PublicId=PublicId(requestId,key),Type="authenticated",Overwrite=false},"raw",ct);
                if(result.Error!=null||(int)result.StatusCode is <200 or >=300||result.PublicId!=PublicId(requestId,key)||result.Type!="authenticated")throw Unavailable();
                return;
            }catch(OperationCanceledException)when(ct.IsCancellationRequested){throw;}
            catch(Exception error)when(error is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or Newtonsoft.Json.JsonException){throw Unavailable();}
        }
        var path=Resolve(requestId,key);Directory.CreateDirectory(Path.GetDirectoryName(path)!);var temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{await using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,FileOptions.Asynchronous))await buffer.CopyToAsync(output,ct);ct.ThrowIfCancellationRequested();File.Move(temporary,path,false);}
        finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
    public async Task<StoredServiceRequestFile> ReadAsync(Guid requestId,string key,CancellationToken ct)
    {
        var contentType=ServiceRequestFiles.ContentType(requestId,key);
        if(cloud==null){var path=Resolve(requestId,key);if(!File.Exists(path))throw new BusinessException("REQUEST_FILE_NOT_FOUND","Không tìm thấy tệp đính kèm.",404);return new(new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,81920,FileOptions.Asynchronous|FileOptions.SequentialScan),contentType);}
        var uri=new Uri(cloud.DownloadPrivate(PublicId(requestId,key),attachment:false,type:"authenticated",expiresAt:clock.GetUtcNow().AddSeconds(60).ToUnixTimeSeconds(),resourceType:"raw"));
        try{
            for(var redirects=0;redirects<4;redirects++)
            {
                if(uri.Scheme!="https"||uri.Host is not ("api.cloudinary.com" or "res.cloudinary.com"))throw Unavailable();
                using var response=await http.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,ct);
                if(response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Redirect or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect or HttpStatusCode.SeeOther){if(response.Headers.Location is not {} location)throw Unavailable();uri=new Uri(uri,location);continue;}
                if(!response.IsSuccessStatusCode||response.Content.Headers.ContentLength>DriverFileKeys.MaxFileBytes)throw Unavailable();
                await using var stream=await response.Content.ReadAsStreamAsync(ct);return new(await DriverFileKeys.ReadBoundedAsync(stream,ct),contentType);
            }
            throw Unavailable();
        }catch(OperationCanceledException)when(ct.IsCancellationRequested){throw;}
        catch(Exception error)when(error is HttpRequestException or TaskCanceledException){throw Unavailable();}
    }
    public async Task DeleteAsync(Guid requestId,string key,CancellationToken ct)
    {
        ServiceRequestFiles.ContentType(requestId,key);
        if(cloud==null){var path=Resolve(requestId,key);ct.ThrowIfCancellationRequested();if(File.Exists(path))File.Delete(path);return;}
        var result=await cloud.DestroyAsync(new DeletionParams(PublicId(requestId,key)){ResourceType=ResourceType.Raw,Type="authenticated"}).WaitAsync(ct);
        if(result.Error!=null||result.Result is not ("ok" or "not found"))throw Unavailable();
    }
}
