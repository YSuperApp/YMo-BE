# Driver notifications

## Delivered
- Migration `20261224015444_AddDriverNotifications` applied to the configured PostgreSQL database on 2026-12-24.
- `DriverNotification`: account FK, typed title/body, UTC created/read/expiry times, optional trip/ledger/withdrawal FKs, unique idempotency key. `DeletedAt` supports idempotent soft deletion; `PublishedAt` is the durable invalidation queue.
- Owner-scoped, no-store API at `/api/driver/notifications`: paginated GET (`page`, `pageSize` 1..50, `unreadOnly`); GET `/{id}`; GET `/unread-count`; PUT `/{id}/read` with `{isRead}`; PUT `/read-all`; DELETE `/{id}`.
- Admin POST `/api/admin/drivers/{driverId}/notifications`: `{requestId: uuid, type: 5|6, title, body, expiresAt?}`. Request IDs deduplicate per driver; conflicting replay returns 409. Driver credentials cannot send messages.
- Explicit transaction-bound producers: profile/vehicle/document review-state changes in DriverRepository; completed/driver-cancelled assignment in DriverDispatchService; customer cancellation in DispatchBookingService. No historical backfill or fake financial events.
- Existing DriverSessionHub broadcasts `NotificationsChanged` only to `driver:{profileId}`. Background publisher locks batches with SKIP LOCKED, publishes only committed rows, retries transport failures, and marks delivery in the same locking transaction. Read/delete changes requeue rows so other devices reconcile even after send failures. Repeated invalidations are expected.

## Client and operations
- YMo-Driver now uses authenticated APIs, server-side unread filtering, pagination, database read state, badge, loading/error/retry states and reconnect/foreground reconciliation. Dates display in Vietnam timezone.
- Existing `.env` still points at Render. DB migration is live; deploy the updated backend and rebuild/reload the Driver app to activate these endpoints for that URL. No remote application deployment was performed.
- Foreground/in-app realtime only. OS push requires device registration and push credentials separately. Multiple backend replicas require a SignalR backplane; currently use one instance.
- Expired messages remain readable historical records. Trip invitations stay in the existing transient Redis flow. Wallet/withdrawal columns are available, but the current wallet backend has read-only APIs; add transaction-bound notices alongside future financial writes.
- Existing trips history is still a preview; notification details show the complete stored message and do not link into that preview. Profile and wallet notices can open their corresponding live screens.

## Verification
- PostgreSQL schema/no-drift and owner/pagination/read-all/idempotency/rollback tests passed.
- HTTP registration/auth/CRUD and raw SignalR WebSocket delivery tested against an isolated PostgreSQL database.
- Publisher failure/retry, requeue on read, profile transition deduplication and trip completion replay are covered by DriverNotificationTests.
- Broader backend run: 180 tests passed before the final added trip-producer regression. Redis-specific suites were excluded because this feature does not change Redis dispatch.
- Final notification/profile focused run: 13 tests passed, including completed-trip replay. New message expiry accepts timezone offsets and is normalized to UTC/microseconds for PostgreSQL before persistence and replay comparisons.
- Browser: isolated local API on 5189, Expo on 8083; new row appeared without reload, count moved 1→0 on open, 0→1 on mark unread, read-all cleared the unread list. Delete removed the row from both the visible list and DB query (`DeletedAt IS NULL`). No browser console warnings/errors during those flows. Temporary API/Expo processes and the dedicated test PostgreSQL cluster were stopped after verification; the UI test database was removed.

## Commands
`dotnet ef database update` (uses existing environment configuration; do not log secrets).
`dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj --filter FullyQualifiedName~DriverNotificationTests`
See `docs/specs/driver-notifications.md` for contracts and original acceptance criteria.
