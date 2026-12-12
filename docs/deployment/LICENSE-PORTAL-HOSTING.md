# Hosting and operating the Pos licence website

**2026-09-26 HTML reference layout follow-up:** Portal-only global colors now use #1d4ed8 royal blue with white/slate surfaces; header is sticky and gains Windows/plan CTAs at wide viewport, footer compact, home terminal remains noninteractive sample. Deploy matching Portal DLL, `portal-site.css`, Hanken/JetBrains WOFF2 and licence files in the static-asset tree; backup DB/config/Data Protection keys, restart host, invalidate client cache. Verify 320/390/1440, 200% zoom, all routes/old downloads and JS-off behavior; rollback assets + DLL together without changing paid orders. No configuration/schema/installer/payment/licence/desktop change. Release opt-in Portal suite 57/57 incl Edge, independent HTTPS/Store/keyboard/manual UAT NOT RUN. LICWEB-01/02/06/16/21/25/26 and US20-01/04/05 RETEST REQUIRED. Owner Deployment/Product, schema 1.

**2026-09-26 home/pricing follow-up:** `/pricing` no longer repeats Store/Google/contact actions; only `/` and `/download` show Store controls. The home terminal is explicitly sample data, not a live connection. Back up Portal DB/config and current assets, deploy matched Portal DLL/CSS, restart, and smoke-test pricing plan CTAs, 320/390/1440 terminal and footer, pilot OFF/ON and historical downloads. Roll back DLL/CSS without reverting paid orders. No new setting/secret/schema/installer/licence/payment or desktop change. Release targeted tests 7/7 and opt-in Edge browser 1/1; independent HTTPS/keyboard/zoom/Store UAT NOT RUN. LICWEB-01/02/26 and US20-01/04/05 remain RETEST REQUIRED. Owner: Deployment/Product.

**2026-09-26 Hanken/Store home:** Back up Portal DB/config and current binary/static assets; deploy DLL, `portal-site.css` and `fonts/HankenGrotesk-*.woff2` as one set and restart host. The Windows button opens a Store *search* protocol (`ms-windows-store://search/?query=ORKOI`), NOT an app listing or install; Google Play is disabled with no URL until Android ships. Verify Store handoff on Windows manually, the 320/390/1440 layout and pilot OFF/ON on HTTPS; keep old licence/PayOS endpoints working. Roll back matching DLL/CSS/fonts only, not paid-order data. No env/config key, schema, payment, secret, licence, installer, POS backup path or desktop binary change. Portal Edge 1/1 and targeted contracts 7/7; independent Store/HTTPS/assistive UAT NOT RUN. LICWEB-01/02/06/16/21/25/26, US20-01/04/05 RETEST REQUIRED. Owner: Deployment/Product.

**2026-09-25 UI-wide Shadcn navigation change:** Portal header/footer menus now render library `NavigationMenu*` list/link markup. Roll out Portal DLL/CSS/static assets as a matching set after database/config/key backup; restart host and inspect 320/390/1440 menu, keyboard focus, public GET fragment and full account/old-download navigation. Roll back binary/assets together without reverting paid orders. No new config/schema/secret/provider/installer change. Release Portal opt-in Edge 57/57; manual HTTPS/SMTP/PayOS NOT RUN, LICWEB-01/02/06/16/21/25/26 + US20-01/04/05 RETEST REQUIRED.

**2026-09-25 ORKOI Unpoly/Shadcn rollout:** Portal adds the pinned `Unpoly.Blazor` 0.1.0 runtime to the existing Shadcn library. Serve its static `_content/Unpoly.Blazor/*` assets and `_content/Unpoly.Blazor.Shadcn/ui.js` through the existing mapped static assets; do not remove/rename `#main-content` in the layout, or the public GET fragment target breaks. Only marked home/pricing/download/contact/install links swap fragments; account, email verification, payment/renewal, old lookup/admin POST and paid licence file downloads retain native redirects/antiforgery. Back up Portal DB/config/Data Protection keys and current DLL/assets, deploy matching new binaries/static assets together, restart host, smoke-test home→pricing→home, account POST/login/logout and historic paid download. For failure, restore matching binary/assets, keep DB and reconcile provider orders before retry. No new configuration or provider setting, schema, desktop binary, installer, backup format or secret. Owner Deployment; Release Edge synthetic 57/57, HTTPS/CSP/JS-off/independent manual NOT RUN; LICWEB-01/02/06/16/21/25/26 and US20-01/04/05 RETEST REQUIRED.

**2026-09-25 ORKOI portal-only rebrand:** Public website title, typography-led blue/white editorial hero, account/plan labels and help copy now say ORKOI. Historical licence edition codes, stored order snapshots, MSIX product identity/publisher and POS data paths are unchanged; do not rename issued licence files or signers as part of this UI deployment. Back up Portal DB/config/static assets, deploy the matching DLL and `portal-site.css`, restart host, verify home/pricing/account, old downloads and 301 `/portal` at 320/390/1440 and zoom/keyboard on HTTPS. If wrong, restore matching DLL/CSS, preserve paid DB and reconcile pending provider orders before further changes. No new configuration, secret, schema, licence contract, payment behavior or installer change. Portal Release + opt-in Edge 56/56, Core pricing/docs 5/5 (synthetic); manual/release independent UAT NOT RUN; owner Deployment/Product. The ZANA notes below are prior-candidate history.

**2026-09-24 ZANA/passwordless rollout:** Deploy Portal DLL, `portal-site.css` and locally served `fonts.css`/font files together. Public branding is ZANA; historical licence plan identifiers/order names, MSIX identity and signing publisher stay unchanged. Existing owners request one-use 15-minute email links; signup is pilot-gated. Require HTTPS plus tested STARTTLS mail before enabling pilot. POST confirmation uses `/account/confirm-link`, not the Razor GET route `/account/verify`; reverse proxy must forward both and keep cookie/Data Protection keys persistent. `/guides/backup` returns permanent redirect to `/guides/install`; POS backup procedure is unchanged. Validate redirect, font asset HTTP 200 and complete link consumption behind public HTTPS. Rollback to the previous approved Portal build with its matching CSS; keep SQLite/key files intact. No new env keys, installer changes or POS schema. Synthetic browser 55/55; real SMTP, PayOS and independent deployment dry-run NOT RUN.

**2026-09-25 Portal KISS UI deployment:** Back up the Portal SQLite data and configuration; deploy the Portal DLL, `portal-site.css` and existing static assets together, then restart. The home page no longer duplicates plan cards; `/pricing` is the sole 4-plan/17-feature comparison, `/portal` redirects permanently to `/pricing`. Keep `/guides/install`, `/don-hang`, `/account/verify`, `/admin`, `/error`, historical download and webhook routes. Header links: pricing, download/install, support and account (including existing owners while pilot off). No new config key, secret, schema, payment behavior, desktop installer or POS data path; only route presentation and a permanent redirect changed. Check public host with pilot on/off, existing-owner access, legacy lookup/download, redirect, keyboard/zoom and 320/390/1440 scrolling after deploy. A rollback must restore matching DLL/CSS without rolling back paid-order data; browser caches of the permanent redirect may persist. Release Portal tests 56/56 with opt-in Edge loopback; independent HTTPS/SMTP/PayOS/device UAT NOT RUN. Owner: Deployment/Product.

**Applies to:** `src/Pos.Portal.Web` (current development build) · **Schema:** existing SQLite orders, three additive columns in subscription prototype · **Owner:** Deployment · **Last verified:** 2026-09-24
**Evidence:** `dotnet build src/Pos.Portal.Web/Pos.Portal.Web.csproj`, `dotnet test tests/Pos.Portal.Web.Tests/Pos.Portal.Web.Tests.csproj`, `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --filter PortalPricingTests`, and the checkout/issue/download rehearsal recorded in [LICENSE-PORTAL-WEBSITE.md](../testing/features/LICENSE-PORTAL-WEBSITE.md).

This document covers the **vendor side**: the website that sells Pos licences. It is not part of a customer installation, and no customer POS machine depends on it to keep selling.

**2026-09-24 Portal UI and subscription price update:** deploy `wwwroot/portal-site.css` with the Portal build; its `html/body` scroll override is required because the POS WebView theme disables document scroll. Header/hero use a blue/cloud-white palette inspired by the provided reference (no third-party logo/assets). Historical UI (superseded): `/` and `/pricing` shared four pricing cards with 16 Có/Không feature rows; they omit legacy store/device limits (subscription limits TBD) and list monthly/yearly prices loaded at startup from `Portal.SubscriptionPrices` in `appsettings.json`, or standard `Portal__SubscriptionPrices__...` environment overrides; see [CONFIGURATION.md](CONFIGURATION.md). Restrict price-file write access; backup the last approved file, edit all four pairs, restart, verify display and an isolated test order/amount before taking new orders. A missing/invalid partial schedule fails startup; an already created order retains its quoted amount for verified webhook settlement after a price change. The subscription signup/checkout pilot remains **off** by default. Pricing cards link to `/account?plan=...` with the selected plan; the account page clearly blocks registration/new orders/transfers when disabled. With the pilot enabled and verified email/session, the choice persists through login and the account's PayOS checkout still requires a deliberate submission. Do not turn on payment while POS entitlements/provider UAT are incomplete. Guest `/portal` no longer takes new one-time orders and `PortalCheckoutService.PurchaseAsync` was removed. Historical `/don-hang`/`/license/{reference}` remain to download already issued files and reconcile pending old orders; do not delete old order data or signing keys. The subscription pilot and POS tier entitlement are still not production-ready. Check `/`, `/pricing`, `/portal`, `/account`, `/portal-site.css` (HTTP 200), vertical scrolling and 320/390/1440 widths after redeploy. No new credential, database schema or POS installation/backup-path change. On rollback restore the previous approved config + Portal build, keeping SQLite intact; never overwrite paid orders with an old backup. Owner: Deployment; independent clean-profile/HTTPS rehearsal remains NOT RUN.

**2026-09-25 first-year quote update:** deploy `Portal.ImplementationPackages` prices with the Portal build and restart host; `/pricing` displays service-only quotes and `/` links to them. No schema, secret, desktop binary, licence checkout amount, or backup-format change; preflight existing portal order DB backup and check current subscription price config, then deploy website/static CSS/appsettings together. Roll back website/CSS/config together if a quote or responsive layout is wrong; existing paid/pending order snapshots remain unchanged. Verify pilot off, contact-only CTA and year-two renewal copy at 320/390/1440 before exposing publicly. Independent clean-host UAT and contract/VAT review NOT RUN.

**2026-09-25 segment copy update:** deploy the Portal DLL together with existing assets; home and pricing clarify Windows-only cashier, no phone/tablet offline cashier, connectivity requirement for PayOS and no automatic soundbox reconciliation. No config keys, schema, secret, desktop binary, POS permissions, backup path or rollback compatibility change; preflight existing Portal DB/config backup, then verify copy and navigation at 320/390/1440 on the deployed host. Roll back Portal DLL/assets together if wrong; do not roll back paid-order DB. Focused loopback Edge browser 1/1 and Portal compatibility 20/20; independent HTTPS/manual mobile review NOT RUN. Source of segment/fulfilment plan: [SMALL-FNB-GO-TO-MARKET.md](../product/SMALL-FNB-GO-TO-MARKET.md). Owner: Deployment/Product.

## What the website is

One project, one process, one SQLite file. It has no external database or vendor cloud dashboard and never receives POS sales data. Experimental local account endpoints exist but subscription signup/checkout are disabled by default (`POS_PORTAL_SUBSCRIPTION_PILOT`); do not enable in production. **Subscription prototype is NOT enabled:** order columns `AccountId`, `SubscriptionId`, `BillingPeriod` are additive and default empty; internal account storage, a non-public signer and transactional renewal ledger exist, SMTP STARTTLS, cookie session, checkout form and session-scoped download now exist behind the pilot gate. Login/logout cookie and anonymous download denial passed browser E2E; SMTP delivery, paid-period browser download, live PayOS, POS action gate and independent deployment are still NOT RUN. Do not create subscription-tagged orders manually: legacy manual confirmation/SQL mark-paid reject them; verified-account PayOS notifications can issue signed periods, but the pilot signup/checkout/download paths are not production-approved. Internal period retrieval is owner-scoped and verified-account-only; never accept an account ID from the browser. A fast webhook cannot be overwritten by a late checkout URL response. If link creation fails, one pending order per subscription blocks a new attempt until the existing order has been reconciled; never double-charge.

| Concern | Where it lives |
|---|---|
| Public pages, configured subscription prices and feature rows | `src/Pos.Portal.Web/Components/Pages`, `Components/SubscriptionPricingCards.razor`, `SubscriptionFeatureLabels.cs`, `PortalSubscriptionPriceSchedule.cs`; `PortalPlanCatalog.cs` supplies legacy identity/limits only to existing-order and signer paths |
| Pilot account checkout, historical order state and licence issuance | `PortalCheckout.cs`, `PortalOrders.cs`, `PortalLicensing.cs` (no new guest one-time purchase form) |
| Payment gateway | `PortalPayments.cs` (`manual` bank transfer or PayOS) |
| Machine endpoints | `PortalEndpoints.cs` — `POST /api/payments/payos/webhook`, `GET /license/{reference}` |
| Orders it owns | `<POS_PORTAL_DATA_DIR>/portal-orders.db3` — package, buyer contact, payment state, issued licence |
| Operator page | `/admin` (unlocked with `POS_PORTAL_ADMIN_TOKEN`) |

## Subscription prototype deployment/rollback (NOT GA)

Before deploying a portal build that introduces the three order columns and `portal_accounts`/`subscription_periods` tables, stop the portal and make a consistent copy of `<POS_PORTAL_DATA_DIR>/portal-orders.db3` including any `-wal`/`-shm` files; restrict backup access (buyer PII). On isolated staging, open the existing database with the candidate (SQLite-net `CreateTableAsync` adds missing columns), confirm legacy unpaid/paid/download and PayOS webhook still work, then restart and repeat. Do not enable subscription billing or create tagged rows. For rollback stop the new process first and restore the **consistent pre-upgrade copy** only if no new orders were accepted; otherwise coordinate provider reconciliation and preserve new orders before reverting. Synthetic pre-column SQLite schema migration was tested in `subscription-schema-compat-first.trx` (legacy `POS-LEGACY` row still readable, optional fields empty). Schema migration/backward compatibility on a **real deployed** database and independent dry-run are NOT RUN. New portal-only `POS_PORTAL_SUBSCRIPTION_PILOT` and `POS_PORTAL_SMTP_*` settings are documented in CONFIGURATION.md; persistent cookie Data Protection keys under `<POS_PORTAL_DATA_DIR>/data-protection-keys` must survive restart and be backed up securely. No Windows desktop migration in this slice. Account password hashes and emails are sensitive: restrict backups. Do not expose signup until trusted email delivery, session/CSRF/rate-limit and recovery are in place.

## Prerequisites

- .NET 11 runtime on the host (Windows or Linux).
- A public HTTPS address for the site. Put it behind IIS, nginx or Caddy, or terminate TLS in Kestrel with a real certificate. **Never** expose plain HTTP: the payment provider posts payment confirmations to this address and buyers download licences from it.
- A writable, backed-up folder for `POS_PORTAL_DATA_DIR` (not the OS temp folder).
- Outbound HTTPS to the payment provider API and inbound HTTPS from it to `/api/payments/payos/webhook`. No other inbound port is needed.
- No external database server, identity provider, or message queue. SMTP is required only if staging the disabled-by-default subscription registration pilot; current one-time purchases do not need it.

## Configuration

All settings are environment variables and every one is catalogued in [CONFIGURATION.md](CONFIGURATION.md). The minimum for selling licences:

```text
POS_PAYMENT_PROVIDER=payos
POS_PORTAL_PUBLIC_BASE_URL=https://licenses.example.test
POS_PORTAL_DATA_DIR=C:\ProgramData\Pos\Portal
POS_PAYOS_CLIENT_ID=<client id>
POS_PAYOS_API_KEY=<secret store value>
POS_PAYOS_CHECKSUM_KEY=<secret store value>
POS_LICENSE_PRIVATE_KEY_PEM=<secret store value, or a path to a PEM file>
POS_PORTAL_ADMIN_TOKEN=<secret store value>
```

A missing payment or signing value is never fatal: the information pages keep serving and the purchase step tells the operator what is still unconfigured. The startup log records the same list, and the resolved public verifier key, once.

To run without a gateway (bank transfer confirmed by hand) set `POS_PAYMENT_PROVIDER=manual` and fill `POS_PORTAL_BANK_TRANSFER_INFO`.

## Licence signing key custody

The website is the licence issuer, so `POS_LICENSE_PRIVATE_KEY_PEM` is the root of trust for every licence it sells.

1. Generate the key **once**, offline, on a trusted machine: `openssl ecparam -name prime256v1 -genkey -noout -out pos-license-key.pem`, or use a hardware-backed key store and export a PEM for this process only.
2. Store the private key in the deployment secret store (DPAPI-protected file, Windows certificate store, or the platform's secret manager) and reference it from the environment. Never commit it, paste it into a ticket, or place it in a shared folder.
3. Keep an **offline backup** of the key. Losing it means you can no longer issue licences for the key already deployed to customers.
4. Distribute only the public half. `/admin` shows the exact PEM to paste into each customer's `POS_LICENSE_PUBLIC_KEY_PEM`; it is derived from the private key, so it cannot drift from what is actually signed.
5. If the app is configured with the public key too, the website self-checks the pair at startup and reports `POS_LICENSE_PRIVATE_KEY_PEM does not match POS_LICENSE_PUBLIC_KEY_PEM` instead of silently issuing unusable files.
6. Rotate deliberately: issue new licences only after every installation has been updated with the new verifier certificate, and keep the old key until the last licence signed by it has been replaced.

## Payment provider setup (PayOS)

1. Register the merchant account and obtain the **client id**, **API key** and **checksum key** from the provider dashboard.
2. Set the webhook URL to `https://<public host>/api/payments/payos/webhook` and save it there. The `/admin` page prints the exact URL to paste.
3. Publish the website with the three credentials in the environment.
4. Buy the cheapest package yourself and confirm, in order: the order appears in `/admin` as **Chờ thanh toán**, the provider marks it paid, the webhook arrives (`Payment confirmed and licence issued for order …` in the log), the order flips to **Đã thanh toán**, and `/don-hang` plus `/license/<reference>?token=…` deliver a file.
5. Import that file into a real Pos installation and confirm **Hỗ trợ** shows the right package, support period and install limits.
6. Keep the provider's own reconciliation report: it, not the website, is the authoritative record that money arrived. The website only records that a *signed* notification matched an order and amount.

## Webhook behaviour to expect

- The endpoint is anonymous **by design**: the HMAC signature over the notification payload is the authentication. A missing or wrong `POS_PAYOS_CHECKSUM_KEY` makes every notification fail with HTTP 401 and no licence is issued.
- The amount in the notification must equal the published price stored on the order. Otherwise the order is flagged **Sai số tiền**, is never marked paid, and appears in `/admin` with a note — the money must be reconciled by hand.
- Duplicate notifications are safe: an order only moves `AwaitingPayment → Paid` once, so repeated deliveries never overwrite the payment time or re-issue a licence.
- Handled notifications answer `200 {"success":true}` so the provider stops retrying; unknown orders answer 404 and stay in the provider's retry view for investigation.

## Backups (vendor side)

Back up `POS_PORTAL_DATA_DIR` (the orders database) **separately** from customer backups, on the same schedule you protect the signing key.

- The database is the only record of which customer bought which package at which price, and it holds the issued `.bblicense` content.
- Restoring an older copy is safe for content but will forget orders created after that copy, so the provider's payment report is the reconciliation source of truth for the gap.
- The database contains customer contact details. Treat it as personal data: restrict permissions to the service account, and never attach it to a support ticket.
- Losing the database does **not** stop any customer from selling in Pos. Licences already imported keep working, because the desktop verifies the signature offline.

## Monitoring

- `GET /health/live` returns `{"status":"healthy"}`; wire it to the existing host monitor.
- Watch these log lines:
  - `Licence purchase is not fully configured` — configuration regressed; buying is disabled.
  - `Rejected payment notification` — wrong checksum key, or someone is posting unsigned payloads.
  - `Payment amount mismatch on order …` — money arrived that does not match the published price.
  - `Duplicate payment notification ignored for order …` — expected occasionally; fine.
  - `Payment notification for unknown order code` — a payment for an order this database does not know.

## Deploy, update, roll back

1. Build `src/Pos.Portal.Web` and publish the output to the host (Coolify Docker via `src/Pos.Portal.Web/Dockerfile`, IIS site, systemd service, or container).
2. **Coolify deployment:**
   - Base Directory: `/src/Pos.Portal.Web` (Dockerfile path `/Dockerfile`), exposed port `8080`, healthcheck `/health/live`.
   - Mount one persistent volume at `/data` and keep `POS_PORTAL_DATA_DIR=/data` (stores `portal-orders.db3`, `data-protection-keys/`, and `releases/`).
   - Set `POS_PORTAL_PUBLIC_BASE_URL=https://<your-domain>` and `POS_PORTAL_ADMIN_TOKEN=<strong-secret>`.
   - `Program.cs` calls `UseForwardedHeaders()` (`X-Forwarded-For` / `X-Forwarded-Proto`) before `UseHttpsRedirection()` so TLS termination at Coolify's reverse proxy works without redirect loops.
3. **Publishing Windows & Android installers to `/download`:**
   - Upload directly via `/admin` (*Phát hành bộ cài*) or run `scripts/build-portal-releases.ps1 -PortalUrl https://<your-domain> -Publish` (or `scripts/publish-portal-release.ps1`).
   - Direct links: `/download`, `/releases/latest.json`, `/releases/download/{platform}/{role}`, and `/releases/qr/{platform}/{role}.svg`.
4. Keep the environment values and `POS_PORTAL_DATA_DIR` across deployments. The database is forward-compatible within schema 1; a new build adds tables with `CREATE TABLE IF NOT EXISTS` semantics only.
5. To roll back, deploy the previous build with the same settings and data folder. Do not roll back the signing key: licences already issued stay valid because the customer's installation verifies with the public key it already has.
6. Before General Availability, a person other than the author must rehearse this deployment, a live test payment and a licence import on a clean machine/profile, and record the result in [LICENSE-PORTAL-WEBSITE.md](../testing/features/LICENSE-PORTAL-WEBSITE.md).

## Troubleshooting

| Symptom | Check | Action |
|---|---|---|
| Purchase step says the payment step is not configured | Startup log for `Licence purchase is not fully configured` | Set the missing keys and restart; the information pages were never affected |
| Customer paid but no licence | `/admin` order state and the provider dashboard | If state is still **Chờ thanh toán**, confirm the payment and use **Xác nhận đã nhận tiền**; the licence is issued immediately |
| Order shows **Sai số tiền** | The provider report for that order code | Refund or ask for the difference; never "fix" the amount by editing the order |
| Webhook signature always fails | `POS_PAYOS_CHECKSUM_KEY` matches the dashboard value; the URL is the one printed on `/admin` | Correct the key and restart, then re-send the notification from the provider dashboard |
| `/license/...` answers 404 or 409 | The order is paid, and the link still carries the buyer's `token` | Send the buyer the link from `/don-hang` (after reference + phone lookup) or from `/admin` |
| Customer sees "Chưa xác định" in Hỗ trợ after import | The package code on the licence versus `/pricing` | The licence was issued for an unknown package; re-issue from the order, and check `PortalPricingTests` still passes |
| Admin page rejects the token | `POS_PORTAL_ADMIN_TOKEN` on the host | Set a new random token, restart, and share it only through the secret channel |
