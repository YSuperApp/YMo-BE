# Customer scheduled bookings

## Behavior
- POST `/api/customer/notifications/read-all` uses existing customer authorization and updates all owner-scoped unread notifications, including beyond the 50-item inbox page. Returns 204, preserves prior read timestamps, idempotent, no migration. Covered by PostgreSQL test with 55 owner notices and isolated issuer/subject owners.
- GET `/api/customer/trips/schedules?status=upcoming|cancelled&limit=20&cursor=...` lists owner-only quote-bound scheduled trips. Counts are computed before paging; upcoming sorts by pickup time ascending, cancelled descending. Immediate bookings and completed/unmatched schedules are excluded from these two tabs. No schema change for this endpoint.
- POST `/api/customer/trips` accepts optional `scheduledPickupAt` (UTC/ISO timestamp, future within 30 days). Missing/null preserves immediate booking and its existing request hash format.
- Scheduled trips reuse `PendingDispatch` plus existing `ScheduledPickupAt`; wire status is `scheduled`. Active/detail responses include the selected timestamp. Signed fare is verified and stored once at confirmation, retained when dispatch starts.
- At pickup time, the schedule worker transitions the same trip to `Searching`, advances its version, and starts a fresh search lifetime. No browser timers and no new booking/quote at activation. A row lock serializes activation/cancellation and duplicate workers.
- The existing one-active-trip rule also covers schedules. Identical POST retries remain safe after quote expiry and activation. Schedules remain available through `/trips/active` after restarting/reopening.
- Worker cadence: five seconds. Database outage defers processing; overdue schedules start when the worker recovers. Existing Development/CustomerBookings.Enabled and Dispatch.Enabled gates remain intact.

## Reminders and push
- Durable `CustomerNotification` events: reminder-30, reminder-10, dispatched. Unique (TripId,Kind). Only thresholds that existed when booked are sent; stale 30-minute reminders are skipped inside the 10-minute window.
- Separate push worker prevents provider timeouts delaying dispatch. Per-device deliveries use bounded retries, provider expiry, Expo receipt checking and invalid-device revocation. At-least-once provider delivery can occur after a crash between HTTP success and DB commit; stable notification IDs collapse duplicates where supported.
- Customer notification/device APIs are authenticated and owner scoped. Device transfer deactivates the previous account's subscription. Sending locks device/trip against revocation/cancellation. Browser endpoint allowlist prevents arbitrary outbound requests. No provider token/key/body logging.
- Browser Web Push uses `/customer-push-sw.js` and navigates only to `/schedule`. Native uses SDK-compatible expo-notifications. User opt-in is available in saved schedule and notification inbox; permission failure never discards a booked schedule.

## Deploy/configure
1. Review/apply migration `20261229020313_CustomerScheduledNotifications`. Reviewable SQL: `scripts/customer-scheduled-notifications.sql` (expects previous migration `20261226083314_CustomerSupportRequests`). This implementation did not apply it to the connected application database.
2. Keep the existing booking/dispatch configuration enabled on the server. Scheduling currently inherits the existing DEV-only booking gate; no production enablement policy was changed.
3. Customer push settings: `CustomerPush__Enabled=true`; optional `CustomerPush__ExpoAccessToken` for Expo enhanced push security.
4. For web: configure persistent `CustomerPush__VapidPublicKey`, `CustomerPush__VapidPrivateKey`, `CustomerPush__VapidSubject` (`mailto:` contact or HTTPS URL). Generate a standard VAPID keypair once using the installed WebPush library's `VapidHelper.GenerateVapidKeys()`, store privately, and reuse across restarts. Serve the worker over HTTPS with root scope; leave worker/public assets accessible.
5. For native: set the app's EAS project ID (`extra.eas.projectId` or `EXPO_PUBLIC_EAS_PROJECT_ID`), configure that project's APNs/FCM credentials, and rebuild the app to include expo-notifications. No live provider credentials were created or changed here.

## Verification
- 22 CustomerBookingDispatchTests passed against isolated local PostgreSQL, including reminder timing, restart/concurrent activation, cancellation, ownership, retry/receipt outbox, token transfer and short-notice schedules.
- Frontend Node tests validate scheduling submit/decoding, notification decoding/device logout cleanup, service-worker navigation, date/time selection and existing login/confirmation behavior.
- Eight focused frontend test files passed. Typecheck and ESLint on changed sources/tests passed. Expo production web export passed and includes the customer push service worker. EF reports no pending model changes.
- Browser with synthetic trip data: CTA stays enabled after selecting a time; confirmation displays “Xác nhận đặt lịch”; submitting shows saved schedule and reminder opt-in. No live trip or real push was created during verification.
- Real APNs/FCM/Web Push delivery still requires deployment credentials, permission and a physical/native build or supported HTTPS browser.
