# Complete customer trip ratings

## Scope and acceptance
- Customer-owned completed cash trips with a completed assignment and confirmed payment accept one immutable 1–5 star review, optional trimmed comment up to 500 characters. Duplicate identical submissions return the saved review; different submissions return 409. No wallet or fare writes.
- Enable ratings by default once the existing rating migration is present. Rating availability must not depend on Development or the booking-creation toggle. An explicit `CustomerRatings:Enabled=false` stops new reviews but existing reviews remain visible.
- History returns optional `ratingStars` in one bounded batch query; missing rating schema must not break history/receipts. UI updates the completed card after a successful review and preserves that state after reload.
- Desktop popup and mobile page share validation, pending/error/success behavior. Prevent duplicate submission and accidental close while sending. Recover canonical saved review after a lost response.

## Implementation order
1. Backend regression tests for independent enablement, disabled readback, history summaries and HTTP authorization/validation; implement configuration/service/history changes.
2. Frontend contract tests, card synchronization, busy handling and actionable errors using existing components and API client.
3. Run focused PostgreSQL tests in isolated random databases, frontend tests/typecheck/lint, browser scenarios. Inspect configured DB read-only before considering any migration. Do not deploy or change unrelated booking/payment policies.

## Conventions and verification
Use existing EF transactions, owner filters and C# record DTOs; keep additive contracts (`int? RatingStars = null`) and existing React hooks. No new packages or schema changes.
Backend: `dotnet test tests/YMo.Driver.Tests/YMo.Driver.Tests.csproj --filter FullyQualifiedName~CustomerBookingDispatchTests`.
Frontend: `node --experimental-strip-types tests/history.test.cjs`, trip/rating tests, `npm run typecheck`, changed-file ESLint and browser fixture flows. Never log connection strings, auth tokens or customer review contents.
