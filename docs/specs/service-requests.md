# Shared service request storage and admin processing

## Accepted scope
One `ServiceRequests` table for customer and driver support/complaints, with inline JSONB attachments and inline topic codes. Separate admin Support and Complaints workspaces and permission checks. No topic/attachment tables. This increment adds database migration, admin APIs and UI; sender submission/upload integration remains a separate next step. Preserve existing customer support data/API and all unrelated edits.

## Schema and rules
UUID Id; requestType support/complaint; senderType customer/driver; customer issuer+subject or driver profile ID, exactly one owner form; optional trip ID; topic code <=50; content 5..1000 chars; attachments JSONB array <=3 (JPG/PNG/MP4 metadata, <=10 MiB each); status pending/processing/resolved/rejected; assigned admin ID; resolution <=2000; created/updated/resolved timestamps; optimistic version bigint exposed as string.
Pending is unassigned. Claim sets processing and assigns current admin. A processing admin may reassign to an active authorized staff member, save notes, resolve or reject; final actions require a nonempty resolution. Closed requests are immutable. Expected version prevents lost updates. Every successful change writes an AdminAuditLog in the same transaction. No arbitrary external attachment URL fetching.

## API contract
Session-authenticated, admin CORS/client-header protections, no-store:
GET /api/admin/service-requests/{support|complaint}?page=1&pageSize=20&status=&senderType=&search=
GET /api/admin/service-requests/{type}/{id}
POST /api/admin/service-requests/{type}/{id}/claim {expectedVersion}
PATCH /api/admin/service-requests/{type}/{id} {expectedVersion,status,resolution,assignedAdminId}
GET /api/admin/service-requests/{type}/assignees
Permissions `support.manage` and `complaints.manage`; Super Admin has both. All reads/mutations are scoped to the route type; wrong type returns 404. List DTO omits content/attachment payload; detail includes both and sender/trip/handler display fields. Errors use existing BusinessException conventions.

## Ordered increments and verification
1. Domain entities/rules/configuration + focused unit/model tests, then generate additive EF migration and review SQL.
2. Paginated scoped admin queries, claim/update/assignment, transactional audit and concurrency tests against an isolated local Postgres fixture where available.
3. Shared responsive admin workspace with dedicated /support and /complaints routes; filter sender/status/search, detail, metadata and handler controls. Route existing sidebar/dashboard links and permission-based landing.
4. TypeScript, ESLint, backend build/tests, synthetic browser checks and concise handoff. Do not apply migrations to the configured external/live database or submit real requests.

Commands: `dotnet build --no-restore`; `dotnet test tests/YMo.Driver.Tests --no-restore --filter FullyQualifiedName~ServiceRequest`; `dotnet ef migrations add AddServiceRequests`; `dotnet ef migrations script <previous> <new> --output <ignored-local-file>`; admin `npm run typecheck`, focused ESLint and `npm run build:web`.
