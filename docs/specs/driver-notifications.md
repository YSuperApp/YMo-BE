# Driver notifications

## Objective and approved scope
Persist the agreed per-account notification schema and replace Driver app preview data with authenticated APIs and realtime updates. The user's request authorizes the schema, migration and implementation. No changes to YMo-User.

## Stack and conventions
.NET 8, EF Core 8/PostgreSQL, existing SignalR DriverSessionHub; Expo 58/React Native and the existing notification layout. Explicit DTOs and owner-scoped queries. Example: `ReadAt is null` means unread; timestamps use UTC.

## Acceptance criteria
- Persist title/body/type, owner, optional related trip/transaction/withdrawal, expiry, idempotency key, read time. Add PublishedAt for durable realtime delivery retries.
- Driver can page/filter all or unread, retrieve detail, mark one/all read, mark unread and delete a notification. Other drivers cannot read or mutate it.
- Admin can send an idempotent system/policy notification. Existing trip lifecycle and profile review operations create notifications in their database transaction.
- Existing hub sends NotificationsChanged after commit; worker retries unsent rows. Read/delete changes invalidate other devices. Client resyncs on reconnect, foreground and periodic reconciliation, guards stale requests/account switches, and displays loading/error/retry/empty states and actual calendar dates.
- Realtime is in-app. OS push when terminated is outside this increment. No fabricated wallet events; transaction links are available for future wallet write operations.

## API
Base /api/driver/notifications: GET ?page=1&pageSize=20&unreadOnly=false; GET /unread-count; GET /{id}; PUT /{id}/read {isRead}; PUT /read-all; DELETE /{id}.
Admin POST /api/admin/drivers/{driverId}/notifications: {requestId,type,title,body,expiresAt?}; only system/policy types.
Lists return items/page/pageSize/totalCount/hasMore/unreadCount. Writes are idempotent. Expired notifications remain historical; expiry is shown and does not alter read state.

## Ordered tasks and verification
1. Schema/DTO/repository/service/controller: test ownership, pagination/read-all, idempotency and constraints against isolated PostgreSQL.
2. Durable publisher and explicit domain producers: test rollback/no-duplicate and published hub invalidation; build backend.
3. API client/store/screen: test parsing, calendar labels and reconciliation; run node tests, tsc and lint.
4. Apply additive migration to configured DB, verify table and no drift; runtime API/realtime validation where local services permit; update docs/handoffs/driver-notifications.md.

## Commands
Backend: dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj; dotnet build; dotnet ef migrations add AddDriverNotifications; dotnet ef database update.
Driver: node --experimental-strip-types --test tests/*.test.mjs; npx tsc --noEmit; npm run lint.

## Boundaries and risks
Preserve existing uncommitted edits; never print secrets or commit generated outputs. No new packages. Notification delivery may repeat after process failure; clients reconcile from the DB. One application instance uses the existing hub; multiple instances need a SignalR backplane. Offset pagination refreshes on invalidation to recover changes. Request failures preserve server truth and offer retry.
