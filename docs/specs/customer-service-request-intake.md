# Customer support / complaint intake

## Scope
Connect YMo User's existing support/complaint forms to the shared ServiceRequests queue and private evidence storage. Preserve the previous generic customer support API, admin processing and driver behavior. No automatic production database migrations.

## Contract
POST /api/customer/service-requests, Customer policy, owner from authenticated issuer/subject only; multipart/form-data fields requestId, requestType (support|complaint), tripId (optional), topic, content, attachmentCount, files (0..3). Declared attachmentCount must equal the actual files to reject accidentally omitted evidence. Max 10 MiB/file, JPG/PNG/MP4, request <=32 MiB. Topic must match the chosen request type. Verify linked customer-booked trip ownership. Receipt: id, requestType, topic, tripId, status, attachmentCount, createdAt (no storage key or owner identity).
GET /api/customer/service-requests/{id}: owner-scoped receipt for recovery. Return 404 to other owners.
Authenticated admin attachment GET: /api/admin/service-requests/{type}/{id}/attachments/{index}, matching permission and type, private/no-store/nosniff; never fetch client-controlled URLs.

## Storage and consistency
Existing FileStorage Local/Cloudinary provider selection; a dedicated IServiceRequestFileStorage validates request-scoped keys outside webroot and stores private authenticated Cloudinary raw resources when configured. Binary signatures, MIME/extension, names, sizes and counts are server-validated. JSONB metadata includes server-computed SHA-256 fingerprint for idempotent retry comparison.
Acquire a PostgreSQL transaction advisory lock for request ID, then verify existing owner/payload before saving. Random file keys prevent overwrites. Same ID+same normalized text/trip/type/topic/files returns the original receipt even after admin processing. Reuse with different payload returns 409; another owner gets 404. Upload/DB failures roll back intake and remove newly created objects without touching other requests. Admin sees the request only after files and metadata commit.

## Ordered tasks / validation
1. Failing intake/file validation and multipart transport tests, then implement private storage/service/controller and register dependencies.
2. Multipart support in existing API client; typed request client + retry state preserving ID and immutable payload on uncertain failures. Include current trip ID; real busy/success/error states, disable editing/closing while sending, clear success claim only after validated receipt.
3. Private admin evidence previews, backend domain/Postgres/HTTP tests and synthetic browser tests for both modes (success, failure, same-key retry, payload scope), web/type/lint checks and handoffs.

Tests use only random local Postgres fixture DBs and temp storage. No live submissions or Cloudinary uploads in tests. Native form-data URI adapter is checked independently; device upload acceptance remains a device smoke test.
