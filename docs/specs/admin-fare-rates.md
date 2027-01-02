# Admin distance-based fare management

## Acceptance
- Super admins can open `/fare-rates` from the system navigation, read the actual active database schedule and edit distance bands and whole VND/km prices for motorcycles, 4-seat and 7-seat cars.
- Each vehicle has 1–12 continuous progressive bands, starting at zero and ending without an upper bound. Prices are integers from 1 to 1,000,000 VND/km; finite distances are positive whole meters up to 10,000 km. The existing 2 km minimum remains unchanged.
- Save all three vehicle schedules atomically. Deactivate old rows without rewriting their prices, insert the new schedule and record actor/before/after/note in the existing audit table. A stale revision returns 409 without changes.
- Valid custom database tariffs are used for new quotes. Existing signed quotes/bookings keep their previously agreed amount; malformed/incomplete tariffs remain unavailable.
- UI includes vehicle tabs, add/remove bands, inline validation, a distance-based price preview, save feedback, retry and reload after conflict. Staff without super-admin access cannot read or write the API.

## Contract
`GET /api/admin/fare-rates` returns `{version,status,currency,minimumBillableDistanceMeters,updatedAt,tiers}`. Status is `active`, `missing` or `invalid`; non-active results contain clearly labelled proposed defaults so admins can initialize/repair the schedule. Version fingerprints the actual active rows. Each tier is `{vehicle,fromDistanceMeters,toDistanceMeters,pricePerKm}`; vehicle uses existing `motorcycle`, `car4`, `car7` codes.
`PUT /api/admin/fare-rates` accepts `{expectedVersion,tiers,note}` and returns the saved settings. Validation is 400, missing session 401, forbidden 403, stale version 409. Responses are no-store. Existing admin cookies/client-origin checks apply.

## Plan and boundaries
1. Add focused policy/API/service tests, DTOs and transactional admin service using the existing fare-table advisory lock. Extend tariff resolution to validated custom schedules.
2. Add a typed admin client/model with contract tests, responsive page and navigation. Reuse the admin shell and controls; no dependency or database schema changes.
3. Verify PostgreSQL authorization/concurrency/history/quote behavior, admin typecheck/lint/tests, and browser desktop/mobile flows with synthetic API fixtures.

Commands: `dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj --filter FullyQualifiedName~AdminFareRateTests`; admin `node --experimental-strip-types tests/fare-rates.test.mjs`, `npm run typecheck`, `npm run lint`.
Do not deploy, mutate configured application fares, or change payment/commission rules during implementation. Follow existing C# record DTOs, EF transactions, React hooks and admin typography. Handoff: `docs/handoffs/admin-fare-rates.md`.
