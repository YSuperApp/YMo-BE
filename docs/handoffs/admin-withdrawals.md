# Admin driver withdrawal requests

Processing and the dedicated detail page are documented in [admin-withdrawal-processing.md](admin-withdrawal-processing.md). The notes below describe the original read-only listing delivery.

## Delivered
Admin sidebar has a dedicated Tài chính group containing the existing finance entry and Yêu cầu rút tiền (/withdrawals). Only requests in DriverWithdrawal, belonging to DriverProfile/DriverWallet, are listed. Search driver name/phone or exact request UUID, filter Pending/Processing/Completed/Rejected/Cancelled, paginate 20/50. Desktop full-width table, mobile cards and centered detail popup. Overview's pending withdrawal shortcut opens this page. Refresh every 20 seconds.

GET /api/admin/withdrawals returns items/page/pageSize/totalCount; rows include driver identity, phone, exact integer-string VND amount, status, request/update/completion timestamps, transfer reference and note. Database-backed Super Admin session required, with existing admin CORS, client header and no-store. No bank details or transfer image URLs exposed. No request creation, payout execution, approval/rejection, balance mutations or new schema in this feature.

## Files
BE: Controllers/Admin/AdminWithdrawalsController.cs, Services/AdminWithdrawalService.cs, DTOs/AdminWithdrawalContracts.cs, Program.cs.
Admin: src/app/withdrawals.tsx, src/features/withdrawals/withdrawals-workspace.tsx, src/hooks/use-admin-withdrawals.ts, src/services/admin-withdrawals.ts, sidebar definitions/dashboard navigation/stack.

## Validation and rollout
BE build and three focused xUnit tests passed: persisted data search/status/pagination/exact 18-digit amounts, wallet unchanged, filter validation and real HTTP database Super Admin authorization. Admin all Node tests, TypeScript and ESLint pass. Expo production export wrote dist including /withdrawals; CLI remained alive after export and was stopped. Desktop 1440px and mobile 375px layout/popup checked with synthetic SSR fixture using actual components and mocked session/data/icons/buttons; no page overflow. No live data writes or authenticated browser payout interaction.

No new migration or dependencies; deploy updated BE before Admin to provide the listing API. Existing earlier migrations (including DriverProfiles.PhoneNumber) remain prerequisites. No commits/push performed for this task.
