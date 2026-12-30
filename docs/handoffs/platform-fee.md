# Platform fee management

## Behavior
Admin sidebar → Hệ thống → Phí nền tảng (/platform-fee). Only database-backed Super Admin sessions can read/change policy. One global rate for all vehicle/service types, 0..100%, at most two decimals; default is seeded at 25%. UI supports comma/dot decimal input, optional 500-character change note, a 100,000 VND example, and last 20 revisions with actor/time. No per-vehicle pricing or scheduled rates.

## Storage and API
- PlatformFeePolicies: Id bigint identity, RatePercent numeric(5,2), Note varchar(500), nullable CreatedByAdminId restrictive FK, CreatedAt UTC. Each update inserts a new revision; PostgreSQL trigger rejects UPDATE/DELETE of history. Initial system entry has no actor.
- TripFare adds nullable PlatformFeePolicyId restrictive FK; CommissionRate stores the actual rate captured for that booking. Both DispatchBookingService.CreateAsync and CustomerBookingService.CreateAsync call PlatformFeeService.SnapshotAsync inside their existing transactions. Replay branches return the original booking without capturing a new rate.
- Policy saves acquire exclusive advisory transaction lock 772031031; booking snapshots use its shared form. ExpectedVersion prevents lost updates across admin tabs; conflicts return 409 with reload guidance. The policy response is read before committing the same transaction. No process cache.
- GET /api/admin/platform-fee returns current/history. POST takes expectedVersion string, ratePercent decimal and note. Both require AdminDatabaseSession + existing Super Admin policy, admin CORS/client-header cookie protections and no-store. Public clients and service bearer tokens cannot change fees.
- Completion calculates fee from persisted CommissionRate using decimal AwayFromZero rounding to VND, preserving already calculated money. Legacy unversioned fare fallback remains 25% for compatibility; new bookings fail if no policy exists instead of silently taking that fallback. Old explicit per-trip rates are never rewritten.

## Migration and deployment
20261230065113_AddPlatformFeePolicies creates/seeds the policy table, adds TripFare FK and fills only missing legacy CommissionRate where CommissionAmount is also null with the former 25%. Existing monetary amounts and explicit rates remain unchanged. Down removes new schema/history; backfilled legacy rate values are retained.

Migration was tested only in isolated local PostgreSQL databases. It has NOT been applied to the configured external/live database. Review pending migrations, then from YMo-BE:
```
dotnet ef migrations list
dotnet ef database update 20261230065113_AddPlatformFeePolicies
```
Apply migration before deploying the new BE (booking reads require this table), then rebuild/deploy Admin. Earlier pending migrations, including consultation/phone migrations, apply in order. No environment keys or new packages required. No commits or push performed.

## Validation
- BE build succeeds; EF reports no pending model changes.
- 44 focused xUnit tests pass: PlatformFeeTests (7), TripCompletionTests, DispatchServiceTests and CustomerBookingDispatchTests. Includes initial default, precision/bounds, safe per-trip snapshots, replay preservation after fee changes, concurrent changes, append-only DB constraint, real HTTP Super Admin access/stale save rejection, and quote-bound booking regressions.
- Admin typecheck/ESLint and all Node tests pass. Added tests for percentage parsing and API response/version contract validation. Expo production export wrote dist with /platform-fee; CLI remained alive after export and was stopped.
- Browser layout checked at 1440px and 375px using the real components in a synthetic SSR fixture (mocked auth/data/icons/buttons), no horizontal page overflow. Separate HTTP tests cover authenticated behavior; no live database/browser submission was made.

## Files
BE: Entities/PlatformFeePolicy.cs; Data/Configurations/PlatformFeePolicyConfiguration.cs; Services/PlatformFeeService.cs; DTOs/PlatformFeeContracts.cs; Controllers/Admin/AdminPlatformFeeController.cs; migration; booking/settlement integrations.
Admin: src/app/platform-fee.tsx; src/features/platform-fee/platform-fee-workspace.tsx; src/services/admin-platform-fee.ts; dashboard/stack/sidebar definitions; tests/platform-fee.test.mjs.
