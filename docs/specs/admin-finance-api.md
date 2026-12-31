# Finance and wallet read integration

Approved scope: read balances/history/filters/statistics only. No system-wallet deposits/withdrawals, customer online payment workflow, migrations or remote schema changes.

GET /api/admin/finance?range=today|week|month&transactions=recent|refunds returns a repeatable-read snapshot, Vietnam calendar period/comparison, exact decimal-string metrics and chart buckets, net recorded platform-fee revenue by vehicle service, current wallet/holds, period-filtered recent ledger and withdrawal rows (50), exact period list totals and lifetime withdrawal status counts. All aggregates query the entire period, never the displayed page.

Definitions: platform revenue is posted platform fees plus fee reversal balance changes; customer payments are paid TripFare amounts by PaidAt (including cash received directly by drivers); driver income is completed paid fare minus commission by trip EndedAt; refunds are posted CustomerRefund held debits. System trip flow uses actual TripPaymentHeld/TripPayout/CustomerRefund ledger movements and excludes direct driver cash. Operating costs stay null because no expense ledger exists; trip net flow excludes those untracked costs. No duplicate counting of TripPayment and TripFare. Lifetime fees/current balances explicitly differ from period metrics.

Extend existing system-wallet GET with optional fromDate/toDate inclusive Vietnam dates and status=posted, validating before querying; preserve existing defaults/signatures for current clients. Filter globally before count/paging. Persisted ledger rows are posted, no pending status invented. Both endpoints require current Super Admin session, no-store, no financial writes. Date limits 2000-02-01 through 9999-12-30, from<=to.

Plan: failing aggregate/date-filter tests -> backend read contracts/services -> exact-money client validation -> replace multi-source finance calls with finance snapshot, global wallet dates -> charts/mix/cashflow/metrics wiring -> PostgreSQL/HTTP tests, frontend contract/render tests, browser fixtures and handoffs.
