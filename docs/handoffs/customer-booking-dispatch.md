# Customer booking dispatch

Root cause: CustomerBookingService used a second CustomerBookings:DispatchEnabled switch (false when absent). Customer requests were persisted as PendingDispatch even while global Dispatch.Enabled and Driver GPS publication were working. DispatchMatcher only processes Searching trips.

New bookings now use global Dispatch.Enabled and always enter Searching. Disabled dispatch returns DISPATCH_UNAVAILABLE (503) without persisting a pending request. The obsolete CustomerBookings:DispatchEnabled switch no longer controls new bookings. Existing CustomerBookings:Enabled and Development access checks remain. Historical pending bookings remain unchanged on retries.

Connected-device diagnostics confirmed dispatch state 200/enabled, active session 200/online and location PUT 204. Read-only database checks confirmed the customer's latest booking was PendingDispatch. Diagnostic wrappers were removed; production records were not modified.

Validation: three regression cases failed before the fix; final focused suite passed 16 tests, covering missing/false legacy switch, disabled dispatch, idempotency, offer visibility to an online driver, session persistence and dispatch rules. Uses local isolated PostgreSQL and in-memory presence/inbox; real Redis/Google routing were not exercised end to end.

Deploy the backend to apply the fix. Cancel any existing historical DEV pending booking through the customer app and create a new booking. No schema migration or Driver rebuild is needed. No historical booking is automatically submitted to drivers.
