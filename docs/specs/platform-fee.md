# Platform fee management

## Scope
Super Admin manages one global percentage, initially 25%, for all services. No per-vehicle overrides or scheduled activation. Changes affect new bookings only; ongoing/scheduled existing trips retain their captured rate. Preserve already calculated fees and existing explicit per-trip rates.

## Storage and contract
PlatformFeePolicies is append-only: Id bigint identity (version), RatePercent numeric(5,2), Note varchar(500), CreatedByAdminId nullable restrictive FK, CreatedAt UTC. Seed the initial 25% policy in migration; seed actor is null. Add nullable PlatformFeePolicyId FK to TripFare and keep its CommissionRate snapshot. Backfill missing legacy rates with 25% without rewriting existing money/rates.
GET /api/admin/platform-fee returns current policy and last 20 versions, actor names. POST adds a revision with ratePercent, note and expectedVersion (string). Require database admin session + Super Admin; validate 0..100 and <=2 decimals; stale versions return 409. Serialize policy changes with an advisory transaction lock. Snapshot reads use the shared equivalent lock inside each existing booking transaction. No runtime cache or silent new-booking fallback when config is missing.

## Plan and acceptance
1. xUnit tests first: initial state, validation, immutable history, stale/concurrent updates, booking snapshot remains stable, HTTP authorization.
2. Implement entity/config/DTO/service/controller and migration; wire both customer quote-bound and dispatch booking creation to capture policy.
3. Admin page /platform-fee: current rate, bounded percentage form, reason, VND preview, history, loading/error/conflict handling. Link under system group; Super Admin only.
4. Verify `dotnet build --no-restore`, focused `dotnet test tests/YMo.Driver.Tests --filter FullyQualifiedName~PlatformFeeTests`, frontend `npm run typecheck`, `npm run lint`, Node tests and web export. Browser-check desktop/mobile. Record handoff.

## Boundaries and style
Use existing EF/PostgreSQL, BusinessException, adminRequest and admin shell. Add no dependencies or secrets. No commits, remote migration or deployment unless requested. Existing generated migrations remain untouched. Example validation: `throw new BusinessException("PLATFORM_FEE_INVALID", "Tỷ lệ phí không hợp lệ.", 400);` Tests use isolated local PostgreSQL and synthetic admin accounts.
