# Pickup route fallback

Observed Render failure: Google Compute Route Matrix returns HTTP 403 / ACCESS_DENIED. Reviewed key/project screenshots do not establish whether Compute Routes is permitted for the deployed key. No new live Google request or location upload was performed for this change.

GooglePickupRouting now tries Compute Routes only after that specific matrix response. It uses the same configured key and provider, original driver/pickup coordinates and vehicle mode. Fallback requests use TRAFFIC_UNAWARE, matching customer route calculation; the returned road duration does not include live traffic. Other matrix errors retain their prior behavior.

The first candidate establishes access before the remaining batch. The batch has the existing MaxCandidates cap, at most three concurrent requests and an eight-second shared deadline. Each candidate requires one Compute Routes request rather than one matrix element. Requests are not retried. Oversized/invalid responses and missing routes cannot produce invented ETAs. Both methods denied still produce ROUTING_UNAVAILABLE and no offer. Eligibility and dispatch ranking remain unchanged.

Validation: 54 focused tests passed. Five new behavioral cases failed before implementation. Adapter tests cover successful fallback for motorcycle/car, denied methods, other matrix errors, invalid/oversized responses, candidate/concurrency limits and caller cancellation. Local PostgreSQL pipeline tests cover matrix success, matrix denial followed by successful Compute Routes and publication of a Driver offer, and denial of both methods. Google, Redis presence and inbox are simulated; deployed Google access is not verified.

Deploy the backend and test a fresh booking. Success log: `Pickup routing used Compute Routes: Candidates=... Routes=...`. If `Pickup Compute Routes failed` also reports 403, Google access remains blocked and requires provider configuration/support; this change cannot grant permissions. No frontend build, database migration, Render paid plan or extra configuration is required.
