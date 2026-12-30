# Driver wallet and earnings reads

## Scope / approved contract
Create exactly DriverWallet, DriverWalletTransaction and DriverWithdrawal. DriverWallet: Id, unique DriverId, Balance, HeldBalance, CreatedAt, UpdatedAt. Ledger: Id, WalletId, Type, Amount, BalanceAfter, HeldBalanceAfter, nullable TripId/WithdrawalId, unique IdempotencyKey, Description, CreatedAt. Withdrawal: Id, WalletId, DriverId, Amount, Status, nullable TransferReference/TransferImageUrl/Note/CompletedAt, CreatedAt, UpdatedAt. No bank snapshot. Monetary columns are numeric(18,0), nonnegative snapshots/balances and positive amounts. Ledger types: 1 TripIncome, 2 PlatformFee, 3 WithdrawalHold, 4 WithdrawalRelease, 5 WithdrawalPaid. Withdrawal status: 0 Pending, 1 Processing, 2 Completed, 3 Rejected, 4 Cancelled. Ledger records describe completed movements only.

## API
Exactly two read endpoints under existing Driver JWT policy, no owner identifiers accepted from callers; no-store:
- GET /api/driver/wallet -> {id:uuid|null,balance:string,heldBalance:string,currency:"VND",updatedAt:date|null}. HeldBalance is reserved for pending/processing withdrawals only. No existing wallet returns zero/null without creating money or a row during GET.
- GET /api/driver/wallet/transactions?page=1&pageSize=20&direction=all|in|out&date=yyyy-MM-dd -> {items,page,pageSize,totalCount,hasMore}. page>=1 <=10000; pageSize 1..50. Descending CreatedAt,Id. Date boundaries use Asia/Ho_Chi_Minh (+07:00). Type 1/4 are incoming; 2/3/5 outgoing. Each item includes type, positive amount, balanceChange, heldBalanceChange, post-balances, description, references and createdAt. Money uses canonical decimal integer strings to preserve all 18 digits in JavaScript.

## Plan
1. Focused tests for schema/constraints, movement semantics, authorization, bounded filtering and API contract. Build entities/configurations and owner-scoped read repository/service/controller.
2. Generate and inspect an additive migration. Backfill zero wallets for existing drivers; provision zero wallet in the existing registration transaction. Do not insert ledger/withdrawal samples or convert demo balances to real money.
3. Replace earnings demo imports with two independent API resources. Preserve layout, visibility toggle and date/direction filters; add real loading/error/empty and paginated history states. Keep deposit/withdraw actions as explicit unconnected placeholders. A paid withdrawal consumes held money only and must not look like a second debit of available funds.
4. Run backend/driver checks, inspect pending migrations, apply only this migration when prerequisites are current. Review owner isolation and session/request cancellation. No auto-commit/push/deploy.

## Structure / commands
Use existing Entities, Data/Configurations, Interfaces, Repositories, Services, DTOs and Controllers/Drivers, with explicit DTO mapping. Driver API/parser in src/services, lifecycle hook in src/hooks, earnings components remain in src/components/driver.
`dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj --filter FullyQualifiedName~DriverWalletTests`
`dotnet ef migrations add AddDriverWallet`; review targeted SQL before `dotnet ef database update AddDriverWallet --no-build`.
`node --experimental-transform-types tests/driver-wallet.test.mjs`; `node_modules/.bin/tsc.cmd --noEmit`; `node_modules/.bin/eslint.cmd src tests/driver-wallet.test.mjs`.

## Future write boundaries
No top-up, fare calculation, trip-income credits, withdrawal submission or admin payout implemented here. Future writes must lock the wallet, atomically change balances and append the ledger, enforce idempotency, and prohibit editing completed ledger rows. Before withdrawing require the driver's bank and block bank changes while requests are active; these rules belong to the future write workflow. Composite FKs ensure withdrawal owner matches wallet and ledger withdrawal belongs to the same wallet. Require private transfer evidence and CompletedAt for completed withdrawals. Do not expose bank details/evidence through the read APIs. Docs/tests are ignored by existing repository rules unless explicitly staged.

## Completed / validation
Migration `20261223042412_AddDriverWallet` applied successfully to the configured PostgreSQL database; subsequent migration listing showed no pending migration. Reviewed SQL only creates the 3 tables, keys/indexes/checks and zero-wallet backfill. Driver registration now adds a zero wallet in the same SaveChanges transaction. No ledger/withdrawal samples were inserted. Backend: 16 focused tests passed, build clean, no pending model changes. Driver: 4 API/precision/date/movement tests and 3 resource lifecycle/pagination/isolation tests passed; TypeScript and source ESLint passed. History count/page queries share a RepeatableRead snapshot. Inspected a separate SSR preview of actual earnings components at widths 390/320: no horizontal overflow or missing artwork. Preview fixtures never enter app sources or database. Native device/API end-to-end QA remains outstanding. Backend/API and driver changes have not been deployed to Render or committed during this task. Home-screen daily income preview is outside this earnings-tab change.
