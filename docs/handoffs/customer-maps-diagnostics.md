# Customer maps failure diagnosis (2026-12-28)

## Evidence

- Live customer reverse lookup on the configured Render backend returned HTTP 503 using public-landmark coordinates. It does not identify the deployed provider rejection by itself.
- Direct Google Geocoding request with the locally configured web key returned HTTP 200 with Google status REQUEST_DENIED, classified as BILLING_REQUIRED. No raw provider text or key was printed.
- An isolated HTML Google SDK map, outside React and the YMo screen, loaded its script but invoked gm_authFailure and logged Permission Denied. No map became ready. This rules out the pickup layout as the cause of the observed Google authorization failure; it does not establish a more specific SDK rejection reason.
- User-provided metadata confirms the intended project has enabled Billing and the required API services. The displayed backend key IP allowlist matches Render's two outbound CIDRs. These checks do not verify the deployed CustomerPlaces key value, feature flag, or Google Maps billing eligibility.

## Changes

- CustomerPlacesService now logs configuration failures as FEATURE_DISABLED or KEY_MISSING before returning the existing PLACES_UNAVAILABLE/503 contract. Previously these branches were silent, explaining one possible cause of absent diagnostic logs. No production response schema, booking logic, provider configuration or key values change.
- Added `scripts/check-customer-maps.py`, included in published API output. Run `python /app/scripts/check-customer-maps.py` from the deployed API container to check the real environment and outbound IP. It reads the existing CustomerPlaces settings and Dispatch key fallback, uses public landmarks and makes at most three bounded lookup requests (reverse, autocomplete, car route), never a booking. It does not load a local .env. Disabled/missing configuration performs no provider requests.
- Output contains allowlisted categories and HTTP status only; no key, request URL, address, coordinate, provider message or metadata. A nonzero exit means at least one probe failed. The diagnostic does not modify Google Cloud, Render or application data, and has no automatic retries. Provider requests consume normal API quota when explicitly run.
- Tests cover configuration failure logs, zero provider calls for invalid configuration, key precedence/fallback, all lookup endpoints, HTTP denial classification, malformed/oversized responses, transport errors and secret exclusion.

## Operator action still required

The local fixes are not deployed. After deployment, run the container diagnostic and use its category to distinguish FEATURE_DISABLED/KEY_MISSING, SOURCE_IP_BLOCKED, API_NOT_ALLOWED/API_DISABLED, BILLING_REQUIRED/BILLING_DISABLED and transport failures. Google account/Billing activation cannot be repaired by the SDK renderer. The isolated SDK failure and Geocoding Billing rejection remain unresolved until provider configuration is corrected. No Cloud or Render management credentials were available in this session, so no external configuration was changed.

## Verification

- Added configuration-log regression failed before the service change and passed afterward. CustomerPlacesVerification passed 112 checks using simulated provider responses; Python diagnostic suite passed five tests with no live provider calls.
- `dotnet publish --no-restore --configuration Debug` passed, and the diagnostic script is copied to the output's `scripts` directory. Frontend TypeScript and scoped ESLint for pickup/SDK files passed. Full Expo lint did not complete and was stopped; no frontend application code changed in this follow-up.
- Live checks remain failing as described above. Passing local tests and publish do not imply live Maps availability. No real trip, configuration mutation, commit or deployment was performed.
