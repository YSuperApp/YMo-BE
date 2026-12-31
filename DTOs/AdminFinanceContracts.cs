namespace YMo_BE.DTOs;

public sealed record FinanceMetric(string Value, string PreviousValue, decimal? ChangePercent);
public sealed record FinanceMetrics(FinanceMetric PlatformRevenue, FinanceMetric CustomerPayments, FinanceMetric DriverIncome, FinanceMetric PlatformFees, FinanceMetric CustomerRefunds);
public sealed record FinancePoint(string Label, string Revenue, string Payments, string Payouts, string Fees);
public sealed record FinanceServiceShare(string Code, string Amount, decimal? Percent);
public sealed record FinanceCashflow(string CustomerReceipts, string DriverPayments, string CustomerRefunds, string? OperatingCosts, string TripNet);
public sealed record FinanceWithdrawalCounts(int Total, int Pending, int Processing, int Completed, int Rejected, int Cancelled);
public sealed record AdminFinanceView(string Range, DateOnly FromDate, DateOnly ToDate, string TimeZone, DateTimeOffset GeneratedAt,
    FinanceMetrics Metrics, IReadOnlyList<FinancePoint> Chart, IReadOnlyList<FinanceServiceShare> Services, FinanceCashflow Cashflow,
    SystemWalletView Wallet, AdminWithdrawalPage Withdrawals, FinanceWithdrawalCounts WithdrawalCounts);
