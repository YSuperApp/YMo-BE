# Admin withdrawal processing

## Delivered
- `/withdrawals/[id]` is a dedicated admin detail page. Pending requests have Accept and Reject; rejection requires a reason. Accept claims processing for the current admin. The handler sees locally rendered VietQR, the exact requested amount, memo and registered beneficiary bank details below the QR.
- Staff transfer manually outside YMo, upload a JPEG/PNG/WebP proof (10 MB maximum), optionally enter the bank reference, then Complete. Completed pages retain proof and confirmation details and never show a payable QR. Unsupported QR recipients retain a manual-transfer fallback.
- Uses the current `DriverBank`. No beneficiary snapshots, new columns or migration. Completion checks the displayed bank ID/UpdatedAt without persisting bank details in the withdrawal.

## API / accounting
Existing database Super Admin session policy, admin client header/CORS and no-store apply to every endpoint. GET `api/admin/withdrawals/{id}`; POST suffixes `/accept`, `/reject` (`reason`), `/proof` (multipart `file`), `/complete` (`proofKey`, optional `transferReference`, `bankId`, `bankUpdatedAt`); authenticated GET `/proof`.

Pending -> Processing -> Completed; Pending -> Rejected. Ownership is derived from append-only `AdminAuditLogs` action `withdrawal.accepted`. Another admin cannot upload/complete the handler's request. Legacy Processing requests without a handler can be claimed. No reassignment UI in this change.

Lock order is driver profile -> withdrawal -> wallet. Rejection returns held money to available balance and writes `WithdrawalRelease`; completion consumes only held money and writes `WithdrawalPaid`. A matching hold and no prior terminal ledger are required. State, ledger, audit and durable driver notification commit atomically. Identical retries are safe; conflicting/concurrent handlers receive 409. Existing holds are never deducted from available balance again.

Proofs use existing `IDriverFileStorage` under `drivers/{driver}/withdrawals/{request:N}/{random:N}.{ext}` and the existing `TransferImageUrl` column stores the private key. Only the persisted request-scoped proof can be read/completed. File extension and image signature are checked; failed post-upload validation can leave a private orphan file, without moving funds. No public proof URL or external QR image service. The bank BIN catalog is in `Helpers/VietQrBankBins.cs`, sourced from the public VietQR bank directory on 2026-12-30; unsupported/new banks require catalog maintenance or manual transfer.

## Verification / rollout
36 focused PostgreSQL/xUnit tests passed across admin processing/listing, driver withdrawal creation and wallet settlement, including concurrent accepts/completions and real HTTP authorization/private proof upload/read. Admin TypeScript, ESLint, all Node tests and Expo web export passed. Actual components were inspected with synthetic SSR session/data at 1440 px and 390 px: QR, pending actions, completed state, no horizontal page overflow. Component tests cover rejection and upload-before-completion payloads. Browser fixture is not an authenticated end-to-end payment test; no real bank app scan, transfer or production write was performed.

Deploy BE before Admin; Admin adds `qrcode` and its TypeScript declarations. Existing schema and configured private file storage are prerequisites. No migration or deployment performed. Existing finance access remains Super Admin only.
