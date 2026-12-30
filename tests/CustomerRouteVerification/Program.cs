using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;
using YMo_BE.Services.Customers;

static class Verify {
    static int checks;
    static void Check(bool condition, string name) { if (!condition) throw new Exception(name); checks++; }
    static async Task Fails(Func<Task> action, int status, string code) {
        try { await action(); throw new Exception("Expected rejection"); }
        catch (BusinessException ex) {
            Check(ex.StatusCode == status && ex.Code == code, "Safe error contract");
            Check(!ex.ToString().Contains("fixture-private-key"), "No key in errors");
        }
    }
    const string Polyline = "_p~iF~ps|U_ulLnnqC_mqNvxq`@";
    static string JsonFor(string path) => JsonSerializer.Serialize(new {routes = new[]{new {distanceMeters=12345,duration="1560.1s",polyline=new {encodedPolyline=path}}}});
    static string Good => JsonFor(Polyline);
    static readonly CustomerRouteInput Input = new(new(10.8,106.7),new(Address:"Public B"),"TWO_WHEELER");
    static (CustomerRouteService Service, ProbeHandler Handler) Service(string response, bool enabled=true, HttpStatusCode status=HttpStatusCode.OK, string contentType="application/json", int budget=60) {
        var handler=new ProbeHandler(response,status,contentType);
        var settings=Options.Create(new CustomerPlacesOptions {Enabled=enabled,ApiKey="fixture-private-key",RequestsPerMinute=budget});
        return (new(new HttpClient(handler),settings,new(settings)),handler);
    }
    public static async Task Main() {
        var disabled=Service(Good,false); await Fails(()=>disabled.Service.PreviewAsync(Input,default),503,"ROUTING_UNAVAILABLE");
        Check(disabled.Handler.Calls==0,"Disabled requests no provider");
        var good=Service(Good); var result=await good.Service.PreviewAsync(Input,default);
        Check(result.Route?.DistanceMeters==12345 && result.Route.DurationSeconds==1561 && result.Route.EncodedPolyline==Polyline && result.Route.TravelMode=="TWO_WHEELER","Exact route result");
        Check(good.Handler.Path=="https://routes.googleapis.com/directions/v2:computeRoutes" && good.Handler.KeyHeader,"Server key header only");
        Check(good.Handler.FieldMask=="routes.distanceMeters,routes.duration,routes.polyline.encodedPolyline","Narrow response mask");
        using(var body=JsonDocument.Parse(good.Handler.Body!)) {
            var root=body.RootElement;
            Check(root.GetProperty("travelMode").GetString()=="TWO_WHEELER","Motorbike route");
            Check(root.GetProperty("origin").GetProperty("location").GetProperty("latLng").GetProperty("latitude").GetDouble()==10.8,"Selected coordinate");
            Check(root.GetProperty("destination").GetProperty("address").GetString()=="Public B","Manual endpoint");
            Check(root.GetProperty("regionCode").GetString()=="VN" && root.GetProperty("routingPreference").GetString()=="TRAFFIC_UNAWARE","Vietnam and no premium traffic option requested");
        }
        var car=Service(Good); Check((await car.Service.PreviewAsync(Input with {TravelMode="DRIVE"},default)).Route?.TravelMode=="DRIVE","Car route");
        foreach(var invalid in new [] {
            Input with {Origin = new(91,106)}, Input with {Origin=new(double.NaN,106)}, Input with {Origin=new(10,null)},
            Input with {Origin=new(10,106,"Ambiguous")}, Input with {Origin=new(Address:" ")}, Input with {Origin=new(Address:"a\nb")},
            Input with {Origin=new(Address:new string('a',201))}, Input with {Origin=null!}, Input with {Destination=Input.Origin},
            new CustomerRouteInput(new(Address:" A  B "),new(Address:"a b"),"DRIVE"), Input with {TravelMode="FLY"}
        }) {
            var service=Service(Good); await Fails(()=>service.Service.PreviewAsync(invalid,default),400,"ROUTE_INPUT_INVALID");
            Check(service.Handler.Calls==0,"Bad input rejected before provider");
        }
        foreach(var empty in new [] {"{}", "{\"routes\":[]}"}) Check((await Service(empty).Service.PreviewAsync(Input,default)).Route==null,"No fabricated route");
        foreach(var bad in new [] {"[]", "{", "{\"routes\":null}", "{\"routes\":[{}]}", Good.Replace("12345","-1"),
            Good.Replace("1560.1s","NaNs"), JsonFor("?????"), JsonFor("~zzzzzzz?"), JsonFor(new string('?',100001)),
            new string('x',262145)}) await Fails(()=>Service(bad).Service.PreviewAsync(Input,default),503,"ROUTING_UNAVAILABLE");
        foreach(var status in new[]{HttpStatusCode.Forbidden,HttpStatusCode.BadGateway,HttpStatusCode.Redirect}) {
            var failure=Service("{\"error\":{}}",status:status); await Fails(()=>failure.Service.PreviewAsync(Input,default),503,"ROUTING_UNAVAILABLE");
            Check(failure.Handler.Calls==1,"No retry");
        }
        await Fails(()=>Service("{}",status:HttpStatusCode.TooManyRequests).Service.PreviewAsync(Input,default),429,"ROUTING_RATE_LIMITED");
        await Fails(()=>Service(Good,contentType:"text/html").Service.PreviewAsync(Input,default),503,"ROUTING_UNAVAILABLE");
        var limited=Service(Good,budget:1); await limited.Service.PreviewAsync(Input,default);
        await Fails(()=>limited.Service.PreviewAsync(Input,default),429,"ROUTING_RATE_LIMITED"); Check(limited.Handler.Calls==1,"Shared budget enforced before call");
        var cancel=Service(Good); using var cts=new CancellationTokenSource(); cts.Cancel();
        try {await cancel.Service.PreviewAsync(Input,cts.Token); throw new Exception("Expected cancellation");}
        catch(OperationCanceledException) {Check(cancel.Handler.Calls==0,"Cancelled no provider calls");}
        Console.WriteLine($"Customer route verification: {checks} checks PASS (synthetic provider only)");
    }
}
sealed class ProbeHandler(string json,HttpStatusCode status,string contentType):HttpMessageHandler {
    public int Calls {get;private set;} public string? Path {get;private set;} public string? Body {get;private set;}
    public string? FieldMask {get;private set;} public bool KeyHeader {get;private set;}
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct) {
        Calls++;Path=request.RequestUri?.ToString();Body=await request.Content!.ReadAsStringAsync(ct);
        FieldMask=request.Headers.GetValues("X-Goog-FieldMask").Single();KeyHeader=request.Headers.GetValues("X-Goog-Api-Key").Single()=="fixture-private-key";
        return new(status){Content=new StringContent(json,Encoding.UTF8,contentType)};
    }
}
