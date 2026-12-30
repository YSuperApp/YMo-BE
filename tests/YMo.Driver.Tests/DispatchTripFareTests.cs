using Xunit;
using YMo_BE.Dispatch;

namespace YMo.Driver.Tests;

public sealed class DispatchTripFareTests
{
    [Fact]
    public void Trip_exposes_the_customer_quote_without_deducting_driver_commission()
    {
        var trip = new DispatchTrip {Fare = new TripFare {FareAmount = 60000, CommissionAmount = 12000}};
        Assert.Equal("60000", DriverDispatchService.Map(trip).FareAmount);
    }

    [Fact]
    public void Missing_fare_is_not_replaced_with_zero()
    {
        Assert.Null(DriverDispatchService.Map(new DispatchTrip()).FareAmount);
        Assert.Null(DriverDispatchService.Map(new DispatchTrip {Fare = new TripFare()}).FareAmount);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("999999999999999999")]
    public void Whole_vnd_amount_is_preserved_exactly(string amount)
    {
        var trip = new DispatchTrip {Fare = new TripFare {FareAmount = decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)}};
        Assert.Equal(amount, DriverDispatchService.Map(trip).FareAmount);
    }
}
