# Admin finance read API

GET /api/admin/finance?range=today|week|month&transactions=recent|refunds returns one repeatable-read finance snapshot. Super Admin session only, no-store; anonymous/non-super/service bearer are rejected. No new schema/migration, payment workflow, financial mutations or historical backfill.

## Metrics
All amounts are integer decimal strings. Platform revenue/fee series sum recorded SystemWalletTransaction PlatformFee credits and fee-reversal balance changes by CreatedAt. Service split joins those events to trip vehicle type. Customer payments sum paid TripFare.FareAmount by PaidAt, including cash paid directly to drivers. Driver income sums completed paid fare minus commission by trip EndedAt. Refunds sum recorded CustomerRefund held debits. Calendar is Asia/Ho_Chi_Minh, inclusive date labels/exclusive UTC end, equal preceding period comparisons. Daily/hourly buckets aggregate in SQL over all rows, not the recent list. Negative fee adjustments are supported; service percentages are null when a donut would misrepresent negative totals.

System trip cashflow uses actual held receipts/payouts/refunds only, excluding direct driver cash. OperatingCosts is null because no expense ledger exists. TripNet is receipts minus payouts minus refunds, explicitly excluding untracked expenses. Current wallet/held balance and lifetime gross fee total are separate from period metrics. No TripPayment+TripFare double counting.

Wallet and withdrawal lists in the snapshot are period-filtered BEFORE Take(50), with exact period totals; refund tab filters CustomerRefund on the server. Withdrawal status counts are lifetime. One endpoint replaces the previous multiple frontend reads.

GET /api/admin/system-wallet preserves existing page/pageSize/type defaults and adds fromDate/toDate (inclusive Vietnam dates) and status=posted. Filters apply before count/paging; invalid/reversed/overflow dates or unknown statuses return 400. No pending ledger entries are fabricated.

## Validation
11 PostgreSQL/HTTP tests passed: entire-period totals beyond 50 rows, Vietnam midnight boundaries, page counts, empty calendar, fee reversals, cash excluded from held cashflow, online receipt/payout/refund fixtures, invalid inputs and persisted Super Admin authorization. Frontend contract tests preserve exact money and validate malformed snapshots, dates, counts, nested lists and cancellation. No remote database schema was changed.
