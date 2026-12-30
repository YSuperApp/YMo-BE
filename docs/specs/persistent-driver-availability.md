# Persistent driver availability

Requirement: after a verified driver enables receiving trips, waiting time and missing heartbeats must not end or finalize the session. Explicit stop and administrative suspension still close sessions. Fresh GPS remains mandatory for dispatch.

Plan:
1. Add regression tests for waiting several hours, reconnecting, stopping, daily totals and fresh-location dispatch.
2. Remove heartbeat expiry from session lifecycle and dispatch readiness. Preserve GPS freshness and account eligibility checks.
3. Verify PostgreSQL integration tests; review changes and document the new semantics.

Source: Services/DriverSessionService.cs, Services/DriverProfileService.cs, Dispatch/DriverDispatchService.cs. Tests use the existing xUnit/PostgreSQL harness and fake clock. No schema changes or new dependencies.

Validation: `dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj --no-restore -p:UseSharedCompilation=false --filter "FullyQualifiedName~DriverSessionTests|FullyQualifiedName~DispatchServiceTests"`.
