# Customer identity verification (02-001)

Run from the backend root:

    dotnet run --project tests/CustomerIdentityVerification/CustomerIdentityVerification.csproj

.NET 8 console verifier; nonzero exit on any failed assertion. Uses real isolated Kestrel HTTP hosts and the actual Customer controller/auth registration with existing project dependencies. All key material is synthetic, public test data. No real .env is loaded, no DB is contacted and no production credentials are required. Driver/Admin authentication helpers are reused unchanged for cross-scheme regression checks. The root project already excludes tests/**/*.cs from production compilation/content.

Covers Customer identity success, missing/wrong role or subject, oversized/control-character subjects, issuer/audience/key/expiry failures, malformed tokens, Driver/Customer boundary, original Driver/Admin policies, ownership, query-ID spoof prevention, unconfigured Customer fail-closed and unsafe configuration. A local pass is not deployed Customer-session/host integration proof.

## DEV session checks (02-002)

The same command now also runs isolated real-HTTP DEV issuance, fail-closed Production/Staging/default-off, configured accounts, generic invalid credentials, payload spoofing, no-store, exact expiry using a controllable TimeProvider, re-login/logout/restart revocation and a dedicated fixed-window limit. No real credentials or DB needed.

After explicit operator approval, generate fresh private config from the repository root with:

    dotnet run --project tests/CustomerIdentityVerification/CustomerIdentityVerification.csproj -- --prepare-dev-config

This opt-in command does not run during tests/build/startup. It refuses existing private output and prints no secret. It writes .local/customer-dev-session.env (backend config only) and .local/customer-dev-credential.json (account/secret for the operator). Check git ignore before using; never commit either file or put its content in chat/logs/public FE variables. Do not use synthetic verification keys/passwords on Render. Provisioning is a helper, not proof of runtime configuration or approval to overwrite existing keys. Keep generated files accessible only to trusted local operators.
