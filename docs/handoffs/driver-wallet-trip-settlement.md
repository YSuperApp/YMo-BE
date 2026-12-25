# Driver wallet settlement on trip completion

## Delivered scope
- Backend only. Cash completion deducts the stored platform fee; it never credits cash received directly by the driver. Negative available balances represent fee debt.
- Confirmed-paid online completion records gross `TripIncome` followed by a separate `PlatformFee`, capturing each intermediate balance. Credits naturally offset existing negative balances.
- `Balance` and `BalanceAfter` may be negative. Held balances remain nonnegative; all money stays `numeric(18,0)`.
- No deposits, withdrawal endpoints, promotion-code flow, repricing, dispatch matching changes or payment-provider integration were added. Existing withdrawal schema and enum types remain intact.

## Accounting and atomicity
- `DriverDispatchService.TransitionAsync` invokes the scoped `DriverTripWalletSettlement` inside `DriverRepository.WithDriverLockAsync`, using the same `AppDbContext` and transaction.
- Lock order is driver profile → trip → wallet. Wallet rows are locked with parameterized `FOR UPDATE`; a missing legacy wallet is created under the existing driver lock/unique owner constraint.
- Completion retries return the existing completed trip. New postings use globally unique keys `trip:{TripId:D}:income` and `trip:{TripId:D}:platform-fee`. Inconsistent preexisting ledger entries for an unfinished trip return `TRIP_WALLET_ALREADY_POSTED` rather than double-posting.
- The online income step calls `SaveChangesAsync` inside the outer transaction before adding the fee. This allocates income's database sequence before fee's; it does not commit independently. A second-step failure rolls back the income, wallet and trip completion together. Notifications and session settlement remain after commit.
- Amounts come from persisted `TripFare.FareAmount` and `CommissionAmount`. Existing fee values are retained; missing fees use the already-approved completion fee policy. Missing amounts and out-of-range intermediate balances fail explicitly. Zero-valued movements do not create ledger rows, preserving the positive-amount constraint.
- Income statistics still sum completed-trip net earnings for cash and online, independently of wallet ledger credits. No historical settlement backfill occurs for trips already completed before this feature.

## APIs
- `POST /api/driver/dispatch/trips/{id}/complete`: performs atomic wallet posting on first valid completion. Online fare must already have server-persisted `PaymentStatus=Paid` and `PaidAt`; otherwise HTTP 409 `TRIP_PAYMENT_NOT_CONFIRMED` leaves trip/wallet unchanged. The driver cannot supply or confirm monetary amounts/payment success.
- `GET /api/driver/wallet`: retains exact string amounts and now supports signed `balance`. `heldBalance` remains nonnegative.
- `GET /api/driver/wallet/transactions`: adds nullable `tripCode`; preserves positive `amount`, signed `balanceChange`, signed `balanceAfter` and existing held-balance fields. History orders by `CreatedAt DESC, Sequence DESC` and retains owner/date/direction filters and pagination under a repeatable-read snapshot.
- Descriptions are `Tiền chuyến đi #MãChuyến.` and `Phí nền tảng chuyến #MãChuyến.`. Non-trip legacy/withdrawal rows retain a null trip code.
- Additional business conflicts: `TRIP_FARE_NOT_READY`, `WALLET_BALANCE_LIMIT`, `TRIP_SUBSIDY_NOT_SUPPORTED`. The last guard prevents silently inventing an earning rule if unsupported promotion/subsidy data is manually populated; no redemption feature is implemented.

## Migration and rollout
- Migration: `20261225042154_AddDriverTripWalletSettlement`, with generated designer/model snapshot.
- Relaxes only the available-balance checks. Adds a generated, unique bigint `Sequence` to the existing ledger table, preserving legacy timestamp/UUID order and continuing the identity counter after backfill. No table or duplicated debt/money field is added.
- Upgrade/downgrade SQL was generated for review at `.local/driver-wallet-settlement-up.sql` and `.local/driver-wallet-settlement-down.sql` (ignored local artifacts).
- Downgrade refuses while either a current available balance or a historical available-balance snapshot is negative, preserving debt/audit data instead of deleting or clamping it.
- Apply the migration before deploying this backend version. No application/production database migration is performed by this task; verification uses only fixture-created random PostgreSQL databases on localhost:55432.

## Compatibility limits
- The current Driver frontend parser rejects negative `balance` and `balanceAfter`. It needs a separate client update before the wallet screen can render debt. Frontend files are intentionally unchanged under the approved backend-only scope.
- No live online-payment confirmation integration exists yet. This feature consumes trusted persisted paid state and does not fabricate it. `TripFare.SettledAt` retains its existing payment-domain meaning/constraints; wallet idempotency comes from completion state and ledger keys.
- Already-completed historical trips are not automatically posted. Any backfill/reconciliation needs a separate reviewed accounting procedure.

## Files changed
- Integration: `Dispatch/DriverDispatchService.cs`, `Services/DriverTripWalletSettlement.cs`, `Program.cs`.
- Schema/model: `Entities/DriverWalletTransaction.cs`, `Data/Configurations/DriverWalletConfiguration.cs`, new migration/designer and `Migrations/AppDbContextModelSnapshot.cs`.
- API/history: `DTOs/DriverWalletContracts.cs`, `Interfaces/IDriverWalletRepository.cs`, `Repositories/DriverWalletRepository.cs`, `Services/DriverWalletService.cs`.
- New regression suites: `DriverWalletSettlementTests.cs`, `DriverWalletSettlementSchemaTests.cs`, `DriverWalletSettlementMigrationTests.cs`.
- Existing test adaptation: `DispatchServiceTests.cs` supplies a persisted quote and the new scoped dependency; `CustomerDispatchFlowTests.cs` supplies that dependency; `DriverWalletTests.cs` adapts the history projection; `TripSchemaDatabaseTests.cs` uses confirmed-paid online fare and verifies only the completing driver is credited.
- Documentation/allowlists: `.gitignore`, `docs/specs/driver-wallet-trip-settlement.md`, this handoff.

## Verification
- Schema tests reject negative held balances while allowing negative available balances/snapshots.
- Real PostgreSQL tests cover cash positive/insufficient/negative balance; online positive/negative balance; unpaid/failed/cancelled payment rejection; exact intermediate balances; duplicate/concurrent completion; distinct trips posting to one wallet; missing legacy wallets; zero fare/fee; missing fare/overflow rollback; gross-income/fee ordering; owner/date/page filtering; and trip-based income independent of cash wallet credits.
- A forced database failure on the fee entry proves the previously saved online income and completion state roll back, and retry then succeeds once.
- Migration tests cover existing-ledger ordering/backfill, sequence continuation, upgrade/downgrade roundtrip, model consistency and refusal to downgrade negative data.
- Final broad suite: **312 passed, 0 failed** using `dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj --no-restore --filter 'FullyQualifiedName!~Redis&FullyQualifiedName!~CustomerDispatchFlowTests' --verbosity quiet`. Redis-dependent suites are excluded because no isolated `YMO_TEST_REDIS` is configured.
- Earlier focused schema/settlement/history and migration runs passed; the forced second-entry rollback test was verified against real PostgreSQL. The prior unpaid-online reassignment test was updated to use paid persisted fare, matching the newly approved completion gate.
- Generated upgrade/downgrade SQL was inspected; no new table or withdrawal-schema operation appears. `git diff --check` passes. The only test-project analyzer warning observed is the preexisting xUnit2031 in `DriverDemoConcurrencyTests.cs`.
- Final `dotnet build --no-restore --verbosity quiet`: **0 warnings, 0 errors**. The isolated PostgreSQL test instance was stopped after verification. No production/development application migration, commit, push or deployment was performed.
