# Persistent driver availability

Driver sessions no longer expire after 90 seconds without heartbeat. Active sessions survive long waits, disconnection and loss of the in-memory heartbeat cache. Heartbeat only records connectivity; it cannot reopen an explicitly stopped session.

Explicit stop closes normally after any active trip settles. Administrative suspension closes at the actual suspension time. Daily totals include the full open session. Dispatch still checks account/vehicle eligibility and fresh GPS (30 seconds by default); fresh location publication can resume dispatch on the same session.

Removed DriverSessions.HeartbeatTimeoutSeconds from configuration and validation. Existing environment overrides of this obsolete setting have no effect. No database migration is required. Deploy the backend for this behavior to reach the connected app; previously finalized sessions remain finalized.

Regression tests: PersistentDriverSessionTests, DriverSessionTests, DispatchServiceTests: 29 passed. Five new tests reproduced the former behavior before implementation. Final verification covers waiting 2–4 hours, restart, reconnect, explicit stop, suspension, full daily totals and stale GPS rejection followed by fresh GPS acceptance. Build and diff whitespace checks passed.

CustomerDispatchFlowTests compile with updated constructor dependencies; their three runtime tests require an isolated real Redis via YMO_TEST_REDIS and could not run in this environment.
