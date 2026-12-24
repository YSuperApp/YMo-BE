# Customer booking dispatch

Customer bookings must enter the existing dispatch queue when global Dispatch.Enabled is true. An obsolete CustomerBookings.DispatchEnabled setting must not silently save new bookings as PendingDispatch. If dispatch is disabled, reject new booking attempts with DISPATCH_UNAVAILABLE (503) before saving.

Existing pending bookings remain unchanged on idempotent retry; no automatic dispatch of historical requests. Preserve quote ownership, fare, cancellation and fresh-GPS eligibility.

Plan: reproduce with PostgreSQL tests for missing/false legacy setting, disabled dispatch, and driver offer delivery; update the booking service; verify tests and document deployment. Reuse existing xUnit harness and in-memory presence/inbox, without production writes or new dependencies.

Validation: `dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj --no-restore --filter FullyQualifiedName~CustomerBookingDispatchTests -p:UseSharedCompilation=false`.
