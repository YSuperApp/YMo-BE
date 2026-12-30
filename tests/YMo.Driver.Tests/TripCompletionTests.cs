using Xunit;
using YMo_BE.Dispatch;

namespace YMo.Driver.Tests;

public sealed class TripCompletionTests
{
    [Theory]
    [InlineData(60000, 15000, "45000")]
    [InlineData(60002, 15001, "45001")]
    [InlineData(0, 0, "0")]
    public void Completion_records_the_approved_25_percent_fee_and_returns_net_income(int amount, int fee, string net)
    {
        var trip = new DispatchTrip {Fare = new TripFare {FareAmount = amount}};
        DriverDispatchService.ApplyCompletionFee(trip.Fare);
        Assert.Equal(25m, trip.Fare.CommissionRate);
        Assert.Equal((decimal)fee, trip.Fare.CommissionAmount);
        var response = DriverDispatchService.Map(trip);
        Assert.Equal(fee.ToString(System.Globalization.CultureInfo.InvariantCulture), response.CommissionAmount);
        Assert.Equal(net, response.DriverIncomeAmount);
    }

    [Fact]
    public void Existing_fee_is_preserved_and_repeated_completion_does_not_deduct_twice()
    {
        var trip = new DispatchTrip {Fare = new TripFare {FareAmount = 60000, CommissionRate = 20, CommissionAmount = 12000}};
        DriverDispatchService.ApplyCompletionFee(trip.Fare);
        DriverDispatchService.ApplyCompletionFee(trip.Fare);
        Assert.Equal(12000m, trip.Fare.CommissionAmount);
        Assert.Equal(20m, trip.Fare.CommissionRate);
        Assert.Equal("48000", DriverDispatchService.Map(trip).DriverIncomeAmount);
    }

    [Fact]
    public void Missing_fare_is_not_replaced_with_invented_income_or_fee()
    {
        DriverDispatchService.ApplyCompletionFee(null);
        var trip = new DispatchTrip {Fare = new TripFare()};
        DriverDispatchService.ApplyCompletionFee(trip.Fare);
        Assert.Null(trip.Fare.CommissionAmount);
        Assert.Null(DriverDispatchService.Map(trip).DriverIncomeAmount);
        Assert.Null(DriverDispatchService.Map(new DispatchTrip()).CommissionAmount);
    }

    [Fact]
    public void Money_is_returned_exactly_beyond_javascript_safe_integer_range()
    {
        var trip = new DispatchTrip {Fare = new TripFare {FareAmount = 999999999999999999m}};
        DriverDispatchService.ApplyCompletionFee(trip.Fare);
        Assert.Equal("250000000000000000", DriverDispatchService.Map(trip).CommissionAmount);
        Assert.Equal("749999999999999999", DriverDispatchService.Map(trip).DriverIncomeAmount);
    }
}
