# Driver office registration

## Driver phone number (2026-12-30)

- Added optional DriverProfiles.PhoneNumber (varchar(16)) via migration 20261230021007_AddDriverPhoneNumber. Existing rows remain null; no backfill or unique constraint. Apply this migration to the target database before deploying the changed backend. No live database migration has been applied by the agent.
- DriverProfileInput/AdminDriverUpdateInput accept phoneNumber (up to 32 formatted characters); office registration, management updates and Driver profile APIs normalize spaces/parentheses/dots/hyphens and validate 7–15 digits with optional leading +. Phone numbers remain text, preserving leading zeroes. Missing/null input preserves existing phone for older clients; explicit empty string clears it.
- DriverProfileResponse/onboarding now include optional phoneNumber. Admin creation/profile edit forms show a phone input; management header and personal details display the persisted value instead of static missing-info text. No login identifier or phone verification behavior was added.
- Regression coverage: office save/read/invalid-input rollback/legacy input, management edit, Driver profile update/read, phone format validation and frontend form round trip.

## Contract upload workflow revision (2026-12-30)

- Registration no longer offers template insertion, content editing, organization drafting fields or printing. Keep contract number/signing date, signed-file upload and signed-original confirmation.
- Removed the UI and backend activation requirement for drafted ContractData.Content. Other document/signature/version/private-file checks remain. Existing optional content is preserved for compatibility.
- Tabs now end with Bank (index 3), then Contract (index 4); activation confirmation remains with Contract. Regression tests cover activation with a signed file and null content, and disabled UI states for missing file/confirmation or an in-progress save.

## Management detail page

- New `AdminDriverDetailsService` and explicit DTOs expose summary, bounded activity/notes and existing completed/cancelled trip history. Routes: `GET /drivers/{id}/summary`, `GET /drivers/{id}/activity?page=1&pageSize=10&notesOnly=true|false`, `GET /drivers/{id}/trips`; all under `/api/admin` with DB session + `drivers.view`.
- Summary uses actual accepted trip assignments, completed/cancelled completion rate, closed session seconds plus elapsed open session time, rating aggregate, wallet balances and first activation audit. No ratings/ended trips means null averages/rates. Bank data is restricted to name and last four account digits.
- `PUT /drivers/{id}/record` requires view + `drivers.review`, locks the driver row, preserves account state, checks DOB/gender/name/area and requires identity fields to match the saved identity document. Draft profiles stay in intake. Saves a profile-update audit atomically.
- `POST /drivers/{id}/notes` requires view + `drivers.review`, appends trimmed 1–2,000 character internal text to `AdminAuditLogs` (`Action=driver.note.add`, `EntityType=DriverProfile`, driver GUID in EntityId, content in Description, actor/time fields). Notes are append-only, not exposed by driver-app routes; history projection excludes raw audit JSON except numeric review status.
- Repository now stages admin review audits inside the same row-lock transaction as document/vehicle/account review. Controller passes the authenticated actor; existing legacy service tokens keep their prior behavior without inventing an admin identity.
- No new table/migration/package or live DB change. Verified 32 office/profile/trip-history/admin-auth tests plus an expanded HTTP pass for successful manager note/profile writes, draft update rejection, and read-only denials. Fixtures prove real aggregate counts/hours/wallet/ratings, masked bank digits, identity protection, scoped notes and persisted review history.

## Management table API metadata

- `GET /api/admin/drivers` accepts optional exact `operatingArea` (trimmed, <=255 chars) and existing 1–50 page size. Management still restricts statuses to Active/Suspended/Locked; incomplete office profiles remain in the draft endpoint.
- List DTO additionally returns private `avatarUrl`, nullable `seatCount`, nullable `joinedAt` from the earliest office-activation audit. Activation dates for the current page are resolved in one bulk query. Unknown historical dates are null; no invented phone field or date fallback.
- New `GET /api/admin/drivers/operating-areas` returns at most 200 sorted distinct operating areas for managed driver states. Requires the same DB-backed admin session and `drivers.view`; registration-only employees are denied.
- DTO additions preserve existing clients. No schema/migration, new package or live database update. Nine targeted office/PostgreSQL/HTTP tests verify metadata, exact area filtering, page size and permission boundaries alongside existing creation/activation rules.

## Account states revision

- Management lists only Active=3 (Đang hoạt động), Suspended=5 (Đình chỉ), Locked=6 (Bị khóa). Intake shows all incomplete office registrations as Bản nháp; saving one normalizes its legacy onboarding status to Draft. Existing enum values 0–5 stay compatible.
- Apply `20261229090100_AddLockedDriverStatus` or `scripts/driver-account-status.sql` after the previous office-registration migration before using lock actions. No live migration was applied. Downgrade requires resolving Locked profiles first, because the old constraint cannot represent status 6.
- Locking fences sessions through existing suspension logic, blocks login after password verification and prevents document/vehicle reviewers from clearing the account lock. Suspension still permits account login; eligibility prevents driving. A driver with an ongoing trip remains in the existing Closing session flow.
- Verified 14 PostgreSQL/HTTP/profile tests, including distinct lock/suspension filters, lock/unlock login, review-permission isolation, ongoing-trip session fencing, draft separation and existing office activation/profile tests.

- New `AdminDriversController`, office service/mapper and explicit DTOs reuse driver accounts, profiles, vehicle, JSONB papers/contract, wallet and preferences. Existing eligibility policy stays authoritative. Prepared contract text is `ContractData.Content`.
- Management permission `drivers.view` and creation permission `drivers.office.register` are independent. Office creation does not issue driver tokens, start sessions or set online. Standard face/session checks remain.
- Draft queue and create/save/upload/activation are registration-only; general list/record are management-only. Files require a DB admin session and owned private keys; creator-only users cannot read non-office files. Existing review endpoints retain their separate document/vehicle/driver permissions.
- Activation validates originals/signed-contract confirmation, complete valid papers, actual stored file existence and contract content. Approval plus Active and actor audit are atomic. Repeat activation does not duplicate its audit. Active records are read-only in registration.
- Apply migration `20261229090000_AddDriverOfficeRegistrationPermission` before permission grants or a fresh admin seed. Reviewed idempotent SQL: `scripts/admin-driver-office-registration.sql`. Existing employee roles are not automatically changed. Downgrade requires removing this permission from roles first. No live migration was run.
- Verified 16 targeted PostgreSQL/HTTP tests covering office creation, draft rollback, cars/inspection, real driver login, file ownership/upload/read, independent staff permissions, CORS, legacy-token rejection and existing admin auth/overview. Fixture DBs were created/migrated/dropped locally.
- Test command: `dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj --filter "FullyQualifiedName~AdminDriverOffice|FullyQualifiedName~AdminAuth|FullyQualifiedName~AdminOverview"`.
- Contract template is editable with blank business terms; staff must complete company details/terms before printing/signing and upload the signed copy. No company identity or commercial terms were invented.
# Draft registration table support

`GET /api/admin/drivers/office-drafts` now accepts `pageSize` (default 20, 1–50) and exact `operatingArea` alongside existing search/page. Added `GET /api/admin/drivers/office-drafts/operating-areas`, bounded to 200 distinct areas from incomplete office-created profiles, requiring `drivers.office.register`; management areas remains `drivers.view`. List DTO adds optional `UpdatedAt`, populated in one bulk audit query for draft pages using latest office create/save record; no schema changes or fabricated timestamps. Scoped office service/HTTP tests: 12 passed, including page-size validation, filtering, timestamp and endpoint permission separation.
