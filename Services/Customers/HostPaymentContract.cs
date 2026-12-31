namespace YMo_BE.Services.Customers;

// Parallel contract candidate only. Never attached to current cash booking or runtime HTTP.
// This snapshot must eventually come from the canonical server-owned trip/fare and trusted D-012 session.
public sealed record HostPaymentSnapshot(Guid TripId,string Issuer,string Subject,decimal FareAmount,bool QuoteBound,string PaymentMethod);
public sealed record HostPaymentRequest(Guid IntentId,Guid TripId,string Merchant,string Issuer,Guid Subject,string Currency,long AmountVnd);
public sealed record HostPaymentResult(Guid IntentId,Guid TripId,string Merchant,string Issuer,Guid Subject,string Currency,long AmountVnd,string Status,long RefundedVnd);
public static class HostPaymentContract
{
    public const string Issuer="https://ysuper-be-dev.onrender.com/";
    // Candidate only: no current cash conversion or client-supplied amounts.
    public static HostPaymentRequest? TryBuild(HostPaymentSnapshot s)
    {
        if(s.TripId==Guid.Empty||s.Issuer!=Issuer||!s.QuoteBound||s.PaymentMethod!="host_wallet"||
            !Guid.TryParseExact(s.Subject,"D",out var subject)||subject==Guid.Empty||
            s.Subject!=subject.ToString("D")||s.FareAmount<=0||s.FareAmount>100_000_000||s.FareAmount!=decimal.Truncate(s.FareAmount))return null;
        // Same canonical trip always requests same intent; one merchant and one VND amount.
        return new(s.TripId,s.TripId,"ymo",Issuer,subject,"VND",(long)s.FareAmount);
    }
    // Only called after future server-to-server authentication. A result does NOT change trip state.
    public static bool Matches(HostPaymentRequest r,HostPaymentResult x)
    {
        if(r.IntentId==Guid.Empty||r.TripId!=r.IntentId||r.Merchant!="ymo"||r.Issuer!=Issuer||r.Subject==Guid.Empty||
            r.Currency!="VND"||r.AmountVnd is <=0 or >100_000_000||
            x.IntentId!=r.IntentId||x.TripId!=r.TripId||x.Merchant!=r.Merchant||x.Issuer!=r.Issuer||
            x.Subject!=r.Subject||x.Currency!=r.Currency||x.AmountVnd!=r.AmountVnd)return false;
        return x.Status switch{
            "partial_refund"=>x.RefundedVnd>0&&x.RefundedVnd<r.AmountVnd,
            "refunded"=>x.RefundedVnd==r.AmountVnd,
            "pending" or "unknown" or "paid" or "failed" or "cancelled"=>x.RefundedVnd==0,
            _=>false
        };
    }
}
