# Customer Places lookup

POST /api/customer/places/autocomplete accepts query (2..200 characters) and UUID sessionToken. Returns suggestions [{placeId,label}].
POST /api/customer/places/details accepts placeId and the same sessionToken. Returns {placeId,address,latitude,longitude}.
POST /api/customer/places/reverse requires latitude and longitude. Returns {location: object|null}; zero results is null.

Public Guest/Customer lookups; no customer/session creation or database access. Default OFF. Enable only after live provider validation and owner approval: CustomerPlaces__Enabled=true. Key is CustomerPlaces__ApiKey, falling back to existing Dispatch__GoogleRoutesApiKey. Never expose the server key through EXPO_PUBLIC variables.

Defaults: CustomerPlaces__RequestsPerMinute=60, CustomerPlaces__RequestsPerDay=200. Budget is shared in one process and resets on restart, not a distributed or account financial cap. No automatic retry; fixed HTTPS provider hosts, six-second deadline including body, response bound128KiB, request metadata bound4KiB, no HTTP client logging. Places Details field mask is id,formattedAddress,location. Search uses Vietnamese language and Vietnam region.

Errors:400 invalid input,429 budget/provider limit,503 disabled/provider unavailable. Responses are no-store. No raw upstream message/key is returned. Consumer must handle503 and manual entry without inventing coordinates.

Verification: run dotnet run --project tests/CustomerPlacesVerification/CustomerPlacesVerification.csproj. Uses fake provider transport and real localhost HTTP, no Google requests/DB. Live Google remains REQUEST_DENIED at this checkpoint; registration must stay disabled on Render. Rollback: leave Enabled=false or revert the CustomerPlaces registration/module. Driver/Vehicle/Wallet/DbContext/migrations are unchanged by this feature.

Render activation checkpoint: owner approved enabling Places and reusing the existing BE key through dedicated CustomerPlaces__ApiKey. CustomerPlaces__Enabled=true saved on service srv-dcktv0ifngtc739c1agg, deployment dep-dclm4luc6qcc73dpuieg Live. Initial runtime reverse/autocomplete returned sanitized503. Private operational logs now emit only whitelisted Operation/Category/HttpStatus, never messages, metadata, key, URL, IP, coordinates or addresses. SOURCE_IP_BLOCKED / SOURCE_NOT_ALLOWED identify rejected origins; API_NOT_ALLOWED / API_DISABLED identify service restrictions; do not infer one from a generic503. Functional calls remain bounded/no retry.102 provider/HTTP/log-privacy checks PASS.
