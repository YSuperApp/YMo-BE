# Trip completion receipt and temporary platform fee

Owner approved a temporary 25% platform commission, stored directly on each existing TripFare; no configuration table/migration. On the first valid transition to Completed, ApplyCompletionFee fills missing CommissionRate (25%) and CommissionAmount, rounded to whole VND with midpoint away from zero. Existing stored commission/fee is preserved. Missing fare remains missing. Repeated completion uses existing idempotency without charging twice.

DispatchTripResponse now adds nullable exact digit strings commissionAmount and driverIncomeAmount alongside fareAmount. Net = fare − commission, matching the existing offer income rule. This exposes earned income; it does not mark payment paid, create wallet credits, settle a refund or assume missing fare/subsidy values.

Driver requires a full left-to-right swipe before POST complete; only a validated server Completed response opens a global, auth-scoped success receipt. Its sound is the supplied local MP3 at 1.5× and only plays when the success dialog appears.

Verification: 15 focused .NET completion/fare/cancellation tests passed, covering default 25%, VND rounding, existing fee/idempotency, missing amounts and 18-digit precision. Driver typecheck/lint, 37 focused unit/regression tests and isolated browser tests covered tap/partial/cancel, full swipe exactly once, error silence, success net/fee display, 1.5× nonlooping playback, keyboard adjustment and 320/390 px layouts. Production trip mutations were not exercised. Deploy BE and Driver bundle together for real receipts; no native rebuild required if ExpoAudio is already present.
