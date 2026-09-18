# Manual feature test — Commercial account registration (REMOVED 2026-09-11)

**Applies to:** nothing (feature deleted) · **Owner:** QA · **Last verified:** 2026-09-11 · **Automated evidence:** none — `tests/Pos.Commercial.Tests`, `tests/Pos.Commercial.IntegrationTests` and `tests/Pos.Commercial.E2E.Tests` were deleted with the projects.

> **REMOVED 2026-09-11.** The Pos commercial SaaS backend and its account registration journey were
> deleted with the local-first/no-cloud pivot. There is no `/account/register`, no OIDC provider and
> no PostgreSQL database, so **every case below is `BLOCKED` and must not be executed or counted as
> evidence**. Current licence-website coverage lives in
> [LICENSE-PORTAL-WEBSITE.md](LICENSE-PORTAL-WEBSITE.md), and decommissioning steps for an existing
> deployment are in [COMMERCIAL-PLATFORM.md](../../deployment/COMMERCIAL-PLATFORM.md).

## What used to be tested

Provider-owned account registration with verified email, one customer account per provider
identity, and server-side sessions for the commercial portal.

## Historic cases (do not run)

| ID | Scenario | Historic expected result | Trạng thái | Evidence / Issue |
| --- | --- | --- | --- | --- |
| CAR-01 | Happy path | Registration returned to the safe local intent with exactly one account, one provider link and one server session | BLOCKED | 2026-09-11: project deleted; no host, provider or database exists |
| CAR-02 | Invalid/boundary | External `returnUrl` returned HTTP 400 `identity.registration.invalid`; unsupported internal paths were normalized | BLOCKED | 2026-09-11: project deleted |
| CAR-03 | Disabled/unavailable | Missing database/OIDC configuration failed closed at startup | BLOCKED | 2026-09-11: project deleted |
| CAR-04 | Permission denial | Replayed callback created no second account and produced a safe failure page | BLOCKED | 2026-09-11: project deleted |
| CAR-05 | Restart/offline | Restart preserved persisted server tickets through the PostgreSQL ticket store | BLOCKED | 2026-09-11: project deleted |
| CAR-06 | Failure/retry/recovery | Provider error, bad code, invalid issuer/audience/state/nonce or timeout gave generic retry guidance with a correlation ID and no secrets | BLOCKED | 2026-09-11: project deleted |

## Cleanup

If an existing environment previously ran these tests, remove the Commercial OIDC client, secret,
redirect URI, PostgreSQL schemas and the Data Protection certificate as described in
[COMMERCIAL-PLATFORM.md](../../deployment/COMMERCIAL-PLATFORM.md). Keep the PostgreSQL backup only
for the retention period your business requires; it never contained POS sales data.
