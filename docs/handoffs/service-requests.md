# Shared support / complaint queue

## Storage
`ServiceRequests` is shared by requestType `support|complaint` and senderType `customer|driver`. Customer ownership is the issuer+subject pair used by customer authentication; driver ownership references DriverProfile.Id. A check constraint enforces exactly one identity shape. Optional TripId and AssignedAdminId have restrictive FKs. Topics are inline strings; no topic/attachment tables.

Attachments are JSONB metadata arrays (max 3): type, storageKey, fileName, contentType, sizeBytes. Domain validation accepts JPG/PNG/MP4 <=10 MiB and request-scoped keys `service-requests/{requestId}/{fileName}`. The DB constrains JSON shape/count; future ingestion must call ServiceRequestRules.Validate and verify actual file content/ownership. No public URLs or raw file payloads are exposed through admin DTOs.

## Admin behavior
`api/admin/service-requests/{support|complaint}` exposes paginated/filterable lists, detail, active assignees, POST {id}/claim and PATCH {id}. Session policy plus support.manage/complaints.manage enforce per-type access; service-only bearer tokens are rejected. Super Admin can access both. Existing SUPPORT_MANAGER/SUPPORT_STAFF roles get the two permissions in the migration; fresh seeds include them too.

ExpectedVersion is a string representation of bigint. Row locks plus version checks reject concurrent claims/stale writes with 409. Pending requests are accepted from the list and automatically record the acting admin as receiver. Only that receiver may complete processing with nonempty resolution text (<=2,000 chars). PATCH defaults to resolved and rejects intermediate-note/rejected transitions and manual reassignment. Legacy assignedAdminId is optional, accepted only when unchanged. Existing rejected/resolved records remain read-only. Every mutation writes immutable AdminAuditLog data in the same transaction. No schema migration is needed for this workflow update; the existing owner field preserves receiver history.

## Migration / release
Migration: `20261231022839_AddServiceRequests`. Creates only the shared table and indexes, updates the permission validator and the standard care roles. Existing CustomerSupportRequests and its API remain unchanged; legacy data is not copied automatically. Down drops the new table and removes the two permissions, so rollback after real intake needs data backup/review.

Generated reviewed SQL: ignored `.local/service-requests-migration.sql`.
**Not applied to configured application/external/live databases.** Only isolated `ymo_driver_test_*` databases on local port 55432 were migrated during verification.

After checking pending migrations for the target environment, apply through the repository's normal release process (`dotnet ef database update`); do not apply the generated incremental SQL to a database missing earlier migrations.

## Verification and remaining scope
Backend build and focused domain/PostgreSQL/HTTP tests cover JSON persistence, constraints, owner filtering, type separation, concurrent claim, mandatory processing content, rejected manual reassignment/invalid transitions, stale versions, atomic audit, database session and permission boundaries, populated-role migration upgrade/downgrade, and model/snapshot consistency. Driver manager seed permissions remain limited to drivers.*. Test class uses existing local Postgres fixture, never application DB.

Customer submission/upload is now implemented by CustomerServiceRequestService and CustomerServiceRequestsController. POST multipart `/api/customer/service-requests` plus GET owner receipt; sender comes exclusively from authenticated customer identity. Eight topics per type, bounded names/content/files, binary validation, customer-booked trip ownership, same-key/immutable-payload replay, transaction-scoped request lock and private Local/Cloudinary storage are enforced. JSON metadata includes server-generated SHA-256 for file comparison. Files use random request-scoped keys; precommit failures roll back and delete new objects. A lost commit acknowledgement retains evidence (rather than deleting possibly committed files), and the client recovers via owner-only receipt/retry. Ambiguous failures can leave unreferenced objects; eventual orphan cleanup is a separate operational task.

Customer intake verification now totals 21 relevant domain/storage/PostgreSQL/HTTP tests, including no-file owned trips, MP4 metadata, malformed/omitted evidence, concurrent replay, cross-owner access, failure cleanup, ambiguous commit recovery, and private Local/Cloudinary upload/read/delete (Cloudinary HTTP is faked). Content minimum length uses Unicode scalar count to match PostgreSQL checks; timestamps are normalized to PostgreSQL microsecond precision for identical replay receipts. No new migration beyond AddServiceRequests is required for intake.

Authenticated admin GET `{type}/{id}/attachments/{index}` resolves only the stored scoped key and returns private no-store/nosniff image/video content. Admin web previews use authenticated blob requests; never expose signed Cloudinary URLs. Providers share existing FileStorage configuration; switching providers for existing request files requires explicit evidence migration. Driver submission endpoints/UI remain out of scope, and no application/live data was modified during tests.
