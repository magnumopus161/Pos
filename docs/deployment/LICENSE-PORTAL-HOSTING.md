# Hosting and operating the Pos licence website

**Applies to:** `src/Pos.Portal.Web` (current development build) · **Schema:** 1 · **Owner:** Deployment · **Last verified:** 2026-09-11
**Evidence:** `dotnet build src/Pos.Portal.Web/Pos.Portal.Web.csproj`, `dotnet test tests/Pos.Portal.Web.Tests/Pos.Portal.Web.Tests.csproj`, `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --filter PortalPricingTests`, and the checkout/issue/download rehearsal recorded in [LICENSE-PORTAL-WEBSITE.md](../testing/features/LICENSE-PORTAL-WEBSITE.md).

This document covers the **vendor side**: the website that sells Pos licences. It is not part of a customer installation, and no customer POS machine depends on it to keep selling.

## What the website is

One project, one process, one SQLite file. It has no account system, no external database, no vendor cloud dashboard and never receives POS sales data.

| Concern | Where it lives |
|---|---|
| Public pages, published price list | `src/Pos.Portal.Web/Components/Pages`, `PortalPlanCatalog.cs` |
| Purchase form, order state machine, licence issuance | `PortalCheckout.cs`, `PortalOrders.cs`, `PortalLicensing.cs` |
| Payment gateway | `PortalPayments.cs` (`manual` bank transfer or PayOS) |
| Machine endpoints | `PortalEndpoints.cs` — `POST /api/payments/payos/webhook`, `GET /license/{reference}` |
| Orders it owns | `<POS_PORTAL_DATA_DIR>/portal-orders.db3` — package, buyer contact, payment state, issued licence |
| Operator page | `/admin` (unlocked with `POS_PORTAL_ADMIN_TOKEN`) |

## Prerequisites

- .NET 10 runtime on the host (Windows or Linux).
- A public HTTPS address for the site. Put it behind IIS, nginx or Caddy, or terminate TLS in Kestrel with a real certificate. **Never** expose plain HTTP: the payment provider posts payment confirmations to this address and buyers download licences from it.
- A writable, backed-up folder for `POS_PORTAL_DATA_DIR` (not the OS temp folder).
- Outbound HTTPS to the payment provider API and inbound HTTPS from it to `/api/payments/payos/webhook`. No other inbound port is needed.
- No SMTP, no database server, no identity provider, no message queue.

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

1. Build `src/Pos.Portal.Web` and publish the output to the host (IIS site, systemd service, or container).
2. Keep the environment values and `POS_PORTAL_DATA_DIR` across deployments. The database is forward-compatible within schema 1; a new build adds tables with `CREATE TABLE IF NOT EXISTS` semantics only.
3. To roll back, deploy the previous build with the same settings and data folder. Do not roll back the signing key: licences already issued stay valid because the customer's installation verifies with the public key it already has.
4. Before General Availability, a person other than the author must rehearse this deployment, a live test payment and a licence import on a clean machine/profile, and record the result in [LICENSE-PORTAL-WEBSITE.md](../testing/features/LICENSE-PORTAL-WEBSITE.md).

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
