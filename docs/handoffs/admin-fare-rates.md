# Admin distance-based fares

- Added GET/PUT `/api/admin/fare-rates`, registered `AdminFareRateService`. Uses existing database admin-session + super-admin policies, origin/client-header protections, no-store responses and 32KB body limit.
- `CustomerFarePolicy.IsValidSchedule` accepts complete validated custom motorcycle/car4/car7 schedules. Resolve now returns these actual database prices instead of requiring exact equality with hardcoded defaults. Empty DEV fallback and safe initialization behavior remain; incomplete legacy schedules still resolve unavailable.
- Schedule rules: 1–12 bands per vehicle, continuous from zero to infinity; whole positive VND/km up to 1,000,000 and finite positive whole-meter upper bounds up to 10,000,000. Existing 2km minimum and final whole-VND rounding remain.
- Read response includes a content fingerprint/revision, active/missing/invalid status, update time and tiers. Non-active responses explicitly provide proposed defaults for initialization/repair while fingerprinting the actual existing rows.
- Save takes the existing advisory lock `1945728310`, checks the revision, deactivates old rows without changing their prices/timestamps, inserts new rows, and records actor/before/after/note in `AdminAuditLogs` in one transaction. Existing deferred continuity constraints remain authoritative. Stale editor returns 409 without mutation.
- Current signed quotes retain their agreed amount/validity; new quotes use newly saved prices. Booking/payment/commission contracts are unchanged. No database migration or dependency is needed, and no configured application tariff was modified.

Verification: 6 feature tests cover policy validation/progressive minimum, atomic save/history/audit, rejected invalid input, concurrent writers, real cookie-auth HTTP with revoked super-admin privileges, and old/new signed quote amounts. Thirty existing customer booking and quote-lifetime tests also passed. These use randomly named local PostgreSQL databases; application DB and deployed service were not changed.

Frontend `/fare-rates` lives in YMo-Admin. Deploy both backend and admin to make the management page available on the hosted environment.
