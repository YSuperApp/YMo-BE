using System.Security.Claims;
using YMo_BE.Helpers;
static void Check(bool c,string label){if(!c)throw new InvalidOperationException(label);}
var now=DateTimeOffset.UtcNow;var sub=Guid.NewGuid().ToString("D");
var valid=new HostLeaseStatus(true,CustomerHostSettings.Issuer,sub,"Customer",CustomerHostSettings.Client,CustomerHostSettings.Audience,CustomerHostSettings.Scope,now.AddMinutes(3));
Check(CustomerHostLeasePolicy.Active(valid,now),"exact introspection");
foreach(var v in new[]{valid with{Active=false},valid with{Iss="wrong"},valid with{Sub="dev:alice"},valid with{Role="Admin"},valid with{Aud="wrong"},valid with{Scope="profile.read"},valid with{Client="wrong"},valid with{ExpiresAt=now},valid with{ExpiresAt=now.AddMinutes(6)}})
 Check(!CustomerHostLeasePolicy.Active(v,now),"reject malformed/expired introspection");
var opaque=Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+','-').Replace('/','_');
var grant=new HostLeaseGrant(opaque,"Bearer",now.AddMinutes(3),new(CustomerHostSettings.Issuer,sub));
Check(CustomerHostLeasePolicy.Grant(grant,now),"opaque grant");
Check(!CustomerHostLeasePolicy.Grant(grant with{AccessToken="fixture.jwt.value"},now),"no host JWT");
Check(!CustomerHostLeasePolicy.Grant(grant with{Identity=new("other",sub)},now),"no wrong issuer");
ClaimsIdentity Principal(string scheme,string issuer,string subject)=>new(new[]{new Claim("iss",issuer),new Claim("sub",subject),new Claim("role","Customer")},scheme,"sub","role");
var host=Principal(CustomerHostSettings.Scheme,CustomerHostSettings.Issuer,sub);
Check(CustomerIdentity.TryRead(new ClaimsPrincipal(host),out var identity)&&identity==new CustomerIdentity(CustomerHostSettings.Issuer,sub),"host canonical owner");
var legacy=Principal(CustomerAuthentication.Scheme,"legacy-dev","dev:alice");
Check(CustomerIdentity.TryRead(new ClaimsPrincipal(legacy),out var dev)&&dev==new CustomerIdentity("legacy-dev","dev:alice"),"legacy remains");
Check(!CustomerIdentity.TryRead(new ClaimsPrincipal(new[]{host,legacy}),out _),"ambiguous identities deny");
Check(!CustomerIdentity.TryRead(new ClaimsPrincipal(Principal(CustomerHostSettings.Scheme,"wrong",sub)),out _),"host wrong issuer deny");
Check(!CustomerIdentity.TryRead(new ClaimsPrincipal(Principal("DriverBearer",CustomerHostSettings.Issuer,sub)),out _),"driver not customer");
Console.WriteLine("PASS isolated D-012 YMo opaque lease/authority/owner policy and legacy separation; live introspection not exercised");
