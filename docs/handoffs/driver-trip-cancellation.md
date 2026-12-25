# Driver cancellation during a ride

`DriverDispatchService.TransitionAsync` now allows driver cancellation for active trips, including InProgress. Ownership/assignment-ended guards, retry idempotency, driver/trip locks, transaction, notifications, booking version and session settlement remain in the existing path.

`CancelAssignment` preserves pre-start re-dispatch. For started rides it ends assignment/trip as Cancelled, records driver/reason/end time and cancels only pending payment. It never re-dispatches a started ride, completes it, invents earnings or fabricates a refund for paid fares. Completed/ended assignments are rejected.

Driver retains the cancel button/modal in all three active stages with busy/disconnection guards. Verified: 20 focused BE cancellation/routing/fare tests and six Driver screen tests; Driver typecheck/lint passed. SQL-backed transaction/session/HTTP end-to-end tests were not run in this workspace because the local test PostgreSQL instance is unavailable. Deploy the updated BE and Driver bundle; no migration/native rebuild.
