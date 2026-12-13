# Configuration reference

**Applies to:** app version 1.0.0 · **Schema:** 1 · **Owner:** Development / Deployment · **Last verified:** 2026-12-12
**Canonical for:** every environment variable, configuration key, stored setting, data path, installer/update input and
restart requirement that the Windows POS and the licence portal read.

Anything introduced or changed in code must be added here in the same change. The dated history lives in
[`MEMORY.md`](../../MEMORY.md); this page describes only the current state, plus the short change table at the end.

## Access model — no licence enforcement

Owner decision (2026-10-27): **no licence or trial state blocks a sale, module, route, kitchen dispatch, self-order,
waiter bill, online order or LAN request.** `SubscriptionAccess.Allows*`, `RequiresModuleGate` and
`LicenseStatus.CanStartSale` no longer gate anything; a profile with no licence evaluates to `Active`
("Không yêu cầu bản quyền", unlimited) and has no 30-day trial clock.

The remaining access controls are staff permission claims (`src/Pos.Core/Authentication.cs`), the open-shift check and
the local feature toggles on **Cài đặt → Tính năng tùy chọn**. An imported signed licence is still verified and shown on
the **Kiểm tra thiết bị** page (a foreign or forged signature is still rejected on import) but restricts nothing.
`POS_LICENSE_PUBLIC_KEY_PEM` only affects that verification. Downgrading to a build older than 2026-10-27 restores the
old gates, so an expired trial there would block sales again.

## Runtime environment variables — desktop app

| Variable | Purpose | Default | Restart needed |
|---|---|---|---|
| `POS_LICENSE_PUBLIC_KEY_PEM` | Public key used to verify an imported licence signature (verification display only, no gating). | unset → imported licences are rejected | Yes |
| `POS_PAYMENT_PROVIDER` (portal) / PayOS settings in **Cài đặt → Thanh toán** | Selects and configures the QR provider. Secrets are references, never values in settings. | QR disabled, provider `PayOS` | Yes |
| `POS_PAYOS_API_ENDPOINT` | PayOS API base origin, used only when the pinned HTTPS origin is expected. | `https://api-merchant.payos.vn` | Yes |
| `POS_PAYOS_CLIENT_ID`, `POS_PAYOS_API_KEY`, `POS_PAYOS_CHECKSUM_KEY` | PayOS credentials for live QR creation and webhook signature checks. Never log or back these up in plain text. | unset → QR cannot start | Yes |
| `POS_UPDATE_MANIFEST_URI` | Update manifest location read by the signed-MSIX update check. | unset → manual update only | Yes |
| `POS_UPDATE_PUBLIC_KEY_PEM` | Public key that verifies a signed update manifest. | unset → manifest signature not accepted | Yes |
| `POS_UPDATE_FEED_URI` | HTTPS URL of the portal release feed (`/releases/latest.json`) used by fast unpackaged Windows & Android in-app updates. Can also be set via `pos-update-feed.json`, build-time `PosUpdateFeedUrl`, or **Hỗ trợ & chẩn đoán**. | unset → configured in UI or installer | No |
| `POS_RELEASE_CHANNEL` | Channel label shown/validated by the update path (`Stable`, `Beta`, …). | `Stable` | Yes |
| `POS_SELF_ORDER_ENABLED`, `POS_SELF_ORDER_PORT`, `POS_SELF_ORDER_PUBLIC_URL` | Guest self-order host: enable, listening port and the public URL printed on table QR codes. | disabled; port `5080`; URL empty | Yes |
| `POS_WAITER_ENABLED` | Enables the LAN waiter surface for staff devices. | disabled | Yes |
| `POS_SPLIT_CASH_QR_ENABLED` | Enables the combined cash + QR tender. | disabled | Yes |
| `POS_LAN_SERVER` | Marker/override used by LAN role publishes. | unset (role comes from `PosDeploymentRole` at build time) | Yes |

LAN role is decided at **build** time with `-p:PosDeploymentRole=Local|LanServer|LanClient`
(`src/Pos.Uno/Pos.Uno.csproj` rejects any other value). Runtime LAN switches are command-line arguments, not environment
variables: `--lan-listen=<private-ip>`, `--lan-server=<url>` and `--lan-cert-sha256=<pin>`.

## Licence portal — environment variables (`src/Pos.Portal.Web`)

| Variable | Purpose | Default |
|---|---|---|
| `POS_PORTAL_DATA_DIR` | Directory that holds the portal's own SQLite files (accounts, orders), data-protection keys, and default `releases/` directory. | `<LocalAppData>/OrkoiPos/Portal` |
| `POS_PORTAL_RELEASES_DIR` | Optional directory override for hosted Windows/Android installer and update files (`releases.json` + `files/`). | `<POS_PORTAL_DATA_DIR>/releases` |
| `POS_PORTAL_PUBLIC_BASE_URL` | Absolute base URL used in e-mails, payment return URLs and the licence download link. | request host |
| `POS_PORTAL_ADMIN_TOKEN` | Operator token for the `/admin` page (compared in constant time). | empty → `/admin` always refuses |
| `POS_PORTAL_BANK_TRANSFER_INFO` | Manual bank-transfer text shown on `/account` when the manual provider is active. | empty |
| `POS_PORTAL_SUBSCRIPTION_PILOT` | Enables the subscription pilot (order creation + PayOS). Off shows only the price catalogue. | off |
| `POS_PORTAL_INSECURE_HTTP` | `1`/`true` allows plain-HTTP hosting (dev box or container behind a TLS terminator that keeps the scheme): the auth cookie drops the `__Host-` prefix and `Secure`-only policy, and HTTPS redirection/HSTS are disabled. Never enable on a directly reachable host. | off |
| `POS_PORTAL_SMTP_HOST`, `POS_PORTAL_SMTP_PORT`, `POS_PORTAL_SMTP_USER`, `POS_PORTAL_SMTP_PASSWORD`, `POS_PORTAL_SMTP_FROM` | SMTP delivery of the sign-in/verification link. All of host/port are required for e-mail to be considered configured. | unset → no e-mail; `/account` says e-mail is unavailable |
| `POS_PAYMENT_PROVIDER` | `manual` or `payos`. | `manual` |
| `POS_PAYOS_CLIENT_ID`, `POS_PAYOS_API_KEY`, `POS_PAYOS_CHECKSUM_KEY` | PayOS payment links and webhook signature verification. | unset → PayOS unavailable |
| `POS_LICENSE_PRIVATE_KEY_PEM` | ECDSA P-256 key that signs issued licences. Keep it in the host secret store only. | unset → paid orders cannot issue a licence |

Portal page routes (`PortalPages.cs`): `/`, `/pricing`, `/download`, `/guides/install`, `/contact`, `/error`,
`/design-options`, `/concept/{slug}`, `/account`, `/account/verify`, `/don-hang` (GET + POST), `/admin` (GET + POST) and
`/health/live`. Every POST form carries the antiforgery field rendered by `PortalHtml.AntiforgeryField`.

Portal configuration file `appsettings.json` holds two price catalogues that are validated at startup:

| Key | Purpose | Failure mode |
|---|---|---|
| `Portal:SubscriptionPrices` | Monthly and yearly VND price for each of the four plans (Mini, Lite, Standard, Pro F&B). Yearly must be 1–12 monthly payments. | startup throws `Missing Portal:SubscriptionPrices` |
| `Portal:ImplementationPackages` | First-year setup packages: code, name, price, summary, includes, featured flag. | startup throws |

## Stored settings (SQLite, schema 1)

Settings live in the `settings` table of the POS database; none of them is an environment variable and all of them take
effect after leaving the page (some need an app restart).

**Payment** (`PaymentSettings`, `src/Pos.Core/Payment.cs`)

| Field | Default |
|---|---|
| `CashEnabled` | `true` |
| `CardEnabled` | `true` |
| `QrEnabled` | `false` |
| `SplitCashQrEnabled` | `false` |
| `CardMode` | `Independent` (integrated EDC requires a deployment-provided terminal adapter) |
| `QrProvider` | `PayOS` |
| `AutoOpenCashDrawer` | `false` |
| `ProviderApiBaseUrl` | `https://api-merchant.payos.vn` |

**Receipt / printer** (`ReceiptInvoiceSettings` + `PrinterProfile`, `src/Pos.Core/ReceiptCompletion.cs`)

| Field | Default |
|---|---|
| `AdapterType` | `FilePreview` (options: `FilePreview`, `Tcp9100`, `WindowsRaw`, `UsbCom`; `UsbCom` is Android USB Host only) |
| `DeviceName` | `File preview`; for `WindowsRaw` this is the **Windows print queue name**; Android `UsbCom` auto-selects the first USB printer-class device |
| `Host` / `Port` | empty / `9100` (Tcp9100 only) |
| `PaperWidth` | 58 mm (`Receipt.Width58`; 80 mm = `Receipt.Width80`) |
| `CodePage` | `1258` — used by the text/ESC-POS paths (Tcp9100, file preview, raster fallback); `WindowsRaw` prints a GDI raster of the receipt so firmware code pages no longer decide whether Vietnamese renders |
| `Copies` | `1` (clamped to 1–3) |
| `FeedAndCut` | `true` |
| `AutoPrint` | `true` |
| `TimeoutSeconds` | `5` |
| `OpenCashDrawer` | `false` (the drawer is opened from the sale flow when *Auto-open drawer* is on) |

2026-12-13: Android `UsbCom` sends raster ESC/POS output over USB Host and requests per-device permission on first print. No new config key; accept the Android USB prompt and retry.

**VAT policy**: one shop-wide row `vat-policy` = `{"Mode":0|1,"Revision":n}` plus the existing `vat-rate` row. Mode `0`
is `TaxExclusive` (default), `1` is `TaxInclusive`. A missing or legacy row reads as exclusive/revision 0; a malformed
row fails closed (new quotes are refused). Every save, including a rate-only change, increments the revision, and open
bills/LAN drafts carrying a stale revision are refused with `VatPolicyChanged` (HTTP 409) so the client re-quotes.

**Feature toggles** (`FeatureToggleSettings`, **Cài đặt → Tính năng tùy chọn**): inventory, recipes, purchasing, stock
alerts, customers, reservations, self-order, online orders, reports, cash ledger, shifts, workforce, financial
corrections, payment reconciliation, e-invoices, plus the LAN **Ghép máy Client** card on a Server build. A toggle can
hide an operation but never widens permission.

**Label printer** (`LabelPrinterSettings.Enabled`, default `false`): controls both the footer and the per-line print and
reprint actions for cup labels.

**Cash drawer**: `CashDrawerFeature.Enabled` is `true`; opening is permission-gated on `CashDrawerOpen`, audited, driven
by *Auto-open drawer*, and a card sale never pulses the drawer. The pulse `ESC p 0 25 250` travels through the configured
printer transport, so a `FilePreview` adapter refuses to open a real drawer.

## Data paths

| Path | Contents |
|---|---|
| `%LOCALAPPDATA%\OrkoiPos\POS` | POS database (`pos.db3`), receipts written by the `FilePreview` adapter (`<OrderCode>-<reason>-<attempts>.txt`/`.bin`), logs, diagnostic bundles, `branch-reports/` exports |
| `%LOCALAPPDATA%\OrkoiPos\Portal` (or `POS_PORTAL_DATA_DIR`) | Portal SQLite files and its data-protection keys |
| `%LOCALAPPDATA%\OrkoiPos\UnoTakeover` | Test harness only: `uno/` role binaries, `e2e/` test binaries, `tmp/`, `results/` |

Backup/restore covers the POS database and its attachments; the portal database is a separate, order-only store that
never holds shop sales data. Client LAN recovery intents live in MAUI SecureStorage (per Windows user) and are **not**
part of the Server backup.

## Test-only switches

These never ship as customer configuration and must not be set on a shop profile.

| Variable / flag | Effect | Default |
|---|---|---|
| `POS_RUN_UNO_E2E` | Real-app Uno E2E suite (`tests/Pos.E2E.Tests/Uno`) runs by default (unset or `1`/`true`); set `0`/`false`/`skip` for a fast unit-only inner loop. A skipped test is not evidence; a missing `Pos.Uno` build fails loudly instead of skipping. | run (unset) |
| `POS_UNO_DLL_PATH` | Absolute path to the role `Pos.Uno.dll` the harness launches. | resolved from the repository |
| `POS_E2E_RECEIPT_QUEUE` | Windows print queue the real-printer receipt test spools to. | `POS-80C` |
| `POS_E2E_LAN_SERVER_APP_PATH`, `POS_E2E_LAN_CLIENT_APP_PATH` | Fresh matching role binaries for the LAN two-process tests. | resolved from the repository |
| `POS_E2E_SOAK_ROUNDS` | Rounds of logout/login actor switching in the LAN session soak (1–50). | 6 |
| `POS_E2E_OBSERVE_GUEST` | Runs the guest self-order browser headed for observation. | unset (headless) |
| `POS_RUN_PORTAL_E2E` | Licence-portal browser E2E (`PortalBrowserLicenseTests`, real Edge) runs by default; set `0`/`false`/`skip` to opt out. A missing portal build fails loudly. | run (unset) |
| `POS_E2E_REQUIRE_BROWSER` | When `1`, the portal browser journey fails instead of skipping when Microsoft Edge (Playwright `msedge` channel) is not installed. | unset → skip if Edge absent |
| `POS_PORTAL_E2E_CSS` | Pins the stylesheet variant a portal browser assertion expects. | unset |
| `POS_LAN_EXTERNAL_SERVER`, `POS_LAN_EXTERNAL_USER`, `POS_LAN_EXTERNAL_PASSWORD`, `POS_LAN_EXTERNAL_PIN` | Point the migrated external-LAN facts at a real Server. | unset → those facts are skipped |
| `--e2e-data=<dir>`, `--e2e-bootstrap`, `--e2e-reset-lan-draft-intent`, `--e2e-reset-lan-qr-intent`, `--e2e-reset-lan-checkout-intent`, `--e2e-lan-synthetic-providers` | DEBUG-only fixtures: disposable data directory, bootstrap seams, intent resets at the first launch of a disposable profile, synthetic providers. Absent from Release. | off |
| `--open-devtools` | Accepted by Debug builds only; opens the native DevTools window once after the first navigation. | off |

## Release gate and signing (release runner only)

| Variable | Purpose |
|---|---|
| `POS_SIGNING_CERTIFICATE_PATH`, `POS_SIGNING_CERTIFICATE_PASSWORD` | Certificate used to sign the MSIX package under test. |
| `POS_UPDATE_SIGNING_CERTIFICATE_PATH`, `POS_UPDATE_SIGNING_CERTIFICATE_PASSWORD` | Certificate used to sign the update manifest. |
| `POS_UPDATE_PACKAGE_URI` | Package URL written into the update manifest that the gate verifies. |
| `POS_OLD_MSIX_PATH` | Previous MSIX used for the in-place upgrade and data-retention rehearsal. |

### CI repository secrets (GitHub Actions only)

| Secret | Purpose |
|---|---|
| `FIREBASE_APP_ID` | Firebase Android app id for `com.orkoi.pos`; the distribute job refuses to upload without it. |
| `FIREBASE_SERVICE_ACCOUNT` | Service-account JSON with Firebase App Distribution Admin in the same Google Cloud project as the app. |
| `POS_ANDROID_KEYSTORE_BASE64` | Base64 of the release keystore, restored to `POS_ANDROID_KEYSTORE_PATH` so successive APKs share one signature. |
| `POS_ANDROID_KEYSTORE_PASSWORD`, `POS_ANDROID_KEY_ALIAS`, `POS_ANDROID_KEY_PASSWORD` | Keystore password, key alias and key password matching that keystore. |

`POS_ANDROID_KEYSTORE_PATH` itself is produced by the workflow, not stored as a secret. Without the keystore secrets an
APK is signed with the CI default debug key, so installing over an existing build fails. See
[CI-BUILDS](CI-BUILDS.md).

These are consumed by `scripts/run-release-gate.ps1` on the dedicated Windows runner. They are never set on a shop
machine, and no customer setting depends on them.

## Restart, update and rollback

- **Restart required** after changing: PayOS/provider credentials or payment mode, printer adapter/profile, update
  manifest key or URI, licence public key, LAN role binaries, certificate identity, and any `POS_PORTAL_*` value on the
  portal host.
- **No restart** after changing: payment method toggles, VAT rate/mode, feature toggles, label printer enable, cash
  drawer auto-open, pantry/service mode defaults (re-enter the screen to reload).
- **Update**: deploy the complete rebuilt app (binaries and assets together), back up the POS profile first, and keep
  the portal deployment separate.
- **Rollback caution**: a build older than 2026-10-27 re-enables licence gates; a build older than the VAT policy change
  prices inclusive-mode bills as exclusive, so switch the mode back to exclusive and settle or void open bills first.
  Restoring a backup written by a newer build into an older one is unsupported.
- **No configuration change** was introduced by: the licence-enforcement removal, the plain-HTML portal rewrite, the
  removal of the component-library submodule, the CI workflow repointing to `src/Pos.Uno`, or the LAN client-pairing
  approval surface.

## Change table (newest first)

| Date | Change | Config impact |
|---|---|---|
| 2026-12-12 | Direct portal release hosting (`/download`, `/releases/latest.json`, `/releases/download/{platform}/{role}`, `/releases/qr/{platform}/{role}.svg`, `/api/releases/upload`), Coolify Dockerfile, 1-click Windows `.exe` setup (`tools/Pos.WindowsSetup`), and fast in-app Windows/Android updater | Added `POS_PORTAL_RELEASES_DIR` (portal) and `POS_UPDATE_FEED_URI` / `pos-update-feed.json` / `PosUpdateFeedUrl` (app) |
| 2026-12-12 | Component-library submodule removed; licence portal rewritten as plain HTML (`Html/*.html` + `PortalHtml`, `wwwroot/portal.css`, no Blazor/Unpoly/npm); CI builds `src/Pos.Uno` for Windows and Android | No new key; `POS_PORTAL_*` names unchanged |
| 2026-12-12 | CI → Firebase App Distribution for Android (`FIREBASE_APP_ID`, `FIREBASE_SERVICE_ACCOUNT`, optional `POS_ANDROID_KEYSTORE_*`, groups `pos-server`/`pos-client`); every Actions job currently blocked by the account Actions budget | Repository secrets only, no app setting |
| 2026-12-13 | Android native application theme now uses `@style/AppTheme` (`Theme.AppCompat.Light.NoActionBar`) so Uno `ApplicationActivity` starts correctly | No environment/configuration key, schema, data path, backup, or installer input change |
| 2026-12-12 | `WindowsRaw` receipts are rendered as a `GS v 0` raster through GDI, so Vietnamese diacritics print on firmware with no CP1258 table; `EscPos` also emits `ESC t n` for the text paths and falls back to accent-stripped ASCII when a code page cannot encode the text | `CodePage` stays a text-path setting; no new key |
| 2026-12-11 | `WindowsRawReceiptPrinter` spools ESC/POS as RAW to a Windows queue; `PrinterCashDrawer` sends the drawer pulse; `CashDrawerFeature` enabled | Uses the existing printer profile (`DeviceName` = queue name) and *Auto-open drawer*; no new key |
| 2026-10-27 | Licence/trial enforcement removed; VAT policy row + revision; service mode `Tại chỗ` | New `vat-policy` row and order columns (additive); no new key |
| 2026-10-22 | Windows Debug DevTools opt-in (`--open-devtools`) | Debug-only flag |
| 2026-10-09 | LAN multi-device configuration: adapter registry, strict draft JSON, secure-storage intent keys | No new key; intents live in SecureStorage |
| 2026-09-29 | POS visual host: Tailwind v3/v4 preview switch (`PosTailwind3Preview`) — historical, the web host no longer exists | Removed with `src/Pos.App` |
