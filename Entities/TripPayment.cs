namespace YMo_BE.Entities;

public enum OnlinePaymentStatus { Pending, Paid, Failed, Cancelled }
public enum TripFundsStatus { NotReceived, Held, Settled, RefundPending, Refunded }

// Storage contract only. Customer online payment endpoints are implemented separately.
public sealed class TripPayment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TripId { get; set; }
    public decimal Amount { get; set; }
    public string Provider { get; set; } = "";
    public string OrderCode { get; set; } = "";
    public string? ProviderTransactionId { get; set; }
    public OnlinePaymentStatus PaymentStatus { get; set; }
    public TripFundsStatus FundsStatus { get; set; }
    public string? RefundReference { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
    public DateTimeOffset? SettledAt { get; set; }
    public DateTimeOffset? RefundedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
