# Driver consultation handoff

## Delivered flow
- Landing /doi-tac-tai-xe submits name, mobile, area and vehicle to anonymous POST /api/public/driver-consultations. No consent checkbox/fields, account or driver profile creation.
- DriverConsultationRequests stores the request UUID, normalized Vietnamese mobile, area/vehicle, New/InProgress/Completed status, responsible admin FK, note (2,000 characters), UTC timestamps. No history table or bank/driver linkage.
- Admin /consultation lists/searches/filters/paginates requests, refreshes every 20 seconds, shows status totals for the current search, and supports claim, save note and complete. Desktop table and mobile cards. Calls happen outside the application.
- Database admin session + consultations.manage required. Super Admin bypass follows existing policies. Support staff land directly on /consultation; sidebar permission checks include the new module.

## Concurrency and boundaries
Client UUID is an idempotency token: same normalized payload returns the existing receipt; changed payload with the same token returns 409. Landing preserves input/token on failure and blocks duplicate pending submissions. Public endpoint has no GET or personal-data lookup, returns ID/time only, accepts JSON up to 4KB and limits submissions to five per IP per minute.
Claim uses an atomic conditional UPDATE; one winner for concurrent staff. Only the owner may write notes/complete; a completed request accepts an identical completion retry but rejects further changes. No reassignment or reopening UI in this scope. Request state/input/time checks and restrictive admin FK are enforced by PostgreSQL.

## Deployment
Migration: 20261230035309_AddDriverConsultationRequests. Extends the role-permission SQL allowlist and grants consultations.manage to existing SUPPORT_MANAGER/SUPPORT_STAFF roles in the SUPPORT department; future seeds use the same defaults. DRIVER_MANAGER keeps its driver permissions only.

From YMo-BE, review pending migrations then apply on the intended database:
```
dotnet ef migrations list
dotnet ef database update 20261230035309_AddDriverConsultationRequests
```
This task generated the migration and applied it only to isolated local test databases; the configured external/live database has not been migrated. Earlier pending migrations, including AddDriverPhoneNumber, must be applied in sequence.
Set Landing EXPO_PUBLIC_API_URL to the backend base URL before web export; it is already configured locally (value not recorded here). Allow the actual landing origin through Cors:AllowedOrigins, and admin origin through AdminAuth:AllowedOrigins. Restart BE and rebuild/deploy both frontends after migration. No new dependencies or secrets.

## Verification
- BE: build succeeds; `dotnet ef migrations has-pending-model-changes --no-build` reports none. Ten focused xUnit tests pass (seven consultation tests plus admin auth/model tests), covering persistence, normalization, validation, safe retries, pagination/search/status, owner checks, simultaneous claims, existing-role migration up/down, real HTTP/CORS/rate limiting and care/driver/service-token access.
- A broader earlier admin run also exposed an existing AdminStaffDatabaseTests scenario using the current DriverProfile model against a pre-phone migration, failing on missing DriverProfiles.PhoneNumber. It is outside this feature; full backend suite is not claimed green.
- Landing: TypeScript/ESLint and all 12 Node tests pass. Added fetch-error/receipt validation and component behavior tests for pending duplicate clicks, retained input/retry ID and successful reset.
- Admin: TypeScript/ESLint and all Node tests pass, including care landing route/sidebar and service contracts.
- Both Expo production web exports completed and wrote dist (CLI stayed running afterwards and was stopped).
- Chrome: real landing export at /doi-tac-tai-xe has the new form/no checkbox and no console errors; no page overflow at 1440/375px. Admin layout inspected at both widths using the real components with a synthetic SSR fixture (mocked session/data/icons/buttons), not an authenticated browser E2E against live data. HTTP integration is tested separately.

## Main files
BE: Services/DriverConsultationService.cs; DTOs/DriverConsultationContracts.cs; Entities/DriverConsultationRequest.cs; Data/Configurations/DriverConsultationRequestConfiguration.cs; Controllers/Public/DriverConsultationsController.cs; Controllers/Admin/AdminDriverConsultationsController.cs.
Landing: src/components/driver-registration-form.tsx; src/services/driver-consultation.ts.
Admin: src/app/consultation.tsx; src/features/consultations/consultation-workspace.tsx; src/services/admin-consultations.ts; src/hooks/use-admin-consultations.ts.
