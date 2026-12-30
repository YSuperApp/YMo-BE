# Admin driver management and office registration

## Current contract workflow (2026-12-30)

This revision replaces the drafting/printing steps below: Admin enters contract number/signing date and uploads the signed contract PDF/image. Remove template insertion, content editing, organization drafting fields and printing from registration. ContractData.Content remains optional for compatibility; activation requires accepted current-version contract, signing date, stored signed file and originals confirmation, without requiring drafted content. Current tab order: personal profile, vehicle, papers, bank, contract.

## Accepted workflow

Account status revision: incomplete office registrations are shown as drafts in intake; management lists only Active (3), Suspended (5, label Đình chỉ) and new Locked (6, label Bị khóa). Preserve numeric legacy onboarding statuses for existing clients but do not expose them as account states. Locked accounts cannot log in or start driving; suspension still permits login for account access but stops driving. Account review keeps existing permissions, eligibility and session fencing. Implement/test BE status+constraint/list rules, then Admin filter/badges/actions. Migrate only isolated test databases; no automatic live migration or commit.
Staff register drivers arriving at an office: create login/account and draft profile, enter personal/vehicle papers, prepare an editable contract for printing, attach the signed copy, confirm checked originals and activate immediately. Reuse the driver app's account, wallet, preferences, documents and eligibility rules. Activation leaves the driver offline and does not create an app session or bypass face verification.

## API and permissions
- Separate management and registration modules. Database-backed admin sessions only; `drivers.view` for management list/record, independent `drivers.office.register` for creation, office draft queue/edits/uploads and confirmation. A registration-only employee does not need management permission and cannot access non-office records. SuperAdmin satisfies permissions; employee grants remain explicit.
- GET `/api/admin/drivers`: bounded search/status/vehicle-type filters and paging, summary DTOs only.
- GET `/api/admin/drivers/{id}/record`: management read-only record. GET `/api/admin/drivers/office-drafts`: only office drafts/requires-update/rejected profiles to resume registration.
- GET `/api/admin/drivers/{id}/office`: account email, existing onboarding DTO, current contract version and eligibility issues; no hashes, passwords or bearer tokens.
- POST `/api/admin/drivers`: normalized email, existing password policy, full name; create draft + wallet/preferences + audit in one transaction.
- PUT `/{id}/office`: save draft personal/vehicle/document fields and contract content. Only drafts/requires-update/rejected profiles without an open session; reviewed data is never silently overwritten on active profiles.
- POST `/{id}/office/activate`: explicit original-document/signed-paper confirmation, actual private-file checks, existing submission and activation validation, approve documents and vehicle and set Active atomically. Record actor/status action, no secret/ID-card bodies in audit. Repeated activation is idempotent for this workflow.
- Admin multipart upload/private streaming uses existing validated storage, driver-scoped keys, no arbitrary URLs. No anonymous uploads.

## Contract and persistence
Editable office contract template includes organization details, contract number, driver, vehicle, negotiated terms, dates and signature spaces. Staff complete the blank negotiated terms, review/edit and print the prepared document, then save signed PDF/image and signing time. Store exact prepared text in existing JSONB ContractData; signed file uses existing private storage. Migration `20261229090000_AddDriverOfficeRegistrationPermission` extends the PostgreSQL permission allowlist; no new driver tables. No automatic live DB changes, new dependency or changes to public self-registration.

## Frontend and plan
Expo 58 / RN 0.88, existing navy/purple shell. `/drivers` manages existing records through search/filter/detail and separately permission-gated document/vehicle/driver review actions. `/driver-registration` only receives new drivers and resumes incomplete office registrations. Four form steps, private upload/preview, print through web helper and confirmation before activation. Hide unavailable modules and choose login landing route by permission. Abort stale requests and block double submits. Password exists only during account creation and is cleared on success.

1. Backend contracts/list/create/audit tests, then implement.
2. Draft/document/contract/file/atomic activation tests, then implement; verify existing driver eligibility/login.
3. Admin client/model/contract template tests and multi-step UI; route and navigation wiring.
4. Build/typecheck/lint, targeted PostgreSQL/HTTP permission/file tests and synthetic local browser verification. Handoff docs in both repositories; no commit/deploy unless separately requested.

## Commands
`dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj --filter FullyQualifiedName~AdminDriverOffice`
`npm run typecheck`; `npm run lint`; `npm run build:web`; `node --experimental-strip-types tests/driver-management.test.mjs`
