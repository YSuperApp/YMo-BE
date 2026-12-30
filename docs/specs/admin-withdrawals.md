# Admin withdrawal request list

## Scope
Add Yêu cầu rút tiền under a dedicated Tài chính sidebar group. Show persisted DriverWithdrawal requests with driver/name/phone, exact VND amount, status, creation time and detail popup. Search by driver name/phone or exact request UUID; status dropdown and 20/50 pagination. Super Admin access follows existing finance/overview policy. This is a list/detail feature; no payout execution or changes to wallet balances/statuses.

## Contract
GET /api/admin/withdrawals?page=1&pageSize=20&search=&status= returns items, page, pageSize, totalCount. Each item contains id, driverId, driverName, phoneNumber, amount (integer decimal string), status (Pending/Processing/Completed/Rejected/Cancelled), transferReference, note, createdAt, updatedAt, completedAt. No bank account data, image fetch or new database schema. Require database admin session, Super Admin, admin CORS and no-store.

## Plan / checks
1. xUnit test first, then DTO/service/controller: pagination/filter validation, exact money, authorization and no wallet mutation.
2. Frontend service tests, then route/workspace/sidebar group with detail popup and loading/error/empty states.
3. Verify `dotnet build --no-restore`, `dotnet test tests/YMo.Driver.Tests --filter FullyQualifiedName~AdminWithdrawalTests`, Admin `npm run typecheck`, `npm run lint`, Node tests, web export and responsive browser layout.
Follow existing EF/BusinessException/adminRequest conventions; preserve unrelated edits. No dependencies, migrations, live data writes, commits or payout calls. Record docs/handoffs/admin-withdrawals.md.
