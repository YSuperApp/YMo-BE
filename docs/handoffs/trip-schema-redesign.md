# Normalized trip schema: staged backend compatibility

## User scope
Follow the attached four-table design (DispatchTrips, TripAssignments, TripFare, FareRateTiers), including changing DispatchTrips. User explicitly allowed minimum shared backend updates needed to retain existing customer/driver API contracts. No passenger frontend work, new booking/pricing features, admin rate API or automatic financial settlement in this schema-first stage. Never automatically apply a column-dropping migration to production.

## Decisions
Move persisted driver/session/assignment time into TripAssignments and payment method into TripFare. Use normalized assignments for driver activity and session totals. Preserve numeric values of the existing wire trip-status/payment enums; Arrived is represented on assignments and projected to the old API. Keep ScheduledPickupAt, DispatchAt, SearchUntil and NextAttemptAt on DispatchTrips because the existing durable scheduled-dispatch worker depends on them and Redis-only replacement would lose bookings on restart (explicit exception in the attachment). No legacy DriverId/DriverSessionId/AssignedAt/CompletedAt/Payment columns remain in DispatchTrips after migration.
Historical distances, amounts, commission and acceptance mode cannot be reconstructed: nullable until real data is supplied, never fabricate prices or mark payment Paid. A fare row may carry only PaymentMethod/Pending for unpriced legacy-compatible bookings. No settlement is possible while amounts are unknown. New assignments always capture actual vehicle and mode. Migration preflight must refuse destructive changes if old assignment rows cannot be faithfully migrated. No ignored/declined/expired offers are persisted.

## Plan / acceptance
1. Add entities/configuration/model tests, constraints and migration for four tables; unique trip code, customer/request dedup, active trip/driver uniqueness, completed trip uniqueness, fare PK/FK and sane money/range/timestamp bounds.
2. Update shared queries, driver accept/transition/cancel and session gateway to normalized relations. Minimum booking read/cancel compatibility changes; preserve response shape. Driver cancellation before pickup closes the assignment and searches again without changing fare/trip identity; exclude previous cancelled drivers. Customer cancellation closes current assignment.
3. Generate/review migration with explicit data copy before old-column drops. Do not auto apply this migration to production. Run focused and existing non-infrastructure tests, build/model consistency and local PostgreSQL checks if available.

## Commands
`dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj --filter FullyQualifiedName~TripSchemaTests`
`dotnet ef migrations add NormalizeTripSchema`; inspect SQL from AddDriverWallet to NormalizeTripSchema. No production database update command during this task.

## Boundaries and deferred work
No demo FareRateTiers, subsidy or commission defaults, payment success or wallet credits. No TripEvents/TripPayments/TripOffers/DriverDailyStatistics. Retain driver bank/wallet contracts. Progressive pricing, rate management and settlement require a later implementation; the schema supports them without unapproved financial assumptions. Preserve unrelated work and existing enum values.

## Migration / deployment
`20261223074304_NormalizeTripSchema` locks DispatchTrips and snapshots old values in a transaction-local temporary table, moves payment methods into TripFare, copies accepted driver/session history, converts persisted Arrived to Assigned plus an Arrived assignment, and preserves trip IDs/request deduplication. It aborts without dropping data if an assigned legacy row has no acceptance/session data, or a finished/cancelled assignment lacks its actual end timestamp. Review/backfill these timestamps from authoritative records before deployment; never use migration time as an invented cancellation time. New UpdatedAt is a migration audit timestamp, not an inferred business event.

The four durable scheduling columns remain. Customer identity lengths remain 256 to avoid truncating existing data. Nullable historical mileage, financial amounts, vehicle and acceptance mode are intentional. Migration does not infer paid/settled status. Down migration only permits an empty trip/rate domain; populated history requires a reviewed backup/restore plan. Apply schema and compatible backend together during a controlled deployment; the old backend cannot use the dropped columns.

Fare tiers have a deferred PostgreSQL constraint trigger enforcing continuous active chains per vehicle, starting at zero and ending at infinity. Write statements serialize with an advisory transaction lock; future admin bulk edits must use one ReadCommitted transaction. An entirely unconfigured vehicle type is allowed. No sample rates are inserted.

## Verification
Local PostgreSQL on 127.0.0.1:55432 only, with randomly created/dropped `ymo_driver_test_*` databases. Covered fresh migration, legacy Arrived/Completed data preservation, refusal of incomplete cancellation history, populated rollback protection, empty-domain downgrade/upgrade, idempotent migration SQL, unique active/completed assignments, rate gaps/overlaps/bulk edits, driver cancellation/reassignment and customer cancellation. Existing dispatch, driver/session, bank and wallet tests included in the non-Redis suite. Redis integration tests excluded; cache implementation unchanged. EF model/snapshot consistency checked; review SQL generated at `.local/NormalizeTripSchema.review.sql`. No production migration performed; deployment is separate from this source change.
