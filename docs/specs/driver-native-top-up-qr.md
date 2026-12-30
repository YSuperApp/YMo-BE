# Native driver top-up QR

## Goal
Amount → Tiếp tục → authenticated in-app QR payment page. No hosted checkout, browser or WebView; no provider branding in user-facing copy. Render the exact signed gateway `qrCode` transfer payload locally. Backend still alone verifies full payment and credits the wallet atomically.

## Contract and persistence

Revision: user prefers cancellation on leaving the QR route rather than durable QR storage. Remove QrCode via a follow-up migration; retain the original 8 intent fields and audit records. QR exists only in the create response and owner-scoped app memory. Status refresh preserves the in-memory QR for the same Pending intent and clears it for terminal state. Reload cannot regenerate missing QR: show status/cancel controls.

Add authenticated POST `/api/driver/wallet/top-ups/{id}/cancel`: verify ownership, read signed provider status first, settle Paid instead of cancelling, refuse partial-transfer cancellation, then cancel the provider order and re-read signed state. Only confirmed Cancelled/Expired or Paid is a terminal success. Never mark locally cancelled on timeout/network failure. Late Paid callbacks still settle exactly once.

Navigation blur/unmount of the QR route requests cancellation; app backgrounding to open a bank app does not. Defer cleanup one microtask to ignore StrictMode teardown/re-setup. Clear QR on cancellation start, show busy/errors/retry in the amount page, reject stale status responses and do not reuse a terminal attempt key. Abrupt app termination/offline cannot guarantee immediate delivery; provider expiry and subsequent owned status/cancel requests remain authoritative.
Keep optional `qrCode` in create responses and transient app state only. Retain `checkoutUrl` for backwards contract compatibility but new app never uses it. Database has only the 8 original intent fields. Status-only reads do not return QR; reloads show status/cancel controls. Never invent a replacement QR or redirect to a website.

Capture QR only from SDK-verified create response; match its order, amount and provider link against a separate signed status lookup. Client retains QR only for the same Pending intent; cancellation start and terminal states clear it. Never derive settlement from scans, app flags or countdowns.

## Plan and success criteria
1. SDK adapter carries exact transient QR, optional DTO field, provider cancel and signed reconciliation. Follow-up migration removes the QR column. Tests cover cancellation, payment/cancel races, partial transfers, retry failures and 8-column schema.
2. App shared provider owns existing owner-scoped payment hook; creation navigates to `/wallet-top-up-qr` with only intent ID. QR page restores through owned API, polls while focused/foreground, shows loading/retry, pending QR, paid/cancelled/expired states. Back and logout must not expose another driver's payment.
3. Local pure-JS QR encoder + existing expo-image render SVG with a 4-module quiet zone. No network image generator or checkout URL encoding. Amount/QR validation and independent decoding tests. Use existing tokens, Vietnamese/English strings and accessible touch controls.
4. Run backend build/targeted PostgreSQL settlement and QR adapter tests; app TypeScript/ESLint and focused/full Node tests. Update handoffs. No live payment, app DB migration, deployment, native Android recovery or commit.

## Structure and commands
Existing backend Entities/DTOs/Services/Data/Configurations/Migrations; app route, components, services and stores. C# records/EF transactions; TS strict response parsing and localized components. `dotnet test tests/YMo.Driver.Tests --filter FullyQualifiedName~DriverTopUp`, `dotnet ef migrations add RemoveDriverTopUpQrPayload`, app `node --experimental-transform-types --test tests/*.test.mjs`, `node_modules/.bin/tsc.cmd --noEmit`, `node_modules/.bin/eslint.cmd src`.
