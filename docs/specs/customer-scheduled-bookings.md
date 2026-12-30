# Customer scheduled bookings

## Objective and accepted behavior
- CTA reads “Đặt xe”. No pickup time creates an immediate trip. A future time creates a server-persisted scheduled booking and remains actionable with a valid quote.
- Authenticate and explicitly confirm either mode. The accepted signed quote locks the fare; never reuse an expired quote at dispatch time.
- Reuse DispatchTrips.ScheduledPickupAt and PendingDispatch internally; expose `scheduled` to customers. No offers before the exact scheduled time. At that time start the normal matching/search lifetime.
- Preserve the existing one-active-booking-per-customer rule, including a scheduled booking. Retries use the same request ID, route and pickup timestamp. Cancellation and activation share a database row lock.
- Remind at 30 and 10 minutes before pickup. Skip thresholds already passed when created; do not send stale 30-minute messages inside the 10-minute window. Durable notification rows and per-device deliveries survive server restarts. Concurrent workers cannot create duplicate events/trips.
- Show saved scheduled time, cancellation, and reminder inbox after reopening the app. The schedule screen displays the server's active booking.
- Support native Expo push and browser Web Push (service worker). Device permission and provider credentials are required for delivery while closed. Inbox remains available without push permission.
- Retain the existing booking environment/feature gates; enable the schedule worker only with those gates and Dispatch.Enabled.

## Implementation plan
1. Backend contract and scheduling: optional ScheduledPickupAt, validation (future, within 30 days per existing dispatch convention), scheduled response, worker, cancellation, database tests.
2. Durable customer notification/device/delivery records; owner-scoped inbox and registration endpoints; Expo and Web Push transports with retry/expiry and token revocation.
3. Frontend submit/confirmation, scheduled trip decoding/state/card and schedule page. Replace UI-only warning text.
4. Notification inbox, opt-in device registration, native and browser service-worker integration.
5. Focused regression tests, typecheck/lint, backend build/test and migration review. Document configuration and any verification limits.

## Structure and conventions
Backend: existing DTOs/Customers, Services/Customers, Controllers/Customers, Entities, Data/Configurations and Migrations. Use EF transactions, existing owner identities/locks and explicit BusinessException codes.
Frontend: src/features/booking, trips, notifications. Keep platform push modules separate; never persist auth tokens in the service worker.
Tests: backend xUnit/PostgreSQL fixture and frontend Node test runner with deterministic clocks.

## Commands
- dotnet build YMo-BE.csproj --no-restore
- dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj --filter FullyQualifiedName~CustomerSchedule
- node --experimental-strip-types tests/booking-schedule.test.cjs
- npm run typecheck
- npm run lint

## Boundaries
User authorized backend scheduling, notifications and the necessary additive schema/dependency work. Do not apply migrations to a connected database, publish a build, send real push messages, or expose provider keys as part of local implementation/testing.
