# Driver PayOS wallet top-ups

## Behavior
- Official `payOS` SDK 2.1.1. Backend-only credentials; fixed merchant API origin, no redirects or HTTP request logging. Raw webhook verification uses the SDK. One SDK client per gateway instance supports repeated calls and POST recovery.
- POST `/api/driver/wallet/top-ups` accepts `{requestId, amount}` (UUID, whole VND 2,000..999,999,999). Same driver/requestId reuses a durable intent and server sequence order code; different amount conflicts. Failed or ambiguous creation recovers using the same order code.
- GET `/api/driver/wallet/top-ups/{id}` and `/latest` reconcile with PayOS, scoped to authenticated driver. Only full payment matching stored order, amount and provider link credits wallets. Browser return/cancel parameters never confirm payment.
- Anonymous POST `/api/payments/payos/webhook` verifies raw body (max 32 KiB), matches known intent and verifies provider state. Unknown signed registration samples acknowledge without credit. Invalid or mismatched known payments do not acknowledge success.
- DriverProfile → intent → wallet lock order matches trip settlement. Deposit, type-6 ledger entry, paid timestamp and wallet notification commit atomically. Unique top-up reference/idempotency key prevent webhook/poll duplicates. Negative available balances are supported; held balance stays unchanged. Deposits are excluded from trip income.
- Migration `20261225085133_AddDriverPayOsTopUps`: intent, sequence, nullable ledger FK, type-6/reference constraints. Downgrade refuses while any top-up intent exists, preserving audit history.
- Schema revision requested by user: migration `20261225091203_RemoveDriverTopUpProviderLinks` drops `PaymentLinkId`, its unique index and `CheckoutUrl`. Keep the first migration unchanged for compatibility with already-migrated databases. The agent has not applied either migration to the application database.
- `DriverWalletTopUp` now persists only 8 fields: `Id`, `DriverId`, `RequestId`, `OrderCode`, `Amount`, `Status`, `CreatedAt`, `PaidAt`. Provider link ID and checkout URL exist only in gateway responses. Pending status reads resolve by order code, recovering interrupted creation with the same code when needed. The response contract still includes transient `checkoutUrl`; paid reads need no provider request and return a null URL. Webhooks compare their link ID with the signed current PayOS lookup rather than a stored column.
- App opens hosted PayOS checkout using existing browser dependency. Restores latest payment, checks on foreground/focus and polls pending payments every 10 seconds while active. Duplicate taps/retries retain requestId; switching accounts aborts old requests. History supports incoming type 6 and negative available balances.

## Configuration
Put these in backend `.env` / deployment secrets. Never put merchant keys in `EXPO_PUBLIC_` variables:

```dotenv
PayOs__Enabled=true
PayOs__ClientId=<client-id-from-payment-channel>
PayOs__ApiKey=<api-key-from-payment-channel>
PayOs__ChecksumKey=<checksum-key-from-payment-channel>
PayOs__PublicBaseUrl=https://your-public-api.example
```

`PublicBaseUrl` is the public HTTPS backend origin (or existing reverse-proxy base path), without an API suffix, query or fragment. Docker Compose forwards these variables. Disabled by default; enabled configuration validates at startup.

1. Create/select the PayOS payment channel and linked bank account at [my.payos.vn](https://my.payos.vn/). Set its three keys in backend secrets.
2. Apply pending migrations through the project's migration process before starting the new API. Local command after configuring the intended database: `dotnet ef database update`. This also removes the two cached provider-link columns if the first PayOS migration was already applied. Existing intent IDs, order codes, amounts, statuses and wallet records are preserved. The removed cache values are intentionally discarded; rolling back only restores empty nullable columns. The agent has not applied migrations to the application database.
3. Expose the backend via public HTTPS. For development, point an HTTPS tunnel to this API and set `PayOs__PublicBaseUrl` to the tunnel URL. The Android API URL must reach the same backend/database.
4. In PayOS payment-channel settings, register `https://your-public-api.example/api/payments/payos/webhook`. The signed sample should receive HTTP 200.
5. Backend generates return/cancel URLs under `/api/payments/payos/return` and `/cancel`. The landing offers `ymodriver://wallet-top-up?topUpId=...` using the existing app scheme; closing checkout or following this link only triggers server checks.
6. Restart/redeploy the configured backend. In Driver, open Thu nhập → Nạp tiền → amount → Xem lại → Thanh toán qua PayOS.
7. Verify a small payment with your merchant: exactly one type-6 ledger entry and notification, correct balance increment, unchanged held balance. Duplicate webhook/poll must not credit twice. The agent has not made a live payment.

## Operations and limits
- Links expire after 30 minutes. Cancellation/expiry come from provider status; closing the browser is not cancellation. Late paid confirmation remains eligible for settlement.
- Webhook is primary background confirmation. Authenticated GET recovers missed/delayed callbacks while the app is used. There is no periodic server reconciliation worker in this version; investigate pending intents if webhook delivery failed and the driver has not reopened the app.
- App restores the latest intent after restart. Older intents can still settle by webhook or ownership-scoped GET. Individual partial transfers never credit until the signed provider lookup confirms the whole stored order is paid; excess payment credits only the requested amount. Identity or stored-order amount mismatches require investigation; never credit from browser success parameters.
- Hosted PayOS displays the QR; the app does not invent bank details or a local QR. No changes to withdrawals, promotions or trip-payment processing.
- Merchant secrets, public webhook registration, application migration, physical phone checkout and deployment remain environment setup steps. Android recovery was not touched.

References: [official SDK](https://www.nuget.org/packages/payOS/2.1.1), [API](https://payos.vn/docs/api/), [webhooks](https://payos.vn/docs/du-lieu-tra-ve/webhook/).

## Validation
- Schema-removal revision: 71 focused wallet/top-up/database tests passed, plus a populated legacy-schema upgrade test passed (72 total). The upgraded table has exactly 8 columns and preserves existing intent IDs, order codes, amounts and statuses. Build succeeds; EF reports no model drift. Only isolated test databases were migrated.
- Backend suite: 334 passed, 0 failed; Redis and CustomerDispatchFlow suites excluded without an isolated Redis environment. Includes real PostgreSQL migrations, settlement concurrency, SDK raw signature checks, interrupted POST recovery and individual partial transfers. All database writes were to fixture-created test databases on port 55432.
- Driver suite: 185 passed, 0 failed. TypeScript and ESLint pass. Coverage includes strict checkout URLs, empty latest-payment HTTP 204, wallet debt/type 6, duplicate taps, retained retry keys and account switching.
- EF reports no pending model changes. No application DB migration, credentials upload, live merchant request, real transfer, native rebuild, commit or deployment was performed.
