# Driver beneficiary bank

## Objective and assumptions
- Add a fifth `Ngân hàng` tab to the Admin driver registration editor, after Contract; keep existing contract activation and navigation working.
- Reuse PostgreSQL `DriverBank`: one account per driver, with bank code/name, account number stored as text (preserve leading zeros), and account holder name.
- Bank entry is optional for saving a draft and activating an existing onboarding flow. If any bank field is entered, require bank selection, a numeric account number (1–50 digits), and account holder name (1–150 characters).
- Confirmed scope: Admin driver creation only. No changes to Driver app or a separate withdrawal page.
- Bank selector displays bank name and logo, with accent-insensitive search by bank name/code. Use the VietQR public directory snapshot, excluding payment wallets and non-bank finance/payment providers; backend derives the official bank name from the selected code.
- The existing withdrawal button is a placeholder; no request-creation API exists. This feature must not report that a withdrawal was submitted or money transferred.
- No new dependencies, database migration, or deployment is expected.

## Acceptance criteria
1. Admin staff with office-registration permission can enter bank data in a new tab, save, reopen, and see the same data; view mode does not allow edits.
2. All tab navigation works across five tabs; contract activation remains on the contract tab.
3. The bank tab can save a beneficiary and read it back from the same DriverBank record, which the existing Driver bank GET endpoint can also read.
4. Blank/incomplete/oversized input is rejected consistently. Driver writes are scoped to the authenticated driver; Admin writes require existing permissions.
5. Saving twice updates one account rather than creating duplicates. Writes use a driver transaction/lock to handle concurrent updates.
6. Requests in progress and failures are visible; duplicate submissions are blocked; a failed save preserves the entered data.

## Structure and conventions
- Backend: DTOs/AdminDriverOfficeContracts.cs, Services/AdminDriverOfficeService.cs, Services/DriverBankCatalog.cs, Controllers/Admin/AdminDriversController.cs.
- Admin onboarding: existing AdminOfficeDriverInput/AdminDriverOfficeDetail, AdminDriverOfficeService, service decoder/form mapping, DriverIntakeSteps and DriverFormSections.
- Driver app remains unchanged, including its read-only bank page.
- Follow existing DTO validation, BusinessException responses, repository/driver locking, authenticated routes and React Native controls. Example: `throw new BusinessException("DRIVER_BANK_INPUT_INVALID", "Kiểm tra thông tin ngân hàng.", 400);`.

## Ordered implementation tasks
1. Backend bank write contract and persistence (existing Admin onboarding DTO/service transaction, tests). Verify required fields, normalization, preserved account numbers, permissions and idempotent update.
2. Admin onboarding persistence (input/detail/service and tests). Verify round trip and transaction rollback if any bank input is invalid.
3. Admin fifth tab (form mapping, bank fields, tab list and editor navigation). Verify save/reopen, read-only rendering and five-step navigation tests.
4. Add permission-scoped catalog GET to Admin and logo/name bank picker with loading, retry, search, selection and view-only states. Verify frontend API/error states.
5. Run relevant backend/frontend suites, typecheck and lint; inspect browser where available; update docs/handoffs/driver-beneficiary-bank.md.

## Commands and testing
- Backend: `dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj --filter "FullyQualifiedName~DriverBank|FullyQualifiedName~AdminDriverOffice"` from YMo-BE.
- Admin: `npm run typecheck`, `npm run lint`; Node v22.13 tests via `node --experimental-strip-types -e "Promise.all([import('./tests/driver-management.test.mjs'),import('./tests/driver-editor-render.test.mjs')])"` from YMo-Admin.
- Test business validation before implementation, Admin permission boundaries, repeated writes, onboarding rollback and frontend navigation. Existing Driver read-only behavior stays covered by existing bank tests.

## Boundaries and open decisions
- Always: preserve unrelated workspace changes, use shared persisted data, keep account numbers as text, validate on server, document limitations.
- Confirmed by user: only Admin driver creation; no separate page or withdrawal request implementation.
- Never: initiate bank transfers, fabricate a successful withdrawal, include account numbers in logs/audits, deploy or modify live bank records during tests.
- Compatibility: absent/null bank input preserves any existing bank record. Clearing/deleting bank accounts is outside this feature. No new schema or migration.
