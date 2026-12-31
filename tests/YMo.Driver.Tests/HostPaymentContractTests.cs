using Xunit;
using YMo_BE.Services.Customers;
namespace YMo.Driver.Tests;
public sealed class HostPaymentContractTests
{
    [Fact] public void CanonicalQuoteAmountAndIdentityAreStableAndCashIsNeverConverted()
    {
        var s=new HostPaymentSnapshot(Guid.NewGuid(),HostPaymentContract.Issuer,Guid.NewGuid().ToString("D"),12000m,true,"host_wallet");
        var r=Assert.IsType<HostPaymentRequest>(HostPaymentContract.TryBuild(s));
        Assert.Equal(r,HostPaymentContract.TryBuild(s));Assert.Equal(s.TripId,r.IntentId);Assert.Equal(12000L,r.AmountVnd);
        foreach(var invalid in new[]{s with{PaymentMethod="cash"},s with{QuoteBound=false},s with{FareAmount=1.5m},
            s with{Issuer="https://foreign.invalid/"},s with{Subject="bad"},s with{FareAmount=0},s with{FareAmount=100000001}})
            Assert.Null(HostPaymentContract.TryBuild(invalid));
    }
    [Fact] public void WrongOwnerTripIntentMerchantAmountCurrencyAndRefundAreRejected()
    {
        var r=Assert.IsType<HostPaymentRequest>(HostPaymentContract.TryBuild(new(Guid.NewGuid(),HostPaymentContract.Issuer,Guid.NewGuid().ToString("D"),12000m,true,"host_wallet")));
        var x=new HostPaymentResult(r.IntentId,r.TripId,r.Merchant,r.Issuer,r.Subject,r.Currency,r.AmountVnd,"unknown",0);
        Assert.True(HostPaymentContract.Matches(r,x));Assert.True(HostPaymentContract.Matches(r,x with{Status="paid"}));
        Assert.True(HostPaymentContract.Matches(r,x with{Status="partial_refund",RefundedVnd=1000}));
        Assert.True(HostPaymentContract.Matches(r,x with{Status="refunded",RefundedVnd=12000}));
        foreach(var invalid in new[]{x with{Subject=Guid.NewGuid()},x with{IntentId=Guid.NewGuid()},x with{TripId=Guid.NewGuid()},
            x with{Merchant="other"},x with{Issuer="https://foreign.invalid/"},x with{Currency="USD"},x with{AmountVnd=12001},
            x with{Status="unknown",RefundedVnd=1},x with{Status="partial_refund",RefundedVnd=12000},x with{Status="made_up"}})
            Assert.False(HostPaymentContract.Matches(r,invalid));
    }
}
