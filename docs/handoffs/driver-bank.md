# DriverBank: driver read-only bank details

## Approved scope
Create table `DriverBank` with Id, DriverId, BankCode (20), BankName (150), AccountNumber (50), AccountHolderName (150), CreatedAt and UpdatedAt. UUID keys; unique DriverId FK to DriverProfiles; account number is a string. No admin identity columns, admin CRUD, withdrawals, seed bank data or driver editing.

## API and UX
`GET /api/driver/bank` uses the existing Driver JWT policy and driver_id claim; accepts no driver ID in the URL/query/body. Return an explicit DTO with bank fields and timestamps, or 204 when no bank record exists. Set no-store for this personal data. No write endpoints. Repository/service/controller follow existing trip preferences layering, with AsNoTracking and driver ownership filtering.
Driver Settings > Tài khoản ngân hàng opens a protected read-only page with the same left logo/right back header as account information. Show bank name/code, account holder, and account number (preserve leading zeroes, selectable, not editable). Include loading, error/retry and genuine empty states. Explain that support must handle corrections; no fake bank data.

## Ordered tasks
1. Write focused backend tests for ownership, empty result, mapping, GET-only policy and EF model constraints.
2. Add entity, EF configuration, repository, DTO/service/controller, DI and an additive EF migration. Verify generated migration modifies only DriverBank.
3. Add driver request/parser and tests, session-scoped load hook, read-only screen and protected route. Wire settings row; add translations.
4. Run backend/driver checks and database verification. Inspect pending migrations before applying: never apply unrelated pending migrations. No real bank account records are created.

## Commands
Backend: `dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj --filter FullyQualifiedName~DriverBankTests`; `dotnet ef migrations add AddDriverBank`; `dotnet ef migrations script RemoveDispatchOffers AddDriverBank --no-build`; `dotnet ef database update AddDriverBank --no-build` only after migration review and confirming prerequisites.
Driver: `node --experimental-transform-types tests/driver-bank.test.mjs`; `node_modules/.bin/tsc.cmd --noEmit`; `node_modules/.bin/eslint.cmd src tests/driver-bank.test.mjs`.

## Boundaries
Use existing dependencies and conventions. No personal data in logs, environment files or fixtures. Restrict driver deletion while bank data exists. Default timestamps use now(); a future admin update must also set UpdatedAt (no automatic trigger in this increment). Backend migration/deployment and driver update are separate release steps. Existing docs/tests ignore rules remain in place.

## Completed and verified
Migration `20261223035421_AddDriverBank` applied successfully to the configured PostgreSQL database; an authenticated migration listing confirmed no pending migrations. The SQL creates only DriverBank and its unique DriverId index; no bank records were inserted. Six backend tests passed (owner-scoped mapping, 204, driver policy/GET-only, schema, missing claim, additive migration). Four driver tests passed (response validation, GET/204/errors, read-only display, loading/empty/error states); TypeScript and source ESLint passed. No pending model changes after migration generation. Native device QA and deploying the new backend/API to Render remain release steps. A local PostgreSQL test server could not start under the restricted Windows token; the backend checks use model/SQL/controller/service tests, not a live database fixture.
