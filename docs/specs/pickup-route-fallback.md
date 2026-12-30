# Pickup route fallback

Goal: allow dispatch to calculate actual pickup routes with the same Google key when Compute Route Matrix returns the observed HTTP 403 / ACCESS_DENIED but Compute Routes is permitted. This does not grant Google permissions; if both methods are denied dispatch must fail without publishing an offer.

Use Compute Routes only for that specific matrix failure. Keep matrix success and other errors unchanged. Request real driver-to-pickup road distances and durations, preserving motorcycle/car modes. Never invent an ETA or bypass eligibility. Bound calls to the existing candidate limit, three concurrent requests and an eight-second fallback deadline; test the first candidate before sending the remaining requests so a denied key stops immediately. Do not retry a route request.

Plan: add failing adapter tests; implement bounded fallback; verify routing and local PostgreSQL dispatch pipeline; document deployment and remaining permission limits. No new dependencies, provider, schema or frontend changes.

Fallback uses TRAFFIC_UNAWARE, matching the customer route service; ETA is based on the returned road duration without live traffic.

Validation: `dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj --no-restore --filter "FullyQualifiedName~PickupRouting|FullyQualifiedName~DispatchRoutingTests" -p:UseSharedCompilation=false`.
