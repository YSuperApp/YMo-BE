using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace YMo_BE.Helpers;

// Draft D-012 DEV transport. Disabled unless exact DEV provider boundary and independent
// service keys are explicitly configured. Never shares YSuper's host access/refresh token.
public sealed record CustomerHostSettings(string ServiceKey,string BffKey)
{
    public const string Issuer="https://ysuper-be-dev.onrender.com/";
    public const string Client="ymo-web-dev", Audience="ymo-api-dev", Scope="ymo.customer";
    public const string Callback="https://ymo-fe-user.vercel.app/api/superapp/callback";
    public const string Scheme="CustomerHostLease";
    public static bool Opaque(string? value)
    {
        if(value is not {Length:43})return false;
        try {var bytes=Convert.FromBase64String(value.Replace('-','+').Replace('_','/')+"=");
            return bytes.Length==32&&Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_')==value;}
        catch(FormatException){return false;}
    }
    public static bool Subject(string? value)=>Guid.TryParseExact(value,"D",out var id)&&id!=Guid.Empty&&id.ToString("D")==value;
    public static CustomerHostSettings? Load(IConfiguration c)
    {
        var s=c.GetSection("CustomerHostSso");if(!s.GetValue<bool>("Enabled"))return null;
        var service=s["ServiceKey"];var bff=s["BffKey"];
        if(c["RENDER_SERVICE_ID"]!="srv-dcktv0ifngtc739c1agg"||c["RENDER_GIT_BRANCH"]!="dev"||
            c["RENDER_EXTERNAL_HOSTNAME"]!="ymo-be-devt.onrender.com"||!Opaque(service)||!Opaque(bff)||service==bff)
            throw new InvalidOperationException("Customer host SSO requires exact YMo DEV service and separate keys.");
        return new(service!,bff!);
    }
}
public sealed record HostLeaseIdentity(string Issuer,string Subject);
public sealed record HostLeaseGrant(string AccessToken,string TokenType,DateTimeOffset ExpiresAt,HostLeaseIdentity Identity);
public sealed record HostLeaseStatus(bool Active,string? Iss,string? Sub,string? Role,string? Client,string? Aud,string? Scope,DateTimeOffset? ExpiresAt);
public sealed record HostExchange(string? Code,string? Client,string? Redirect,string? Verifier,string? State,string? Nonce);
public sealed record HostLeaseInput(string? Lease);

public static class CustomerHostLeasePolicy
{
    public static bool Expiry(DateTimeOffset end,DateTimeOffset now)=>end>now&&end<=now.AddMinutes(5);
    public static bool Active(HostLeaseStatus? data,DateTimeOffset now)=>data is {Active:true,Iss:CustomerHostSettings.Issuer,
        Role:"Customer",Client:CustomerHostSettings.Client,Aud:CustomerHostSettings.Audience,Scope:CustomerHostSettings.Scope,ExpiresAt:{ } end}&&
        CustomerHostSettings.Subject(data.Sub)&&Expiry(end,now);
    public static bool Grant(HostLeaseGrant? data,DateTimeOffset now)=>data is {TokenType:"Bearer",Identity:{Issuer:CustomerHostSettings.Issuer}}&&
        CustomerHostSettings.Opaque(data.AccessToken)&&CustomerHostSettings.Subject(data.Identity.Subject)&&Expiry(data.ExpiresAt,now);
    public static bool Exchange(HostExchange? data)=>data is {Client:CustomerHostSettings.Client,Redirect:CustomerHostSettings.Callback,Verifier:{Length:>=43 and <=128}}&&
        CustomerHostSettings.Opaque(data.Code)&&CustomerHostSettings.Opaque(data.State)&&CustomerHostSettings.Opaque(data.Nonce)&&
        data.Verifier.All(c=>c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_' or '.' or '~');
}
public sealed class CustomerHostClient(HttpClient http,CustomerHostSettings settings)
{
    private const string Base="https://ysuper-be-dev.onrender.com/api/mini-apps/ymo/";
    private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web){MaxDepth=6};
    private async Task<T?> Post<T>(string operation,object body,CancellationToken ct) where T:class
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(8));ct=timeout.Token;
        try
        {
            using var req=new HttpRequestMessage(HttpMethod.Post,Base+operation);
            req.Headers.Authorization=new AuthenticationHeaderValue("YSuper-YMo-Service",settings.ServiceKey);
            req.Content=JsonContent.Create(body,options:Json);
            using var response=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct);
            if(!response.IsSuccessStatusCode||response.Content.Headers.ContentLength is >8192)return null;
            await using var stream=await response.Content.ReadAsStreamAsync(ct);
            using var mem=new MemoryStream();var buf=new byte[1024];int n;
            while((n=await stream.ReadAsync(buf,ct))>0){if(mem.Length+n>8192)return null;await mem.WriteAsync(buf.AsMemory(0,n),ct);}
            return JsonSerializer.Deserialize<T>(mem.ToArray(),Json);
        }
        catch{ return null; } // deny/unavailable, never log raw token or remote body
    }
    public async Task<HostLeaseStatus?> Inspect(string lease,CancellationToken ct)
    {
        if(!CustomerHostSettings.Opaque(lease))return null;
        var status=await Post<HostLeaseStatus>("introspect",new HostLeaseInput(lease),ct);
        return CustomerHostLeasePolicy.Active(status,DateTimeOffset.UtcNow)?status:null;
    }
    public async Task<HostLeaseGrant?> Exchange(HostExchange input,CancellationToken ct)
    {
        if(!CustomerHostLeasePolicy.Exchange(input))return null;
        var result=await Post<HostLeaseGrant>("exchange",input,ct);
        return CustomerHostLeasePolicy.Grant(result,DateTimeOffset.UtcNow)?result:null;
    }
    public async Task<bool> Revoke(string lease,CancellationToken ct)
    {
        if(!CustomerHostSettings.Opaque(lease))return false;
        try
        {
            using var req=new HttpRequestMessage(HttpMethod.Post,Base+"revoke");
            req.Headers.Authorization=new AuthenticationHeaderValue("YSuper-YMo-Service",settings.ServiceKey);
            req.Content=JsonContent.Create(new HostLeaseInput(lease),options:Json);
            using var response=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct);
            return response.StatusCode==System.Net.HttpStatusCode.NoContent;
        }
        catch{return false;}
    }
}
public sealed class CustomerHostHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,ILoggerFactory logger,UrlEncoder encoder,CustomerHostClient client)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options,logger,encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header=Request.Headers.Authorization;
        if(header.Count!=1||header[0] is not string text||!text.StartsWith("Bearer ",StringComparison.Ordinal)||
            !CustomerHostSettings.Opaque(text[7..]))return AuthenticateResult.NoResult();
        var status=await client.Inspect(text[7..],Context.RequestAborted);
        if(status is null)return AuthenticateResult.Fail("Host lease invalid or unavailable.");
        var identity=new ClaimsIdentity(new[]{new Claim("iss",status.Iss!),new Claim("sub",status.Sub!),new Claim("role","Customer")},
            CustomerHostSettings.Scheme,"sub","role");
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity),new AuthenticationProperties{ExpiresUtc=status.ExpiresAt},CustomerHostSettings.Scheme));
    }
}
public static class CustomerHostSsoEndpoints
{
    private static bool Bff(HttpContext ctx,CustomerHostSettings settings)
    {
        ctx.Response.Headers.CacheControl="no-store";
        var h=ctx.Request.Headers.Authorization;const string prefix="YMo-Web-Bff ";
        if(h.Count!=1||h[0] is not string value||!value.StartsWith(prefix,StringComparison.Ordinal)||!CustomerHostSettings.Opaque(value[prefix.Length..])||
            ctx.Request.QueryString.HasValue||ctx.Request.Headers.ContainsKey("Origin")||ctx.Request.Headers.ContainsKey("Cookie")||
            ctx.Request.ContentLength is null or <=0 or >4096||!ctx.Request.HasJsonContentType())return false;
        // Render DEV edge terminates HTTPS; require its exact approved hostname and marker without trusting arbitrary forwarded hosts.
        if(ctx.Request.Host.Host!="ymo-be-devt.onrender.com"||ctx.Request.Headers["X-Forwarded-Proto"].Count!=1||ctx.Request.Headers["X-Forwarded-Proto"][0]!="https")return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(value[prefix.Length..]),Encoding.ASCII.GetBytes(settings.BffKey));
    }
    public static void MapCustomerHostSso(this WebApplication app)
    {
        var settings=app.Services.GetService<CustomerHostSettings>();if(settings is null)return;
        app.MapPost("/api/customer/superapp/exchange",async(HttpContext http,CustomerHostClient client)=>{
            if(!Bff(http,settings))return Results.Unauthorized();
            HostExchange? input;try{input=await http.Request.ReadFromJsonAsync<HostExchange>(http.RequestAborted);}catch{return Results.BadRequest();}
            if(!CustomerHostLeasePolicy.Exchange(input))return Results.BadRequest();
            var grant=await client.Exchange(input!,http.RequestAborted);return grant is null?Results.BadRequest():Results.Ok(grant);
        }).WithMetadata(new Microsoft.AspNetCore.Cors.DisableCorsAttribute());
        app.MapPost("/api/customer/superapp/revoke",async(HttpContext http,CustomerHostClient client)=>{
            if(!Bff(http,settings))return Results.Unauthorized();
            HostLeaseInput? input;try{input=await http.Request.ReadFromJsonAsync<HostLeaseInput>(http.RequestAborted);}catch{return Results.BadRequest();}
            if(!CustomerHostSettings.Opaque(input?.Lease))return Results.BadRequest();
            return await client.Revoke(input!.Lease!,http.RequestAborted)?Results.NoContent():Results.StatusCode(503);
        }).WithMetadata(new Microsoft.AspNetCore.Cors.DisableCorsAttribute());
    }
}
