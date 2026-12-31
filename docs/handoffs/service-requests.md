# Shared support / complaint queue

## Storage
`ServiceRequests` is shared by requestType `support|complaint` and senderType `customer|driver`. Customer ownership is the issuer+subject pair used by customer authentication; driver ownership references DriverProfile.Id. A check constraint enforces exactly one identity shape. Optional TripId and AssignedAdminId have restrictive FKs. Topics are inline strings; no topic/attachment tables.

Attachments are JSONB metadata arrays (max 3): type, storageKey, fileName, contentType, sizeBytes. Domain validation accepts JPG/PNG/MP4 <=10 MiB and request-scoped keys `service-requests/{requestId}/{fileName}`. The DB constrains JSON shape/count; future ingestion must call ServiceRequestRules.Validate and verify actual file content/ownership. No public URLs or raw file payloads are exposed through admin DTOs.

## Admin behavior
`api/admin/service-requests/{support|complaint}` exposes paginated/filterable lists, detail, active assignees, POST {id}/claim and PATCH {id}. Session policy plus support.manage/complaints.manage enforce per-type access; service-only bearer tokens are rejected. Super Admin can access both. Existing SUPPORT_MANAGER/SUPPORT_STAFF roles get the two permissions in the migration; fresh seeds include them too.

ExpectedVersion is a string representation of bigint. Row locks plus version checks reject concurrent claims/stale writes with 409. Pending requests are claimed by the acting admin. Only the current handler saves/reassigns/resolves/rejects; final states require resolution text and are immutable. Every mutation writes immutable AdminAuditLog data in the same transaction. Reassignment targets must be active, have profile/active role+department and matching permission (or be Super Admin).

## Migration / release
Migration: `20261231022839_AddServiceRequests`. Creates only the shared table and indexes, updates the permission validator and the standard care roles. Existing CustomerSupportRequests and its API remain unchanged; legacy data is not copied automatically. Down drops the new table and removes the two permissions, so rollback after real intake needs data backup/review.

Generated reviewed SQL: ignored `.local/service-requests-migration.sql`.
**Not applied to configured application/external/live databases.** Only isolated `ymo_driver_test_*` databases on local port 55432 were migrated during verification.

After checking pending migrations for the target environment, apply through the repository's normal release process (`dotnet ef database update`); do not apply the generated incremental SQL to a database missing earlier migrations.

## Verification and remaining scope
Backend build and 9 focused domain/PostgreSQL/HTTP tests pass: JSON persistence, constraints, owner filtering, type separation, concurrent claim, reassignment/final transitions, stale versions, atomic audit, database session and permission boundaries, populated-role migration upgrade/downgrade, and model/snapshot consistency. Driver manager seed permissions remain limited to drivers.*. Test class uses existing local Postgres fixture, never application DB.

Sender submission/upload endpoints and customer/driver UI integration are **not implemented in this increment**. Admin manages requests once persisted through a future authenticated intake flow; no demo rows were inserted into the application DB. Admin currently displays attachment filename/type/size; reading actual image/video content awaits private storage integration.
