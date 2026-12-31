# System wallet

Approved scope: singleton VND system wallet, online trip-payment storage for future use, and a read-only admin wallet under Finance. No customer online checkout, provider callbacks, refunds API, vouchers, manual balance changes or historical fee backfill in this increment.

Tables: SystemWallet (available balance and separate trip-held balance), TripPayment (provider attempts and funds lifecycle), SystemWalletTransaction (ordered immutable-by-API movements with idempotency and counterpart references). Money is numeric(18,0). Initialize SYSTEM_VND at zero. Foreign keys restrict deletion. Provider transaction/order and accounting event keys prevent duplicates.

Existing trip completion continues posting gross online income, when already confirmed by the existing flow, and deducting the stored platform fee from the driver. Add the counterpart fee credit to the system wallet atomically, with a system-wallet row lock. This increment does not activate online collection/held-money operations; the held balance stays zero until that integration is implemented. No historical fees are recredited. Existing paid trips get SettledAt on successful completion.

GET /api/admin/system-wallet?page=1&pageSize=20&type= returns string monetary values, current balances and paginated ordered ledger entries including trip code. Super Admin only, session auth, no-store. Read wallet and ledger in a repeatable-read transaction. Valid page sizes 20/50, explicit enum filter; invalid query returns 400.

Admin: /system-wallet, label Vi admin (Vietnamese UI), shared desktop/mobile navigation; available balance, trip funds held, recorded fee total, filter, refresh, pagination and empty/error/loading states. No mock values in production.

Plan: (1) tests for fee counterpart/retry/rollback and singleton schema; (2) entities, constraints, zero initialization migration and atomic credit; (3) read API and authorization tests; (4) responsive admin page and client contract tests; (5) focused PostgreSQL tests, admin typecheck/lint, web build/browser checks, handoff.

Verification: dotnet test tests/YMo.Driver.Tests --filter FullyQualifiedName~SystemWallet; dotnet test tests/YMo.Driver.Tests --filter FullyQualifiedName~DriverWalletSettlement; npm run typecheck; npm run lint; node --experimental-transform-types --test --experimental-test-isolation=none tests/*.test.mjs; npm run build:web.
