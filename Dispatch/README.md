# Driver maps and H3 dispatch

The driver app uses a native map with real GPS and H3 polygons. Redis stores short-lived positions, PostgreSQL stores bookings/assignments only, and the existing authenticated SignalR hub invalidates driver state. REST polling recovers missed events. No location, road ETA, passenger, fare, or payment is fabricated when services are unavailable.

## Google configuration

1. In your Google Cloud project enable **Maps SDK for Android** and **Routes API**, and configure billing as required by Google. Create separate keys for the native SDK and backend Routes service.
2. Restrict the Android key to `com.YMoDriver` and the appropriate development/release signing certificate fingerprint. To view the development signing report, run `./gradlew signingReport` from `YMo-Driver/android` (`.\gradlew.bat signingReport` in PowerShell). Restrict the key to Maps SDK for Android.
3. Put the Android key in **YMo-Driver/.env**:

   ```dotenv
   GOOGLE_MAPS_ANDROID_API_KEY=your_android_maps_key
   ```

   `app.config.js` supplies it to the map config plugin. It is compiled into the native application and must be restricted; a mobile SDK key is not a server secret. Never put the backend Routes key in the driver app. iOS uses Apple Maps by default; optionally set `GOOGLE_MAPS_IOS_API_KEY` with the matching iOS SDK restrictions to use Google there.
4. Put the server Routes key in **YMo-BE/.env** using `Dispatch__GoogleRoutesApiKey`. Restrict it to Routes API and, where available, the server's fixed egress IP. Do not log the key or commit `.env` files.
5. Set API usage quotas and budget alerts in Google Cloud. Alerts alone are not a spending cap. Each matrix can contain up to `Dispatch__MaxCandidates` billable route elements; search retries are bounded by the search deadline. Motorcycle ETA uses `TWO_WHEELER`, with the route warning included in the offer UI.

## Redis and enabling dispatch

`compose.yaml` includes private Redis 8.2 with a localhost-only published port. Live positions intentionally have no disk persistence; driver GPS refreshes rebuild the index after Redis restarts. PostgreSQL bookings remain durable. Run the stack with your existing PostgreSQL/JWT environment configured:

```sh
docker compose up -d --build
```

For a separately hosted API configure a **private** Redis connection in StackExchange.Redis format, e.g. `hostname:6379,password=YOUR_PASSWORD,ssl=true,abortConnect=false` for a TLS-enabled managed service. Use the provider's actual port and TLS requirements. Do not expose Redis publicly without network access controls and authentication.

Backend settings:

```dotenv
DriverTrips__Provider=Database
Dispatch__Enabled=false
Dispatch__RedisConnection=127.0.0.1:6379,abortConnect=false
Dispatch__GoogleRoutesApiKey=
```

Keep `Dispatch__Enabled=false` until Redis and the real server key are configured, then set it to `true` and restart/deploy the API. Startup rejects enabled dispatch with missing required configuration. Docker uses the internal `redis:6379` hostname automatically. The default resolution is 9, max search ring 5, shortlist 20, GPS freshness 30 seconds, offer deadline 20 seconds, and total search deadline 180 seconds. Changing the resolution also requires deploying the matching backend configuration; the app learns the resolution through driver state.

Apply the reviewed migration before serving the new API:

```sh
dotnet ef database update
```

The migrations add `DispatchTrips`, supporting indexes/checks, and a session ownership alternate key. The latest `RemoveDispatchOffers` migration removes the old invitation table. It does not seed trips or alter existing session totals.

## Driver app build

After editing native map keys or installing native dependencies, rebuild the application; a JavaScript refresh cannot update a native Android manifest:

```sh
npx expo prebuild --platform android --no-install --no-clean
npx expo run:android
```

The driver grants precise foreground location access before going online when dispatch is enabled. GPS is sampled while the authenticated app is active and published every 10 seconds during the verified online session. Offline/logout/background stop uploads and remove presence best-effort. Stale GPS expires after 30 seconds. **Background/killed-app tracking and push notifications are not implemented in this increment**; do not advertise background dispatch. The app shows an activation/update state if the key/native module is missing, and web explicitly directs users to the mobile app.

## API contract

All driver routes require the existing Driver JWT; customer routes require the existing separate Customer JWT policy. Customer ownership comes from the validated issuer/subject, never a body field. Customer auth token issuance and the passenger app booking UI are outside this change.

| Endpoint | Purpose |
| --- | --- |
| `PUT /api/driver/dispatch/location` | `{sessionId,latitude,longitude,accuracy,observedAt}`; accuracy <=100m, fresh timestamp; older/duplicate fixes rejected |
| `DELETE /api/driver/dispatch/location?sessionId=...` | Removes only the caller's matching-session presence |
| `GET /api/driver/dispatch/state` | `{enabled,h3Resolution,offer,trip}`; current authorized state |
| `POST /api/driver/dispatch/trips/{id}/accept` | Atomic assignment; idempotent retry for the assigned trip; id is TripId |
| `POST /api/driver/dispatch/trips/{id}/decline` | Releases pending offer for another driver |
| `POST /api/driver/dispatch/trips/{id}/arrive` | Assigned -> Arrived |
| `POST /api/driver/dispatch/trips/{id}/start` | Arrived -> InProgress |
| `POST /api/driver/dispatch/trips/{id}/complete` | InProgress -> Completed; updates authoritative session count |
| `POST /api/driver/dispatch/trips/{id}/cancel` | Cancels an Assigned/Arrived trip |
| `POST /api/customer/trips` | Creates an idempotent request for the authenticated customer; new quote-bound requests enter Searching when Dispatch.Enabled is true |
| `GET /api/customer/trips/{id}` | Reads the customer's own trip |
| `POST /api/customer/trips/{id}/cancel` | Cancels own trip before it starts; revokes pending offer |

Example customer body (use a new `requestId` for a new booking, reuse the same body/id only for retries):

```json
{
  "requestId": "2b92d850-b09b-484f-a43f-8ae6783fdc06",
  "pickupLatitude": 10.7769,
  "pickupLongitude": 106.7009,
  "destinationLatitude": 10.7901,
  "destinationLongitude": 106.6809,
  "pickupLabel": "Điểm đón",
  "destinationLabel": "Điểm trả",
  "vehicleType": 1,
  "payment": 0,
  "scheduledPickupAt": null
}
```

Vehicle: 1 motorcycle, 2 car. Payment preference: 0 cash, 1 online; this is a selected method, **not proof of payment**. Scheduled bookings are limited to the next 30 days; searching begins 15 minutes before pickup. Dispatch trip statuses: 0 Searching, 1 Assigned, 2 Arrived, 3 InProgress, 4 Completed, 5 Cancelled, 6 Unmatched. Fare calculation, charging/refunds and payment authorization must be connected before using this for paid production trips.

Only one driver receives a trip at a time, ordered by road ETA. The next eligible driver is contacted only after decline or timeout. Redis atomically enforces one current recipient per trip and one pending trip per driver. Current notification data and delivery-dedup markers are temporary Redis keys, expire within the search deadline, and are never invitation history in PostgreSQL. The response field `offer.id` equals `offer.trip.id`; accept/decline use this TripId. Assigned trips remain readable from PostgreSQL even during a Redis outage. Search excludes drivers already tried during the current search, stale positions, non-active sessions, unapproved/incorrect vehicles, invalid documents, busy drivers, and incompatible payment/scheduled-trip preferences. Road ETA selects a candidate; the backend rechecks GPS, preferences and session inside the same driver-row/booking-row lock transaction used to assign. PostgreSQL partial unique indexes prevent double assignment. Auto-accept uses the same path. Stopping online fences new offers immediately while an existing accepted ride can finish; the session then settles from real database trip counts.

## Verification and deployment limits

Backend: `dotnet test Tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj --no-restore`. PostgreSQL tests use isolated random databases. Set `YMO_TEST_REDIS` to a Redis test instance; tests use unique key namespaces and never flush shared data. The local Windows QA fixture uses fakeredis with Lua and a test-only RESP bulk-reply compatibility shim; it is not production Redis. Validate against real Redis with Docker/CI before production deployment.

Frontend: `node --experimental-transform-types tests/dispatch.test.mjs`, `npx tsc --noEmit`, `npx expo lint`. Tests cover the same H3 coordinate vector as the backend, bounded polygon generation, GPS quality/freshness, API parsing and expired offers. Actual Google tiles/Routes require your own configured keys.

Use **one API replica** with the current existing in-memory session heartbeat tracker and hub groups. Scaling requires a shared session heartbeat store and a SignalR backplane; Redis presence plus transactional assignment alone does not supply those. No real test bookings are created for the connected driver's account during automated QA.
