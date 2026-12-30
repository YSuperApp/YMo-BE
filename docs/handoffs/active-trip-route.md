# Active trip distance and ETA

Authenticated `POST /api/driver/dispatch/trips/{id}/route` accepts fresh GPS `{latitude,longitude,accuracy,observedAt}` and returns `{tripId,target,distanceMeters,durationSeconds,generatedAt}`. `DriverTripRouteService` checks active assignment ownership and rejects invalid/stale GPS before DB/provider work. Accepted trips target pickup; arrival and in-progress target destination. Dedicated rate limit: 12 requests/minute/driver. No persistence or trip mutation.

GooglePickupRouting also implements IActiveTripRouting, reusing Compute Routes parsing, existing Dispatch Google key, vehicle-specific mode, timeout and safe error handling. Existing matrix/fallback behavior is preserved. The Driver polls every 30 seconds while foregrounded, hides unavailable/expired/mismatched estimates, and cancels obsolete requests.

Verification: 39 focused .NET routing/target/validation tests passed, including existing matrix/fallback contracts. TypeScript/scoped ESLint and 13 Driver parser/polling/rendering tests passed. Browser fixture preview checked pickup and arrived destination estimates at 320/390 px. No live Google requests or production trip mutations during verification; SQL-backed/HTTP integration needs a local test PostgreSQL instance and was not exercised here.

Deploy the updated BE and reload the Driver bundle. Existing Render backend must have the new route endpoint before real estimates can appear. No DB migration, dependency or native rebuild required.
