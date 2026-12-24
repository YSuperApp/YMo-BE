# Pickup routing diagnostics

Dispatch is receiving searching trips and Driver GPS publication succeeds. Read-only comparisons found an online matching motorcycle approximately 10 m from pickup. A Google matrix request from the development machine returned HTTP 403 / PERMISSION_DENIED / ACCESS_DENIED. This does not prove the same error occurs on Render: the key is IP restricted and the two allowed CIDRs match Render's displayed outbound CIDRs.

The user's pasted server log contains `Dispatch cycle deferred; dependencies are unavailable.` at lines 256–257 after candidate/profile/document/session queries. No provider status or exception category is present, so the server root cause remains unconfirmed.

GooglePickupRouting now reads bounded error bodies and logs whitelisted categories and HTTP status only, including array-wrapped Google errors. It never logs keys, coordinates, provider messages or metadata. DispatchWorker reports business error codes. No routing fallback, extra provider retries, or eligibility changes were introduced.

Validation: 13 focused tests passed (PickupRoutingDiagnosticsTests and DispatchRoutingTests). Deploy this change to collect precise server-side errors during a fresh customer search. User is reviewing Google Cloud key settings; keep Routes API enabled and verify the key configured on Render belongs to the reviewed project.
