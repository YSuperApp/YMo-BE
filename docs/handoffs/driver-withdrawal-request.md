# Driver withdrawal request

## Delivered flow
Driver Earnings -> Withdraw -> /wallet-withdrawal -> enter whole VND -> Send request. Show available balance, quick amounts, saved masked bank and success state. Missing bank offers existing bank-account/support pages; only staff update beneficiary through driver profile management.

POST /api/driver/withdrawals takes requestId and amount only. Driver/wallet/bank are resolved server-side. GET /options returns exact balance/heldBalance and masked current DriverBank. Receipt returns id, amount, status and createdAt; success bank display reads the registered bank from options.

## Atomic funds and retries
Lock DriverProfiles then DriverWallet in the existing transaction order. Create Pending DriverWithdrawal, subtract Balance, add HeldBalance, write one WithdrawalHold ledger and one durable notification. No actual transfer, approval/rejection or release in this scope. Same owner/amount/request ID returns the existing receipt before checking bank/balance; foreign owner or changed amount gets 409. Parallel requests cannot overspend or double hold. The existing Admin request list reads the new row.

Driver hook keeps ambiguous attempts (ID/amount) in a WeakMap bound to the in-memory login session across navigation. Retry sends the same body; inputs lock until unknown outcomes are resolved. Known invalid/bank/balance errors clear the attempt. Session change/unmount aborts and hides old data. No credentials or attempts persisted to disk. Existing Earnings focus effect refreshes balance/held funds/history on return.

## Database and rollout
No new migration, snapshot or bank columns are required. The proposed AddDriverWithdrawalBeneficiarySnapshot migration and all of its schema additions were removed before being applied to any configured database. Bank information remains solely in DriverBank as requested; staff-authorized changes update that registered bank. Existing baseline migrations remain prerequisites for the application.
Deploy updated BE and Driver; no new packages or environment variables. No commits, live database writes or payout calls performed.

## Verification
BE build/model check and focused withdrawal/admin-list/wallet-settlement tests; Driver TypeScript, ESLint and six focused Node tests cover exact amounts, payload, duplicate prevention, retry, auth isolation and amount/bank gating. Earlier web export and synthetic mobile fixture checked amount/success/missing-bank layouts; authenticated HTTP tests verify driver ownership and admin visibility. No device keyboard/hardware-back or real payout testing claimed.

## Files
BE: Services/DriverWithdrawalService.cs, DTOs/DriverWithdrawalContracts.cs, Controllers/Drivers/DriverWithdrawalsController.cs, Program.cs and tests.
Driver: wallet-withdrawal route/screen/hook/service, Earnings button, protected stack, English labels and tests.
