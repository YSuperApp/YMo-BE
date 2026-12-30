# Driver withdrawal request

## Accepted scope
Earnings -> Withdraw -> amount entry -> Send request. Whole positive VND up to available balance, using the fixed beneficiary in DriverBank. Only staff update that bank through profile management. No withdrawal fee/minimum, beneficiary snapshots, schema changes or payout execution.

## Contract and rules
Authenticated GET /api/driver/withdrawals/options returns exact balance/heldBalance strings and nullable masked saved bank. POST /api/driver/withdrawals accepts only requestId UUID and amount string (positive integer, <=18 digits). Resolve driver/wallet/bank on server. Same owner/amount/request ID safely replays; changed amount/owner conflicts. Validate bank exists and available balance before reserving funds.

Lock driver profile then wallet in one transaction. Insert Pending DriverWithdrawal, move Balance into HeldBalance, write one WithdrawalHold ledger and one durable notification. Preserve existing retry, concurrency, overflow and ownership protections. Keep bank data solely in DriverBank; any future admin payout uses the registered bank, including staff-authorized updates.

## Plan and verification
1. DTO/service/controller with existing tables, no migration.
2. Driver amount screen, protected route, Earnings link and session-bound retry handling.
3. Verify xUnit withdrawal/admin-list/wallet-settlement tests, Driver TypeScript/ESLint and six Node tests; update handoff. No commits or live database writes.
