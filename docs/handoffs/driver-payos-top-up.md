# Driver PayOS wallet top-ups

## Payment details revision (2026-12-26)
- Add optional transient `paymentDetails` to `DriverTopUpResponse`/`PayOsPayment`: `bankBin`, `accountNumber`, `accountName`, `description`, `expiresAt`. Recipient fields are copied from the SDK-verified creation response for the same separately verified order/amount/link. Expiry is the exact Unix-second deadline sent in the create request, returned as ISO-8601 in the API.
- Service returns details only for Pending intents; ordinary status reads, ambiguous create recovery and terminal states do not fabricate details. App preserves the fields in the same owner/intent memory as QR and clears them on cancellation/terminal status. No persistence/schema changes or settlement changes.
- Restart/redeploy the backend, reload the driver app and create a new top-up for full details/countdown. A previously created intent without transient details remains checkable/settleable.
- Validation: 27 focused backend top-up tests pass on fixture-created local PostgreSQL databases; 24 driver tests, TypeScript and ESLint pass. No application database mutation, live merchant call, transfer or deployment performed. Physical-device verification remains pending.

## Native QR revision
- User requires an in-app QR page, with no browser or provider branding. Create responses now retain the exact SDK-verified `qrCode`, tied to the separate signed status lookup's order/amount/link. The app renders it locally and only uses IDs in navigation.
- Final user preference removes durable QR storage: follow-up migration `20261225095919_RemoveDriverTopUpQrPayload` drops the temporary QR column added by `20261225094413_AddDriverTopUpQrPayload`. Final table has 8 fields. PaymentLinkId and CheckoutUrl remain removed. Only create responses and owner-scoped app memory carry QR; status reads have null QR. Existing settlement/idempotency rules are unchanged.
- POST `/api/driver/wallet/top-ups/{id}/cancel` validates ownership and signed provider state, settles Paid orders, refuses partial-transfer cancellation, invokes provider cancellation and verifies its outcome. Failed/ambiguous cancellation remains Pending and retryable. Paid confirmation during cancellation still credits once; late paid webhooks are not ignored.
- Navigation blur/unmount triggers cancellation without a popup. StrictMode teardown/re-focus is ignored. Backgrounding to a banking app does not cancel. Cancellation clears QR memory and invalidates stale polls; app shows errors/retry until server confirms a terminal state. Abrupt termination/offline cannot guarantee immediate upstream cancellation; provider expiry and explicit status/cancel retries remain necessary.
- Historical intents and ambiguous network failures that never returned a verified QR can have null QR. They remain checkable/settleable. App shows unavailable instructions instead of a fabricated QR, opening a website or silently creating another payable order.
- Current Driver flow is Thu nhập → Nạp tiền → Tiếp tục → native QR page. Apply pending backend migrations before testing. No actual merchant transfer or phone scan has been performed by the agent.

## Behavior
- Official `payOS` SDK 2.1.1. Backend-only credentials; fixed merchant API origin, no redirects or HTTP request logging. Raw webhook verification uses the SDK. One SDK client per gateway instance supports repeated calls and POST recovery.
- POST `/api/driver/wallet/top-ups` accepts `{requestId, amount}` (UUID, whole VND 2,000..999,999,999). Same driver/requestId reuses a durable intent and server sequence order code; different amount conflicts. Failed or ambiguous creation recovers using the same order code.
- GET `/api/driver/wallet/top-ups/{id}` and `/latest` reconcile with PayOS, scoped to authenticated driver. Only full payment matching stored order, amount and provider link credits wallets. Browser return/cancel parameters never confirm payment.
- Anonymous POST `/api/payments/payos/webhook` verifies raw body (max 32 KiB), matches known intent and verifies provider state. Unknown signed registration samples acknowledge without credit. Invalid or mismatched known payments do not acknowledge success.
- DriverProfile → intent → wallet lock order matches trip settlement. Deposit, type-6 ledger entry, paid timestamp and wallet notification commit atomically. Unique top-up reference/idempotency key prevent webhook/poll duplicates. Negative available balances are supported; held balance stays unchanged. Deposits are excluded from trip income.
- Migration `20261225085133_AddDriverPayOsTopUps`: intent, sequence, nullable ledger FK, type-6/reference constraints. Downgrade refuses while any top-up intent exists, preserving audit history.
- Schema revision requested by user: migration `20261225091203_RemoveDriverTopUpProviderLinks` drops `PaymentLinkId`, its unique index and `CheckoutUrl`. Keep the first migration unchanged for compatibility with already-migrated databases. The agent has not applied either migration to the application database.
- Final `DriverWalletTopUp` has 8 fields: `Id`, `DriverId`, `RequestId`, `OrderCode`, `Amount`, `Status`, `CreatedAt`, `PaidAt`. QR is not persisted; app merges status-only responses with its same-intent Pending QR memory. Provider link ID and checkout URL exist only in transient responses. Paid reads need no provider request. The API retains `checkoutUrl` for old-client compatibility, but the new app never opens it. Webhooks compare their link ID with the signed current lookup.
- App shows native QR using pure-JS qrcode and existing expo-image. Shared owner-scoped state restores owned intents, checks on foreground/focus and polls pending payments every 10 seconds while active. Duplicate taps/retries retain requestId; switching accounts aborts old requests. History supports incoming type 6 and negative available balances.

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
5. Gateway creation still requires return/cancel URLs under `/api/payments/payos/return` and `/cancel`. Legacy landing offers `ymodriver://wallet-top-up-qr?topUpId=...`; it only triggers owned server checks. Current app directly renders QR and does not use hosted checkout.
6. Restart/redeploy the configured backend. In Driver, open Thu nhập → Nạp tiền → amount → Tiếp tục → native QR. Scan using a banking app; on the same phone, screenshot and select the image in the bank app.
7. Verify a small payment with your merchant: exactly one type-6 ledger entry and notification, correct balance increment, unchanged held balance. Duplicate webhook/poll must not credit twice. The agent has not made a live payment.

## Operations and limits
- Links expire after 30 minutes. Cancellation/expiry come from provider status; closing the browser is not cancellation. Late paid confirmation remains eligible for settlement.
- Webhook is primary background confirmation. Authenticated GET recovers missed/delayed callbacks while the app is used. There is no periodic server reconciliation worker in this version; investigate pending intents if webhook delivery failed and the driver has not reopened the app.
- App restores the latest intent after restart. Older intents can still settle by webhook or ownership-scoped GET. Individual partial transfers never credit until the signed provider lookup confirms the whole stored order is paid; excess payment credits only the requested amount. Identity or stored-order amount mismatches require investigation; never credit from browser success parameters.
- The gateway supplies the exact QR transfer payload; app renders that payload locally with a quiet zone, without inventing bank details or generating a QR for the checkout website. No changes to withdrawals, promotions or trip-payment processing.
- Merchant secrets, public webhook registration, application migration, physical phone checkout and deployment remain environment setup steps. Android recovery was not touched.

References: [official SDK](https://www.nuget.org/packages/payOS/2.1.1), [API](https://payos.vn/docs/api/), [webhooks](https://payos.vn/docs/du-lieu-tra-ve/webhook/).

## Validation
- Backend suite: 348 passed, 0 failed; Redis and CustomerDispatchFlow suites excluded without isolated Redis. Includes final 8-column schema, transient QR, owned/idempotent cancellation, paid-before/during-cancel races, partial-transfer refusal, failed/unconfirmed cancel retries, SDK signatures and settlement concurrency. All writes were to fixture-created test databases on port 55432.
- Driver suite: 197 passed, 0 failed. TypeScript and ESLint pass. Independent QR decoding checks SVG payload/quiet zone. Screen/lifecycle tests cover exit cancellation, StrictMode re-focus, no bank-app background cancellation, stale-poll rejection, retry and late creation cancellation. Metro Android export passes; no new native modules are needed.
- EF reports no pending model changes. No application DB migration, credentials upload, live merchant request, real transfer, native rebuild, commit or deployment was performed.
