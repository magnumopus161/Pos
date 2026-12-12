# LICWEB — Licence and purchase portal website

**Capability:** commercial licence portal (separate web host) · **Routes:** `/`, `/pricing`, `/download`,
`/guides/install`, `/contact`, `/account` (`/account/verify`), `/don-hang`, `/admin`, `/health/live`, plus the
machine endpoints `POST /api/payments/payos/webhook` and `GET /license/{reference}` · **Applies to:** current
development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12

The portal is now **plain HTML**: `src/Pos.Portal.Web/Html/*.html` filled by `PortalHtml`/`PortalPages`, styled by
`wwwroot/portal.css`, with no Blazor, no Unpoly, no Razor components and no client framework. Any earlier banner in this
file that mentions Shadcn, `ui.js`, Tailwind v3/v4 previews, Unpoly fragments, Hanken/ZANA/ORKOI branding or
`?portal-css=` query switches describes the retired stack and is not a test step.

## 2026-12-12 — full visual rewrite ("sổ quán") — RETEST REQUIRED

`wwwroot/portal.css` was rewritten and every template under `Html/` redesigned: new palette (paper/ink/spruce/brass),
three self-hosted type roles (EB Garamond display, Be Vietnam Pro UI, JetBrains Mono numerals), new header with skip link,
six-link nav and a four-column footer. `PortalHtml` block rendering is now a nesting-aware parser, so `<!--if-->` blocks
pair with their own `<!--endif-->`; previously nested blocks leaked between the signed-out and signed-in account states.
`aria-current` and `aria-invalid` template values became raw substitutions because escaping had emitted quoted attributes.

Business behavior, routes, prices, licence issuance and the webhook contract are unchanged. Impacted manual cases must be
re-run: **LICWEB-01, LICWEB-02, LICWEB-05, LICWEB-06, LICWEB-08, LICWEB-16, LICWEB-25** (all currently
`RETEST REQUIRED`). Automated evidence so far: `tests/Pos.Portal.Web.Tests` 59/59 fast, and the opt-in
`PortalBrowserLicenseTests` journey (real Edge, 320/390/1440 px, no horizontal scroll, passwordless sign-in, admin
reconciliation, licence download) passes; that is not a substitute for the manual rows.

## How to use this checklist

1. Record build/commit, environment, host and time in the table below.
2. Run the cases in order and record `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.
3. On a failure, put the issue and redacted evidence on that row.
4. Record the **test order reference** used for each case so it can be reconciled with the provider or the bank.

| Build/commit | Environment | Host | Tester | Date/time |
|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ |

## Scope

Public marketing and purchase pages, the passwordless account and subscription flow, order lookup and licence download,
the operator admin page, the PayOS webhook, and the compatibility of the issued `.bblicense` with the desktop POS. Out of
scope: changing entitlements/defaults, real customer data, and any GA claim.

## Prerequisites

- The host runs `src/Pos.Portal.Web` with `POS_LICENSE_PRIVATE_KEY_PEM`, `POS_PORTAL_ADMIN_TOKEN`, `POS_PORTAL_DATA_DIR`
  and the payment configuration (`POS_PAYMENT_PROVIDER=payos` plus its three keys, or `manual`).
- A test P-256 key pair (never the production key) and a test POS install whose `POS_LICENSE_PUBLIC_KEY_PEM` points at the
  test public key.
- A sandbox PayOS account able to replay a webhook, or `POS_PORTAL_ADMIN_TOKEN` edit rights for the `manual` mode.
- A browser at 320/390/1024/1440 px, an accessibility checker, and `curl` for the webhook cases.
- A test data directory you can back up and restore without touching a real customer.

## Test data

| Item | Value |
|---|---|
| Plans | the four `Portal.SubscriptionPrices` packages, monthly and yearly |
| Account | synthetic email on a mailbox you control |
| Order | sandbox order with a synthetic buyer name/phone/store |
| Keys | test key pair only; never paste production secrets |

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| LICWEB-01 | Happy path — public pages | Open `/`, `/pricing`, `/download`, `/guides/install`, `/contact` at 320/390/1024/1440. | All render from the static templates with the shared shell, no layout break, no horizontal scroll, and prices come from configuration (none hardcoded in HTML). | RETEST REQUIRED | — |
| LICWEB-02 | Happy path — navigation | Walk `/` → `/pricing` → `/download` → `/` with links, browser back/forward, refresh and new tab. | Every hop works without a client framework; `/portal` redirects to `/pricing`; no dead link. | RETEST REQUIRED | — |
| LICWEB-03 | Happy path — passwordless account | Register with a synthetic email, open the one-use link, confirm, sign in, sign out, and reuse the old link. | The account keeps its chosen plan; the link is single-use; the reused link reports invalid-link; the cookie session ends on sign out. | RETEST REQUIRED | — |
| LICWEB-04 | Happy path — subscription payment | Pay a monthly and a yearly period through sandbox PayOS for the exact amount, with a webhook replay from the dashboard. | Exactly one order and one licence; the paid order shows a download link; a replayed webhook changes nothing. | RETEST REQUIRED | — |
| LICWEB-05 | Invalid/boundary — forms | Submit with an empty name, a 1-character name, an invalid phone, an unknown reference, a short reference (under 4 characters) and an over-long field. | Each is refused with the field marked and its message directly below the control; the page re-renders instead of redirecting and keeps the entered values. | RETEST REQUIRED | — |
| LICWEB-06 | Invalid/boundary — viewport and zoom | 320/390 px narrow, 200% zoom at 1024 px, reduced motion, and JavaScript disabled. | Content and controls stay reachable; native form posts still work with JS off; nothing overlaps the header or footer. | RETEST REQUIRED | — |
| LICWEB-07 | Disabled/unavailable | Start the host with `POS_LICENSE_PRIVATE_KEY_PEM` missing, then with the payment provider unset. | The host refuses to start (or reports unavailable) instead of issuing unusable licences; no order can be paid while payment is unconfigured. | RETEST REQUIRED | — |
| LICWEB-08 | Permission denial | Open `/admin` without the admin token and with a wrong token; look up an order with the wrong phone. | Admin refuses with `Mã quản trị không đúng.`; the wrong-phone lookup reports no match and leaks nothing. | RETEST REQUIRED | — |
| LICWEB-09 | Failure/retry/recovery — webhook | Send the same webhook twice, then with a bad signature, a changed body and a missing signature. | Only the first is applied; the rest are refused without changing the order state. | RETEST REQUIRED | — |
| LICWEB-10 | Failure/retry/recovery — interruption | Stop the host while a buyer is mid-payment, restart, then let the webhook arrive. | The order settles after restart; the buyer is never asked to pay twice; the confirmation reflects the final state. | RETEST REQUIRED | — |
| LICWEB-11 | Failure/retry/recovery — provider error | Invalidate the provider credentials, try to pay, then restore them and retry. | The failure is reported to the buyer, the order stays unpaid, and the restored retry settles once. | RETEST REQUIRED | — |
| LICWEB-12 | Persistence/restart | Restart the host unchanged and re-open an account, an order and a licence download. | Account, order and issued licence survive; the download link still works for a paid order. | RETEST REQUIRED | — |
| LICWEB-13 | Operator reconciliation (`manual` mode) | Create an order, transfer manually, then confirm it from `/admin` (`confirm:<reference>`) and also refresh the page. | The order is marked paid and the licence issued once; the signer public key and webhook URL are shown on success; an unknown reference reports not found. | RETEST REQUIRED | — |
| LICWEB-14 | Boundary data | Send a webhook for an unknown order code, for a wrong amount and for a cancelled order. | Refused with no licence issued and no state change. | RETEST REQUIRED | — |
| LICWEB-15 | Safe content | Search the HTML, CSS/JS assets and logs for secrets, tokens, private keys, internal endpoints and customer PII. | Nothing found; only the data-protection and configuration references appear. | RETEST REQUIRED | — |
| LICWEB-16 | Accessibility | Keyboard-only run of the whole header/nav, forms, dialogs and downloads; screen reader on the same paths. | Visible focus everywhere, a working skip link, real labels bound by `for`/`id`, and an announced error per field. | RETEST REQUIRED | — |
| LICWEB-17 | Downstream — POS import | Import the issued `.bblicense` into the test POS, then check the licensed plan and module gates. | The payload, modules and dates verify with the app's own verifier; the plan matches the purchase. | RETEST REQUIRED | — |
| LICWEB-18 | Seller backup/restore | Back up `POS_PORTAL_DATA_DIR`, restore it into a fresh directory and reopen account/order pages. | Orders, licences and account state come back; no duplicate licence is issued. | RETEST REQUIRED | — |
| LICWEB-19 | Clean profile rehearsal | Repeat LICWEB-01/03/04/17 on a clean machine/profile with only documented steps. | A non-author completes the flow without undocumented steps. | NOT RUN | No independent clean-host rehearsal yet. |
| LICWEB-20 | Cleanup | Delete test `.bblicense` files, screenshots and test orders (never a production database) and restore the payment mode. | No test artefact or synthetic order remains. | RETEST REQUIRED | — |
| LICWEB-21 | Account/session | Verify email, sign in from a second browser, let the session expire, and sign out from one browser. | Sessions are independent, expiry forces re-verification, sign-out invalidates the cookie. | RETEST REQUIRED | — |
| LICWEB-22 | Period payment | Pay a monthly then yearly period with the exact price, replay both webhooks, then try a straddling period. | Each period produces one licence with the right end date; a straddling or duplicate period is refused. | RETEST REQUIRED | — |
| LICWEB-23 | POS entitlement | Download the signed period licence, import it into a fresh POS install and check that an expired period does not block selling (enforcement removed 2026-10-27). | The licence verifies and displays; an expired licence shows its state but blocks no operation, as designed. | RETEST REQUIRED | — |
| LICWEB-24 | Deployment/migration | Back up the old database, open it with the current host version, and roll back the binary while keeping the data. | The schema migrates forward, no order is lost, and the rollback still reads its own data. | RETEST REQUIRED | — |
| LICWEB-25 | No-sale / after-sales posture | Confirm `/pricing` is reachable and `/portal` redirects there; check the footer lookup link and that no "trial" or "already on the Store" claim appears. | No sale is promised that the product cannot deliver; the old-order lookup stays available. | RETEST REQUIRED | — |
| LICWEB-26 | Price configuration | Give `Portal.SubscriptionPrices` four complete packages, then remove one and make one negative. | Prices render from configuration for all four; a missing package or a negative price refuses start-up. | RETEST REQUIRED | — |

## Related impact

- The portal stores **licence order data only**: plan, buyer name/phone/email, store name, payment state and the issued
  licence content. Any other personal data found there is a defect.
- One host equals one SQLite database; multi-host deployment is unsupported.
- A licence change never rewrites the POS database; the desktop only reads the imported file.

## Cleanup

Delete test `.bblicense` files and screenshots from the tester machine, mark or remove synthetic orders from `/admin` per
the seller's process (never delete a production database), and restore the payment mode and prices.

## Automated test mapping

- `tests/Pos.Portal.Web.Tests/PortalOrderTests.cs`: prices always from the catalogue, buyer-data normalisation, refusal on
  missing/invalid data.
- `tests/Pos.Portal.Web.Tests/PortalLicenseCompatibilityTests.cs`: a portal-signed licence is accepted by
  `SignedEnvelopeVerifier` and `LicensePolicy`.
- `tests/Pos.Portal.Web.Tests/PayOsSignatureTests.cs`: HMAC-SHA256 request/webhook signature, tamper/wrong-key/missing
  signature refusal.
- `tests/Pos.Portal.Web.Tests/LicensePortalContractTests.cs`: plain-HTML route coverage, real `for`/`id` labels, no
  hardcoded prices, no secrets or internal endpoints, no `@page`/`blazor`/`unpoly` in templates.
- `tests/Pos.Portal.Web.Tests/PortalArchitectureTests.cs`: the portal stays independent of `Pos.Core`/`Pos.Data`.
- `tests/Pos.Core.Tests/PortalPricingTests.cs`: no drift between `PortalPlanCatalog` and `Pos.Core.LicensePlans`.
- Browser E2E (`POS_RUN_PORTAL_E2E=1`) exists but needs a published-layout run; without the opt-in it is **not run**.

## Manual evidence

| Failing/blocked case | Redacted screenshot or log | Issue | Retest result |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

Approver: ____ · Signature: ____

## Known limitations

- Device reset and plan changes are handled manually; this guide does not certify the commercial process.
- No real production payment, no TLS/production-host test, and no independent clean-host rehearsal: LICWEB-19 is `NOT RUN`.
- Automated tests use a fake gateway and PayOS sandbox contracts; they do not prove money reaching the account.
- The pages have not been reviewed in a browser since the plain-HTML rewrite; the browser E2E needs a published-layout run.
