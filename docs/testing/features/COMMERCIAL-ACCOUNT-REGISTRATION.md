# Manual feature test — Commercial account registration

**Applies to:** Commercial Platform Story 1.1 development build · **Owner:** QA · **Last verified:** 2026-09-10 · **Automated evidence:** `dotnet test tests/Pos.Commercial.Tests/Pos.Commercial.Tests.csproj -c Release`; PostgreSQL integration and Playwright E2E require Docker/Testcontainers or an approved external PostgreSQL test host.

Use only synthetic identities such as `owner@example.vn`. Never capture real provider tokens, authorization codes, email addresses or customer PII in screenshots, logs or attachments.

## Prerequisites

- .NET SDK `10.0.303` from `global.json`.
- PostgreSQL 18-compatible test database, normally through Testcontainers/Docker.
- Commercial Web configured with `POS_COMMERCIAL_DATABASE` and `Commercial:Oidc:*` test-provider settings.
- Browser capable of 320px, 390px, 1024px and 1440px viewport checks.

## Happy path

1. Start Commercial Web against an empty test database.
2. Open `/account/register?returnUrl=%2Ffit%2Fresume`.
3. Confirm Vietnamese copy explains provider-owned registration and no password storage.
4. Tab to **Tiếp tục đăng ký an toàn** and press Enter.
5. Complete test-provider registration with `email_verified=true`.
6. Verify redirect to `/fit/resume`, exactly one Customer Account, one provider link, one server session, and only the `__Host-bb-commercial` HttpOnly/Secure/SameSite=Lax cookie reaches the browser.
7. Replay the same callback URL; verify no second account/link and a safe failure page.

## Invalid, boundary and recovery cases

- External return URL (`https://evil.example`) returns HTTP 400 with code `identity.registration.invalid` and creates no privileged session.
- Unsupported internal return URL such as `/admin` is rejected or normalized to the safe portal according to the current allowlist.
- Unverified provider identity displays verification guidance and creates no privileged session.
- Provider error, bad/replayed code, invalid issuer/audience/state/nonce or timeout displays generic retry guidance with a correlation ID and no secret values.
- Provider outage remains retryable; only the safe local return intent may be preserved.
- Restart the app after a successful run and verify persisted server-ticket behavior with the same PostgreSQL/Data Protection key ring.

## Accessibility and responsive checks

- Keyboard-only operation reaches and activates the submit button.
- Screen-reader landmarks/headings identify the registration and failure states.
- No serious/critical axe violations on registration pages.
- 320px and 390px layouts do not horizontally scroll.
- 1024px layout at 200% zoom does not horizontally scroll.
- Reduced-motion mode does not depend on animation for state changes.

## Downstream and audit effects

- Later Organization, trial, offer and payment features must treat the account as authenticated only through server-resolved session state.
- Security events contain account ID, event type, UTC time and correlation ID; they must not contain raw claims, codes or tokens.
- No payment, license, invoice, hardware, desktop POS, backup/restore or local order data is changed by this story.
