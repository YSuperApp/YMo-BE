using Xunit;
using YMo_BE.Dispatch;

namespace YMo.Driver.Tests;

public sealed class CustomerDispatchRankingTests
{
    private static CustomerDispatchRanking.Candidate Candidate(int id,int eta,int completed,decimal rating,bool auto=true) =>
        new(new PickupRoute(new Guid(id,0,0,new byte[8]),eta,100),auto,completed,rating);

    [Fact]
    public void NearBandThenDailyCountThenRatingKeepManualSlot()
    {
        var a=Candidate(1,100,5,5);var manual=Candidate(2,110,0,5,false);
        var b=Candidate(3,140,1,4);var c=Candidate(4,160,1,5);
        var far=Candidate(5,161,0,5);
        var result=CustomerDispatchRanking.Order(new[]{a,manual,b,c,far},60,_=>0);
        Assert.Equal(new[]{c.Route,manual.Route,b.Route,a.Route,far.Route},result);
    }

    [Fact]
    public void ExactTiesUseRandomOrderNotDriverId()
    {
        var a=Candidate(1,100,0,5);var b=Candidate(2,100,0,5);
        Assert.Equal(new[]{b.Route,a.Route},CustomerDispatchRanking.Order(new[]{a,b},0,_=>0));
        Assert.Equal(new[]{a.Route,b.Route},CustomerDispatchRanking.Order(new[]{a,b},0,n=>n-1));
    }

    [Fact]
    public void InvalidAutoDataNotInventedAndVietnamMidnightIsHalfOpen()
    {
        var missing=Candidate(1,100,-1,5);var good=Candidate(2,101,0,5);
        Assert.Equal(good.Route,Assert.Single(CustomerDispatchRanking.Order(new[]{missing,good},60)));
        var before=CustomerDispatchRanking.DayBounds(DateTimeOffset.Parse("2026-12-24T16:59:59Z"));
        var after=CustomerDispatchRanking.DayBounds(DateTimeOffset.Parse("2026-12-24T17:00:00Z"));
        Assert.Equal(DateTimeOffset.Parse("2026-12-23T17:00:00Z"),before.Start);
        Assert.Equal(before.End,after.Start);
        Assert.Equal(TimeSpan.FromDays(1),after.End-after.Start);
    }
}
