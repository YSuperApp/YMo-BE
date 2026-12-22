# Customer identity verification (02-001)

Run from the backend root:

    dotnet run --project tests/CustomerIdentityVerification/CustomerIdentityVerification.csproj

.NET 8 console verifier; nonzero exit on any failed assertion. Uses real isolated Kestrel HTTP hosts and the actual Customer controller/auth registration with existing project dependencies. All key material is synthetic, public test data. No real .env is loaded, no DB is contacted and no production credentials are required. Driver/Admin authentication helpers are reused unchanged for cross-scheme regression checks. The root project already excludes tests/**/*.cs from production compilation/content.

Covers Customer identity success, missing/wrong role or subject, oversized/control-character subjects, issuer/audience/key/expiry failures, malformed tokens, Driver/Customer boundary, original Driver/Admin policies, ownership, query-ID spoof prevention, unconfigured Customer fail-closed and unsafe configuration. A local pass is not deployed Customer-session/host integration proof.
