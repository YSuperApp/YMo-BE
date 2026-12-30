# Admin onboarding beneficiary bank

- Scope confirmed: Admin driver creation only. Added fifth Ngân hàng tab after Hợp đồng; contract confirmation/activation remains on step 3. Driver app and withdrawal operations are unchanged.
- AdminOfficeDriverInput accepts optional bank `{bankCode, accountNumber, accountHolderName}`; AdminDriverOfficeDetail returns optional DriverBankResponse. Existing office-register policy protects writes and catalog. Null/omitted bank preserves an existing record; deletion is not implemented.
- Save uses the existing DriverRepository.WithDriverLockAsync transaction. Upserts DriverBank by DriverId, preserves CreatedAt/leading account zeroes, updates UpdatedAt, and derives official BankName from the catalog. Rejects unknown codes, nonnumeric/overlong accounts, empty/overlong/control-character holder names. Bank data is not included in audit JSON.
- No schema migration, new dependency, Driver API write endpoint, deployment or live data edits.
- Full bank data is returned only from office-registration detail/save/activation, protected by drivers.office.register. General management detail keeps bank null and wallet summaries keep their existing masked-account behavior.
- Bank catalog: Services/DriverBankCatalog.cs is a 70-entry snapshot of https://api.vietqr.io/v2/banks, retrieved 2026-12-30; non-bank wallets/payment/finance providers excluded. API: GET /api/admin/drivers/banks with drivers.office.register permission.
- Admin picker: driver-bank-section.tsx; Vietnamese accent-insensitive search, logo/name rows, selected bank display, loading/retry, keyboard focus and read-only mode. Frontend decodes catalog shape and restricts remote logo URLs to VietQR CDN.
- Local web logos: YMo-Admin/public/banks, 70 files (~1.5 MB), fetched from catalog CDN URLs. CITIBANK is JPEG despite source URL ending in PNG; local filename is CITIBANK.jpg. Web uses local files; native Admin uses catalog CDN URL. Generic bank icon is the error fallback. Refresh catalog and assets together when updating the directory.

## Verification
- Backend: `dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj --no-restore --filter "FullyQualifiedName~DriverBank|FullyQualifiedName~AdminDriverOffice" --verbosity quiet`: 21 tests pass against local PostgreSQL test fixtures, including round trip/upsert, invalid-input rollback, catalog and permission metadata, existing onboarding HTTP/activation behavior.
- Admin: all 36 tests pass. Bank picker tests cover search, selection, disabled/read-only state, catalog validation and local image signatures. Updated payload round-trip/optional/invalid input and five-step navigation tests.
- Admin TypeScript/lint pass; production web export generated dist with 70 bank images. Expo's exporter remains alive after its `Exported: dist` completion message and is stopped after artifact verification.
- Browser: isolated SSR fixture of the actual form/modal styles with sample bank data, at 1440px and 375px: no horizontal overflow, all 70 local logos load. Fixture uses plain img for SSR logo rendering; this is not an authenticated full-app end-to-end test. Interaction behavior is exercised in component tests.
- PostgreSQL fixture uses localhost:55432 and creates/drops only randomly named test databases. An existing xUnit analyzer warning and test SDK artifacts-directory notice are unrelated to this change.
