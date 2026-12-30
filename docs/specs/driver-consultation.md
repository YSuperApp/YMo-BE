# Driver consultation

## Objective and accepted scope
Landing visitors submit name, Vietnamese mobile number, area (hcm/hanoi/danang/other), and vehicle (bike/car). Customer care staff receive requests, claim them, call outside the application, write a note, and mark consulted. No consent fields, driver account creation, driver profile linkage, or call integration.

## Contract and storage
One DriverConsultationRequests table: Id (also client-generated retry token), FullName, PhoneNumber, AreaCode, VehicleType, Status (New/InProgress/Completed), HandledByAdminId nullable FK, Note, CreatedAt, UpdatedAt, ConsultedAt. UTC timestamps; Vietnamese display timezone. Same token + same input returns the same receipt, different input conflicts. Different tokens with the same phone remain allowed. Public response exposes receipt only, never lookup data.

POST /api/public/driver-consultations: anonymous JSON, validated input, request-size limit, IP rate limit, configured client origins. GET /api/admin/driver-consultations: authenticated database admin session + consultations.manage permission; paginated search/status filters, counts. POST /{id}/claim atomically assigns the current staff member. PATCH /{id} updates note and optionally completes only for the owner; completion is idempotent. No arbitrary reassignment or client-controlled assignee. Concurrent claims have exactly one winner.

## Plan and acceptance
1. Add schema, DTOs, service and controllers. Verify validation, retry safety, pagination, ownership, concurrent claims and authorization with xUnit/PostgreSQL.
2. Wire landing submit with pending/error/success handling and stable retry ID; preserve form input on failure. Verify API client and existing form validation.
3. Add admin consultation page, care permission navigation, search/status filters, claim/note/complete controls, loading/error/empty states, periodic refresh. Verify TypeScript, ESLint, service tests and browser layout.
4. Generate migration, build all changed applications, document deployment and verification in docs/handoffs/driver-consultation.md.

## Structure, style and commands
BE uses Entities, Data/Configurations, DTOs, Services, Controllers and tests/YMo.Driver.Tests; follow existing sealed classes, explicit BusinessException and DI. Example: `throw new BusinessException("CONSULTATION_NOT_FOUND", "Không tìm thấy yêu cầu tư vấn.", 404);`
Run `dotnet build --no-restore`, `dotnet test tests/YMo.Driver.Tests --filter FullyQualifiedName~DriverConsultationTests`; each frontend: `npm run typecheck`, `npm run lint`, `npm run build:web`. Tests use synthetic isolated PostgreSQL databases and mocked fetch, never real visitor data.

## Boundaries
Use existing dependencies/auth/CORS conventions; support role permissions must not accidentally grant consultation access to driver managers. Preserve unrelated staged changes. Add migration as authorized by the feature; do not automatically migrate a remote/live database. No commits, deployment, secrets, SMS or phone calls.
