# G5 booking fixture (DEV CI only)

The driver and bookings are synthetic, automatically seeded in a fresh randomly named PostgreSQL database on the CI runner. The existing test session harness uses in-memory presence, inbox and events and a test-only face verifier; the driver fixture is not a hosted login account. No Neon/Render/Redis/Mailtrap or live credentials are used. The random test database is automatically dropped by the existing fixture. The CI workflow has read-only repository permissions and no release jobs. No runtime behavior, schema, Driver/Admin or environment flags change.

Expected coverage:
- canonical D-012 issuer with two independent synthetic subjects; wrong issuer and cross-user quote rejected;
- synthetic driver location/offer/accept/arrival/in-progress, fresh tracking, cash completion; retry idempotency, single fee in isolated ledger, owner-scoped receipt/history;
- existing regression tests check fresh assigned location and no position leak after reassignment, legacy payment state, history pagination and isolation.

**Do not seed this fixture into hosted DEV.** Current shared dispatch matches eligible online drivers by location and vehicle, not by a dedicated rider/driver test pair. The existing demo seeder only creates an offline driver, and a hosted booking can create driver notifications and financial ledger entries. An actual hosted booking requires a verified isolated dispatch lane or a separate service/database. No real trip/payment, no fake biometric verification in the hosted service, and no hosted G5 PASS from this CI evidence alone. Keep G4 as the prerequisite for any candidate merge/deploy; do not relax the G5 gates.
