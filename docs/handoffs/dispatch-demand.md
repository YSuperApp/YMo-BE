# Pickup demand map

## Objective
Show real pickup demand from the last 30 minutes, with extra weight for trips currently searching for a driver. Match the authenticated driver's registered vehicle type. No synthetic demand or emphasis based on driver location.

## API contract
`GET /api/driver/dispatch/demand?latitude=...&longitude=...` requires Driver JWT. Validate finite coordinates, derive H3 resolution from backend configuration, and return at most the 91 cells in a radius-5 disk around the supplied point.
Response: `{generatedAt, windowMinutes:30, h3Resolution, centerCell, cells:[{id, tripCount, waitingCount}]}`. Counts are aggregated by pickup cell; expose no passenger identity, booking IDs or precise customer coordinates. `tripCount` counts non-cancelled bookings created in the window, plus currently searching trips created earlier (e.g. scheduled trips now due). Exclude future-created and not-yet-dispatchable trips. `waitingCount` counts Searching with `SearchUntil > now` and `DispatchAt <= now`.

## Plan and acceptance
1. Add a scoped demand query service, DTOs and authenticated endpoint. Filter by registered vehicle, nearby cells, time and status in PostgreSQL; group counts in SQL. No database migration or additional dependency.
2. Add validated frontend parsing, H3 polygon conversion and a separate 30-second poll while app is active. Scope results to auth session and center cell; clear data on error or expiration (60 seconds). Stop polling when backgrounded, disabled, or without GPS. Do not disrupt offers/dispatch polling.
3. Shade only occupied cells. Score = tripCount + 2 * waitingCount: 1-2 light, 3-5 medium, 6+ dark. All cells at the same score use the same shade. Keep the vehicle marker and existing trip pins. Add a compact legend for 30-minute demand, loading/empty/error states.
4. Test query filters, aggregation, invalid coordinates, H3 validation, stale data and color thresholds. Run backend tests/build, frontend tests, TypeScript and source lint. Review authorization, privacy, bounded query/output and stale response handling.

## Commands and structure
Backend: `dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj --filter FullyQualifiedName~DispatchDemandTests`; `dotnet build --no-restore`. Implement in `Dispatch/` and existing driver controller; use explicit DTO records and existing BusinessException conventions.
Driver: `node --experimental-transform-types tests/demand.test.mjs`; `node_modules/.bin/tsc.cmd --noEmit`; `node_modules/.bin/eslint.cmd src tests/demand.test.mjs`. Use existing authenticated request wrapper, hooks in `src/hooks`, DTOs in `src/types` and utility functions in `src/utils`.

## Deployment and limits
Deploy backend on Render before updating the driver app; .env edits alone do not deploy code. A missing endpoint must show unavailable, not invented demand. Existing tests/docs are gitignored in these repositories. Native map rendering still needs device QA. The first implementation uses existing database indexes; high booking volume may require a reviewed pickup-cell/time index. Only bookings actually present in DispatchTrips contribute.

## Validation
Backend: 6 demand tests passed, including PostgreSQL SQL translation, temporal/vehicle/cell/status filters and coordinate validation. No real PostgreSQL integration run: the local test database port was unavailable. Frontend: 3 demand data tests, 4 polling/lifecycle tests, 4 marker/shading tests and 5 existing dispatch tests passed. TypeScript and source ESLint passed. No changes have been deployed to Render during this task.
