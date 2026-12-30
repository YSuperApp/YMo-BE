# Driver wallet settlement on trip completion

## Objective and scope
Implement backend wallet accounting during trip completion using the existing `DriverWallet`, `DriverWalletTransaction`, `DriverWithdrawal` and `TripFare` domain. The user's follow-up explicitly excludes implementing deposits and withdrawals at this time. Existing withdrawal data and `HeldBalance` remain intact.

## Findings
- `DriverRepository.WithDriverLockAsync` already owns a database transaction, locks the driver's profile row, saves changes and commits. Trip completion runs inside that boundary and locks the trip row.
- Wallet balances and transaction snapshots currently both prohibit negative available balances. `HeldBalance` and `HeldBalanceAfter` must retain their nonnegative constraints; money stays `numeric(18,0)`.
- Completion currently applies a stored/default platform fee and writes trip/assignment completion; it does not update wallets.
- Wallet read/history endpoints already exist. History provides signed balance changes but lacks a distinct trip-code field and uses random UUIDs as a timestamp tie-breaker.
- Customer booking currently supports cash and stores a quoted fare. Paid online fare state is modeled but there is no production payment-confirmation integration. Subsidy/promotion fields exist without a defined earning calculation or voucher redemption flow.

## Rules and acceptance criteria
1. Cash completion deducts only the persisted platform fee from `Balance`. It must succeed when the resulting balance is negative and must not credit gross fare. Write one positive-amount `PlatformFee` ledger entry, preserving the existing convention that transaction type determines debit/credit.
2. Paid online completion credits the persisted gross driver entitlement using `TripIncome`, then deducts the stored fee using `PlatformFee`. Capture the balance after each step, with both entries referencing the same trip and including its human-readable code in the description.
3. The same database transaction commits trip/assignment completion, wallet changes and ledger entries. Any failure, including creating the second ledger entry, rolls everything back. Keep notifications/session settlement after successful commit.
4. Lock the wallet row inside the existing driver/trip transaction. Reuse/create a missing legacy wallet under the driver lock and unique driver constraint. All monetary inputs come from persisted backend fare data, never driver request amounts.
5. Use exact unique keys `trip:{TripId:D}:income` and `trip:{TripId:D}:platform-fee`. Completion retries and concurrent requests must not post twice. No automatic historical backfill of already-completed trips without ledger entries is included.
6. Reuse stored commission when present. Retain the existing approved completion-fee policy when commission has not yet been determined; do not reprice the trip or apply a new tariff.
7. Income statistics remain based on completed-trip earnings for cash and online, independent of wallet `TripIncome` entries. A cash fee debit must not replace or erase the trip's net-income statistics.
8. Zero-valued movements create no financial ledger entry, consistent with the existing strictly-positive `Amount` constraint. Zero-fare/zero-fee trips still complete idempotently. Validate missing/invalid amounts and numeric overflow before committing.

## Proposed decisions requiring review
- For an online trip without persisted `PaymentStatus = Paid` and `PaidAt`, reject completion with a clear business conflict and leave the trip/wallet unchanged. Do not silently mark it paid or create a new payment gateway/webhook in this task.
- Ordinary fares with no promotion and null/zero subsidy use the stored `FareAmount` as driver entitlement before fees. A nonzero subsidy or promotion reference requires a confirmed accounting rule; fail explicitly rather than inventing how to add/subtract it. No live voucher flow currently exists to preserve.
- Add a generated monotonic ordering column to the existing wallet transaction table if needed for reliable ledger ordering. It is ordering metadata, not a duplicate monetary or debt field. Use it as the timestamp tie-breaker so same-time income/fee entries retain their true insertion order. Existing historical rows retain deterministic legacy ordering; do not claim an unknowable historical order can be reconstructed.
- Scope is backend only. The current Driver client validates balances as nonnegative; document that its wallet parser must accept negative `Balance`/`BalanceAfter` before negative balances can render there. Do not silently expand into deposit/withdrawal UI or payment integrations.

## API contract
- Keep `POST /api/driver/dispatch/trips/{id}/complete`, `GET /api/driver/wallet`, and `GET /api/driver/wallet/transactions`.
- Preserve existing exact integer money strings and existing `Amount`/signed `BalanceChange` meaning. Allow signed `Balance` and `BalanceAfter`; held balances stay nonnegative.
- Extend wallet history items with nullable `TripCode` and ordering metadata only if exposed for clients; keep existing fields compatible.
- Descriptions: `Tiền chuyến đi #MãChuyến.` and `Phí nền tảng chuyến #MãChuyến.`
- Preserve current pagination, date filters and ownership checks. Return structured business conflicts for unpaid online trips or unsupported/incomplete fare data.

## Structure, conventions and boundaries
- Use current EF Core/PostgreSQL entities and scoped services/repositories. Place accounting logic beside existing wallet services and invoke it inside the transaction already owned by `WithDriverLockAsync`; do not open a nested transaction or commit independently.
- Example lock convention: `SELECT * FROM "DriverWallet" WHERE "DriverId" = {driverId} FOR UPDATE`, using parameterized EF APIs. Maintain consistent driver → trip → wallet locking order.
- Production changes stay in existing wallet/dispatch service, DTO, repository, configuration and migration areas. Tests live in `tests/YMo.Driver.Tests`; final handoff: `docs/handoffs/driver-wallet-trip-settlement.md`.
- Always: preserve unrelated work, derive amounts from stored data, retain exact decimals, verify rollback/concurrency with real isolated PostgreSQL.
- Ask first: additional providers, dependencies, production migrations/deployment, or an accounting rule for vouchers/subsidies.
- Never: add another wallet/debt table, a duplicate debt balance, accept monetary settlement amounts from the driver frontend, change dispatch matching/booking pricing, or implement deposit/withdrawal endpoints in this task.

## Ordered implementation tasks
1. Schema slice: add regression tests proving negative available balances/snapshots are accepted and negative held balances remain rejected. Update constraints, add ledger ordering metadata if approved, generate migration/model snapshot, and inspect upgrade/downgrade SQL. Downgrade must refuse to reintroduce nonnegative constraints over negative data rather than erasing debt.
2. Settlement slice: add failing integration tests, implement persisted-amount accounting within the existing completion transaction, wallet row locking and idempotency. Verify cash/paid-online outcomes before extending API history.
3. History slice: add trip code and deterministic order, preserve signed debit/credit response fields and existing filtering/ownership behavior. Verify repeated timestamps and page boundaries.
4. Integration/review: cover completion retry, concurrent wallet updates and forced failure after online income but before fee; verify trip state, balance and ledger all roll back together. Run relevant existing completion/session/income/history suites and backend build. Record files, migration, API changes, actual test results and client/payment limitations in the handoff.

## Test matrix
- Cash with sufficient, insufficient and already-negative balance.
- Paid online with positive/negative balance; exact income/fee intermediate balances and shared trip reference.
- Unpaid/failed/cancelled online payment cannot post; no false payment confirmation.
- Zero movements, missing fare, preserved stored fee and unsupported promotion/subsidy data.
- Sequential and concurrent duplicate completion requests; independent trips updating the same wallet; missing legacy wallet.
- Forced second-entry failure rolls back the first entry, wallet and trip completion; transaction limits/overflow.
- Stable history ordering at identical timestamps, signed balance serialization, driver isolation, pagination and cash+online income statistics.
- Deposit/withdrawal request and confirmation tests are excluded by the user's scope correction; existing relevant regressions remain enabled.

## Commands
From `YMo-BE`:
- `dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj --filter FullyQualifiedName~DriverWallet`
- `dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj --filter "FullyQualifiedName~TripCompletion|FullyQualifiedName~DispatchService|FullyQualifiedName~DriverIncome"`
- `dotnet build --no-restore`
- Use the repository's existing EF tooling to generate the migration and review its SQL before applying it only to fixture-owned test databases. Do not run migrations on the configured production/development application database as part of implementation.

## Review status
Approved by the user before implementation. Deposit/withdrawal work is explicitly removed. The user also confirmed promotion codes are not implemented and must remain outside this task; no voucher/redemption flow is added.
