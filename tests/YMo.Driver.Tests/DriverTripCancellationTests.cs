using Xunit;
using YMo_BE.Dispatch;
using YMo_BE.Helpers;

namespace YMo.Driver.Tests;

public sealed class DriverTripCancellationTests
{
    [Fact]
    public void Cancelling_a_started_trip_ends_it_without_redispatching_or_completing_it()
    {
        var trip = Trip(DispatchTripStatus.InProgress);
        var assignment = Assignment(trip, TripAssignmentStatus.InProgress);
        var now = DateTimeOffset.UtcNow;
        DriverDispatchService.CancelAssignment(trip, assignment, now, 180);
        Assert.Equal(DispatchTripStatus.Cancelled, trip.Status);
        Assert.Equal(TripAssignmentStatus.Cancelled, assignment.Status);
        Assert.Equal(now, trip.EndedAt); Assert.Equal(now, assignment.EndedAt);
        Assert.Equal(TripCancellationActor.Driver, trip.CancelledBy);
        Assert.Equal(TripCancellationActor.Driver, assignment.CancelledBy);
        Assert.Equal(trip.CancellationReason, assignment.CancellationReason);
        Assert.Equal(TripPaymentStatus.Cancelled, trip.Fare!.PaymentStatus);
        Assert.Null(trip.Fare.PaidAt);
        Assert.Equal(60000, trip.Fare.FareAmount);
    }

    [Theory]
    [InlineData(TripAssignmentStatus.Accepted)]
    [InlineData(TripAssignmentStatus.Arrived)]
    public void Cancelling_before_start_preserves_existing_driver_redispatch(TripAssignmentStatus status)
    {
        var trip = Trip(DispatchTripStatus.Assigned);
        var assignment = Assignment(trip, status);
        var now = DateTimeOffset.UtcNow;
        DriverDispatchService.CancelAssignment(trip, assignment, now, 180);
        Assert.Equal(DispatchTripStatus.Searching, trip.Status);
        Assert.Equal(now.AddSeconds(180), trip.SearchUntil);
        Assert.Equal(now, trip.NextAttemptAt);
        Assert.Null(trip.EndedAt); Assert.Null(trip.CancelledBy);
        Assert.Equal(TripPaymentStatus.Pending, trip.Fare!.PaymentStatus);
        Assert.Equal(TripAssignmentStatus.Cancelled, assignment.Status);
    }

    [Fact]
    public void Cancelling_does_not_fabricate_a_refund_for_a_paid_fare()
    {
        var trip = Trip(DispatchTripStatus.InProgress);
        trip.Fare!.PaymentStatus = TripPaymentStatus.Paid;
        var paidAt = DateTimeOffset.UtcNow.AddMinutes(-1); trip.Fare.PaidAt = paidAt;
        DriverDispatchService.CancelAssignment(trip, Assignment(trip, TripAssignmentStatus.InProgress), DateTimeOffset.UtcNow, 180);
        Assert.Equal(TripPaymentStatus.Paid, trip.Fare.PaymentStatus);
        Assert.Equal(paidAt, trip.Fare.PaidAt);
    }

    [Fact]
    public void Completed_or_ended_assignments_cannot_be_cancelled()
    {
        var trip = Trip(DispatchTripStatus.Completed);
        Assert.Throws<BusinessException>(() => DriverDispatchService.CancelAssignment(trip, Assignment(trip, TripAssignmentStatus.Completed), DateTimeOffset.UtcNow, 180));
        trip.Status = DispatchTripStatus.InProgress;
        var assignment = Assignment(trip, TripAssignmentStatus.InProgress); assignment.EndedAt = DateTimeOffset.UtcNow;
        Assert.Throws<BusinessException>(() => DriverDispatchService.CancelAssignment(trip, assignment, DateTimeOffset.UtcNow, 180));
    }

    private static DispatchTrip Trip(DispatchTripStatus status) => new() {Status = status, Fare = new TripFare {FareAmount = 60000, PaymentStatus = TripPaymentStatus.Pending}};
    private static TripAssignment Assignment(DispatchTrip trip, TripAssignmentStatus status) => new() {TripId = trip.Id, Trip = trip, Status = status};
}
