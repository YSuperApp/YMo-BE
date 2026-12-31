# System wallet

## Scope
Migration `20261231065755_AddSystemWallet` adds SystemWallet, TripPayment and SystemWalletTransaction. Singleton SYSTEM_VND starts at zero; existing driver fees are not backfilled. No customer checkout, payment callbacks, online capture/release/refund operations, voucher budgets or manual balance mutations are enabled.

SystemWallet.Balance is available system funds. TripHeldBalance is separate and remains zero until online integration. TripPayment stores future provider attempts, successful payment uniqueness, funds states and refund reference. JSON API monetary values are decimal-integer strings, database money is numeric(18,0). Ledger ordering uses Sequence, with unique accounting keys and driver counterpart references. Deletions are restricted by foreign keys; downgrade refuses financial data.

## Accounting
DriverTripWalletSettlement credits the system fee in the same outer transaction that debits the driver. Lock order: driver wallet then singleton system wallet. Unique trip/platform-fee and driver-counterpart indexes prevent duplicates. Failure, overflow or a lost completion race rolls back both wallets and trip state. Zero fee creates no movement. Existing confirmed online settlement behavior is preserved; the future payment integration must implement held-fund receipt/release atomically before customer online checkout is enabled. SettledAt is populated only for paid fares with a complete financial snapshot (legacy missing subsidy becomes zero after the unsupported-voucher check).

## Read API
GET /api/admin/system-wallet?page=1&pageSize=20&type=PlatformFee. Session authentication and AdminOverview restrict access to current database Super Admin accounts; service bearer tokens are rejected. No-store. Repeatable-read balances, totals and page. PageSize 20/50; optional Type exact enum name. Does not expose provider transaction IDs. No mutation endpoints.

## Admin
YMo-Admin /system-wallet under Finance, label Ví admin. Available balance, trip-held balance, total recorded platform fees, ordered ledger, type filter and paging. Non-super users cannot fetch the wallet. Uses actual API; synthetic fixtures only in tests.

## Verification
38 focused PostgreSQL and HTTP tests passed: SystemWallet*, DriverWalletSettlementTests, DriverWalletSettlementSchemaTests, TripSchemaDatabaseTests. Frontend typecheck/lint, all 77 Node contract tests and static export passed; synthetic browser checks at 390/768/1440 passed for data, filters, empty/error/retry and authorization. Earlier DriverWalletSettlementMigrationTests have a pre-existing fixture mismatch: historical DriverProfiles lacks today's PhoneNumber; those three tests were not changed. The new migration has its own upgrade/no-backfill/empty-down-up and protected-downgrade test.

## Database application
Verified the configured remote Neon database has only AddSystemWallet pending. Automatic approval review blocked schema application until the target environment is confirmed by the user. Configuration says Development; database is remote neondb. No application database schema changes have been made by this feature yet. Migration has been fully applied and tested only in isolated local PostgreSQL fixture databases.
