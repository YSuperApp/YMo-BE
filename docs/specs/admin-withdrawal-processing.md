# Admin withdrawal processing

## Scope
List Details navigates to a dedicated admin request page. Pending requests allow Accept or Reject (required reason). Accept claims processing for that admin; show locally generated VietQR and registered DriverBank details. Staff manually transfer outside YMo, upload a private JPEG/PNG/WebP proof, then Complete confirms transfer. Reject releases held funds. Complete consumes held funds without deducting available balance twice. No bank snapshots or new DB columns.

## Contract and state
Existing Super Admin database-session policy remains. GET /api/admin/withdrawals/{id} includes request, current registered bank/QR for the handler, handler (from append-only AdminAuditLogs), canProcess and private proof key. POST /accept: Pending -> Processing and handler audit; same handler retry is safe. Legacy Processing without handler can be claimed. POST /reject: Pending -> Rejected with reason, release ledger/notification. POST /proof: handler-only Processing image upload, persist scoped private key; GET /proof serves only the request's stored proof. POST /complete: handler-only Processing -> Completed, requires the current uploaded proof key, optional transfer reference and displayed bank ID/version for transient stale-view protection (not persisted). Terminal identical retries do not repeat ledger/audit/notification; conflicting retries return 409.

Lock order driver profile -> withdrawal -> wallet; confirm matching WithdrawalHold and no release/payment before moving held money. All wallet/state/ledger/audit/notification writes commit together. Non-handler Processing pages show ownership and disable payment actions. Backend constructs transfer payload from saved bank and exact amount; never accept client recipient/amount. QR unavailable for unsupported bank/BIN/account/amount format: show explanation and exact bank details for manual transfer. No external bank data calls or automatic bank transfer.

## Files / plan
1. xUnit tests for transitions, ownership, concurrency, hold conservation, required rejection reason/proof, safe terminal retries and HTTP authorization.
2. Extend DTO/controller and add processing/evidence/QR helper services using existing storage and audit tables; no migration. Resolve bank BINs from public bank catalog snapshot.
3. Admin detail route, actions, mandatory reason, local QR renderer, bank info, private proof upload/preview and completion; list navigates rather than opening popup.
4. Verify BE build/tests/model check; Admin typecheck/lint/tests/export and desktop/mobile browser fixtures. Document handoff. No live funds, uploads, deployment or commits.
