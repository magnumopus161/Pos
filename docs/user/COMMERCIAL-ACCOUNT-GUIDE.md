# Licence portal — customer and operator guide

**Applies to:** `src/Pos.Portal.Web` (the separate public website) · **Owner:** Customer Success / Training · **Last
verified:** 2026-12-12 · **Automated evidence:** `tests/Pos.Portal.Web.Tests` (56 passing; one opt-in browser E2E needs
`POS_RUN_PORTAL_E2E=1`), `tests/Pos.Core.Tests` `PortalPricingTests`, `dotnet build src/Pos.Portal.Web/Pos.Portal.Web.csproj`.
The manual checklist lives in [`../testing/features/LICENSE-PORTAL-WEBSITE.md`](../testing/features/LICENSE-PORTAL-WEBSITE.md).

## Purpose

The website shows the price catalogue and sells an ORKOI licence. A buyer creates the order, pays, and downloads the
`.bblicense` file; the seller only opens `/admin` to confirm a payment or re-serve a link. **Shop data never reaches the
site:** it holds accounts, orders, payments and issued licences only, with no dashboard, no sales data, no menu, no stock
and no customer records.

## Pages

| Path | Content |
|---|---|
| `/` | What the product is, the four plans, the download and support entry points |
| `/pricing` | Monthly/yearly price toggle, plan comparison, first-year setup packages |
| `/download` | Windows requirements and how to obtain the installer and `.bblicense` |
| `/guides/install` | Install, activate the licence, enter the shop identity, configure backup, run a test shift |
| `/contact` | What to send to support and what must never be shared |
| `/account` | Sign in with an e-mail link, buy a plan, see the current subscription and licences |
| `/account/verify` | One-time link confirmation target |
| `/don-hang` | Order lookup by order reference + phone: status and `.bblicense` download |
| `/admin` | **Operator only:** confirm a bank transfer, re-serve a licence, read the public verifier key and the payment webhook URL |
| `/health/live` | Host liveness probe for deployment monitoring |

`/admin` compares the submitted token with `POS_PORTAL_ADMIN_TOKEN`; with no token configured the page always refuses.
`/design-options` and `/concept/{slug}` are internal design previews, not customer pages.

## Customer flow

1. Open `/pricing`, choose a plan. The site publishes the prices from `PortalPlanCatalog`, and `PortalPricingTests`
   fails if they drift from the in-app catalogue.
2. Open `/account` and request a sign-in link. With SMTP configured the link arrives by e-mail; without it the page says
   e-mail is unavailable and the order cannot be completed.
3. Choose the plan, submit the order, pay through PayOS (or by bank transfer when the manual provider is configured).
   The subscription pilot is **off by default**, so a production site shows the catalogue only until the operator
   enables it.
4. The licence is issued when the payment is confirmed — by a verified PayOS webhook or, for a transfer, by the operator
   on `/admin`. The customer then sees the download link on `/account`, and `/don-hang` re-serves it from
   reference + phone.
5. Import the `.bblicense` on the POS: **Kiểm tra thiết bị** → import licence. As of 2026-10-27 a licence is verified and
   displayed but does not gate sales (see [`../deployment/CONFIGURATION.md`](../deployment/CONFIGURATION.md)).

## Operator flow

1. Open `/admin`, paste the operator token, submit.
2. Recent orders show reference, plan, amount, buyer contact, state and the payment provider's reference.
3. For a bank transfer, check the amount and reference in the bank statement, then press the confirm action for that
   order. The page reports either `Đơn {ref} đã được xác nhận và license đã phát hành.` or `Không tìm thấy đơn {ref}.`.
4. Copy the payer-facing licence link from the row when a customer lost the e-mail.
5. The same page prints the public verifier key and the PayOS webhook URL — the two values the payment configuration needs.

## Boundary and safety rules

- The site must not be given POS sales data, cash figures, menu or stock, and the POS must never depend on the site to
  keep selling.
- Payment confirmation comes from a signature-verified provider webhook or an operator decision — never from a browser
  redirect, a screenshot, or a button the buyer presses.
- Never paste credentials, buyer tax codes or personal data into a support ticket or a screenshot. The site stores only
  the fields listed above.
- Hosting, key custody, webhook registration and backup are covered in
  [`../deployment/LICENSE-PORTAL-HOSTING.md`](../deployment/LICENSE-PORTAL-HOSTING.md).

## Status

The customer-facing pages, order lookup, account sign-in link, admin confirmation and licence download are implemented
and covered by the automated suites above. Still **not** verified: live PayOS and SMTP against a real account, a buyer
installing the licence on a clean machine end to end, and a visual review of every page after the plain-HTML rewrite
(only `/` and `/pricing` have been inspected in a browser).
