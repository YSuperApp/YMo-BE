# Customer trip ratings backend

- Ratings default to enabled and are independent of Development/booking-creation configuration. Existing `CustomerRatings:Enabled=false` deployment overrides still stop submissions. The existing `20261226031711_CustomerTripRatings` migration must be applied; startup does not automatically migrate production.
- Corrected `CreateCustomerRatingInput.Stars` validation metadata: JSON-required belongs to the property, range validation belongs to the record constructor parameter. The old declaration caused HTTP 500 during model validation.
- Existing owner-only, paid/completed cash-trip eligibility, immutable review, idempotent duplicate handling and transactional driver-rating aggregation remain. Review submission does not write fare/payment/wallet state.
- Disabling new submissions preserves existing review readback. History now exposes additive nullable `ratingStars`, fetched in one batch for the owned completed/paid rows on the current page. Missing rating schema safely yields no review metadata.
- Regression coverage includes default enablement, disabled readback, owner-scoped history, Production HTTP authentication/authorization, invalid input, success, no-store responses, duplicate/conflicting submission, concurrency and legacy aggregate precision. Migration tests now preserve all current successor migrations rather than assuming a fixed historical list.

Validation: 30 focused customer booking/rating and rating-migration tests passed, including a real HTTP host in Production. Tests use isolated random PostgreSQL databases. No configured application database or deployed service was changed. Frontend still needs to consume `ratingStars` and synchronize card state after submission as described in the feature spec.

Broader legacy `DriverRatingTests` currently fail after their historical migration test downgrades the shared fixture below the current profile schema (`PhoneNumber` missing); this is separate from the focused customer rating suite.
