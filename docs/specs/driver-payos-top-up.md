# Driver wallet PayOS top-ups

## Objective
Turn the existing amount selection page into authenticated PayOS checkout. The server alone creates orders and credits wallets after verified provider confirmation. No withdrawals, promotions or trip-payment changes.

## Contract
- `POST /api/driver/wallet/top-ups` `{requestId: UUID, amount: integer VND}`: persist intent with server order code, create/recover PayOS payment link; repeated requestId for this driver reuses the intent, different amount returns 409.
- `GET /api/driver/wallet/top-ups/{id}`: ownership-scoped provider reconciliation; returns id, amount string, status, checkoutUrl and timestamps. Also `GET /api/driver/wallet/top-ups/latest` restores most recent intent after app restart.
- `POST /api/payments/payos/webhook`: anonymous bounded raw JSON, verify using official PayOS SDK; unknown orders acknowledge without mutation (including registration sample). Query provider for exact stored order/amount/link and paid state before crediting.
- Public HTTPS return/cancel landing endpoints offer a fixed app deep link. Browser query parameters never confirm payment.

## Rules

User schema revision: do not persist `PaymentLinkId` or `CheckoutUrl` in `DriverWalletTopUp`. Resolve provider information using the unique `OrderCode`; return checkout URLs transiently via the existing API. Add a follow-up migration compatible with databases that already applied the first PayOS migration. Keep signature verification, stored-order/amount checks, webhook-to-provider link comparison and atomic idempotent settlement. No application database migration is run by the agent.
VND integer range 2,000..999,999,999. Provider disabled until configured. Store unique driver/requestId and unique server order code. Atomic transaction locks DriverProfile then top-up and wallet; same lock order as trip settlement. Type 6 ledger deposit uniquely references top-up and idempotency key. Verify amount, currency, provider identity, paid status; never credit from app callbacks or unauthenticated query params. Support retries, concurrent webhook/poll, late paid status and negative starting wallet balances. Pending/failed provider creation remains recoverable with the same order code.

## Implementation plan
1. Official SDK adapter and options; database intent/ledger reference/configuration plus migration.
2. Durable creation and reconciliation service; authenticated endpoints, raw webhook, safe landing, rate limits.
3. App create/resume/open checkout, reconcile on focus/return, error/retry, wallet history type 6 and translations.
4. Focused tests: ownership, amount mismatch, duplicate/concurrent settlement, failed provider recovery, webhook validation, legacy wallet rules. Typecheck/lint app; build/backend tests and migration checks. Document PayOS keys/webhook/public HTTPS setup.

## Structure, commands and boundaries
Use existing `Entities`, `Data/Configurations`, `Services`, `Controllers`, `DTOs`, `tests/YMo.Driver.Tests`; app routes/hooks/services follow current patterns. C# explicit DTOs, EF transactions and parameterized SQL; TypeScript strict response parsing.
Commands: `dotnet build`, `dotnet test tests/YMo.Driver.Tests --filter FullyQualifiedName~DriverTopUp`, `dotnet ef migrations add AddDriverPayOsTopUps`, app `node --experimental-transform-types --test tests/wallet-top-up.test.mjs`, `node_modules/.bin/tsc.cmd --noEmit`, `node_modules/.bin/eslint.cmd src`.
Do not log/commit keys, migrate application DB, send a real payment, deploy or modify Android recovery. Configuration instructions and code are delivered; live merchant verification needs user credentials and public endpoint.
