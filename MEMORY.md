# PROJECT MEMORY

Durable context for AI agents working on **Pos**. Read this before starting work; update it when a decision,
invariant, or verified baseline changes. It is not a changelog — only facts that change how future work must be done.

Last updated: 2026-09-12 (working tree: per-size recipe implementation).

---

## 1. Product direction (settled — do not re-litigate)

- Pos is an **offline-first, local-first F&B POS** for small and medium cafés/restaurants (single shop, or a small
  chain where **each branch runs its own local SQLite**). Large chains needing realtime cloud are explicitly out of scope.
- **No vendor cloud. No cloud dashboard. No sales-data sync.** Customer data lives on the customer's machine.
- The only vendor-side system is the **licence website**: it sells packages, takes payment, issues `.bblicense`.
  It stores purchase records only, never POS sales data.
- Customer counts must stay simple; the user has repeatedly rejected multi-project/multi-layer architecture
  ("chỉ là web cho xem giá mua license thì không cần phân nhiều project"). Prefer one project.
- Pricing (one-time, VND): Mini 690,000 · Lite 990,000 · Standard 1,490,000 · Pro F&B 2,490,000, plus optional
  annual support/update renewals. Perpetual purchases keep selling after support expires.

## 2. Repository layout (after the US-L12 cleanup)

```
src/Pos.App           MAUI Blazor Hybrid desktop app (references Unpoly libs + Pos.Core + Pos.Data)
src/Pos.Core          Domain only, no ProjectReference
src/Pos.Data          SQLite/local implementations (references Pos.Core)
src/Pos.Portal.Web    The licence website. References ONLY the vendored Unpoly.Blazor.Shadcn
tests/Pos.App.Tests        tests/Pos.Core.Tests
tests/Pos.E2E.Tests        tests/Pos.Portal.Web.Tests   (no Pos.* runtime reference except test-only)
tools/                 Pos.DocumentationGate, Pos.ReleaseGate, Pos.UpgradeProbe
vendor/Unpoly.Blazor.Shadcn  git submodule — EMPTY locally (see §7)
```

Deleted and must stay deleted: `src/Pos.Cloud`, `Pos.Commercial`, `Pos.Commercial.Contracts`,
`Pos.Commercial.Infrastructure`, `Pos.Commercial.Migrations`, `Pos.Commercial.Worker`, and the
`Pos.Commercial.*` test projects. `Directory.Packages.props` and all `packages.lock.json` were removed:
**declare package versions inline** in new/renamed projects.

## 3. Branding and naming

- `src/Pos.App` keeps the legacy **"Beans & Bills"** branding on purpose (demo/sample tenant name: NavMenu, Login,
  OpenShift, Settings, brand.css, receipts, packaging identity `BeansAndBills.POS`, data dir
  `%LOCALAPPDATA%\BeansAndBills\POS`). Do **not** rebrand the app — it is risky, touches receipts/tests, and is
  deliberately out of scope.
- `src/Pos.Portal.Web` is branded **"Pos"**.
- Product name is **Pos** (not "Toio" — older artifacts may still say Toio; ignore them).

## 4. Licence format and signing (both sides must match exactly)

- File: `.bblicense` = JSON `SignedEnvelope` (System.Text.Json **default PascalCase**): `Payload` (base64 of the
  entitlement JSON), `Signature` (base64), `Algorithm` = `ECDSA-P256-SHA256`. Signature is a raw **64-byte IEEE P1363
  (r‖s)** value, which is what .NET `SignData` emits.
- App side (`Pos.Core`): `SignedEnvelopeVerifier.Verify<T>`, `SignedEnvelope.SignForTesting<T>`,
  `LicenseEntitlement`, `LicensePolicy`, `LicensePlans`/`LicenseModules` (canonical catalogue).
  App verifies with `POS_LICENSE_PUBLIC_KEY_PEM`; updates use `POS_UPDATE_PUBLIC_KEY_PEM`.
- Issuer side (`Pos.Portal.Web`): **duplicates** the payload/envelope shape
  (`PortalLicenseEntitlement`, `PortalSignedEnvelope`, `PortalLicenseSigner`) instead of referencing `Pos.Core`,
  because the website must stay dependency-free. The duplication is held in place by
  `tests/Pos.Portal.Web.Tests/PortalLicenseCompatibilityTests.cs`, which verifies a portal-issued licence with the
  desktop verifier + `LicensePolicy` and compares property names by reflection. **Changing the licence shape means
  changing both sides and re-running that test.**
- Issued licences are perpetual: `Perpetual = true`, `ExpiresAt = IssuedAt + 100 years`, `SupportUntil = IssuedAt + 1 year`.
- `Edition` **must** be a `LicensePlans` code (`mini`/`lite`/`standard`/`pro-fnb`) — `/support` resolves the label with
  `LicensePlans.ByCode(Edition).Name`. `ImportLicenseAsync` rejects malformed files
  ("Nội dung bản quyền không hợp lệ.") and refuses to downgrade an already-verified licence.
- `openssl dgst -sha256 -verify` **fails** on a P1363 signature ("Error verifying data") until it is converted to a
  70-byte DER `SEQUENCE` of two `INTEGER`s. Remember this before reporting a bad signature.
- Private signing key lives **outside the repository** (operator secret store); the app ships only the public key.

## 5. Licence website (`src/Pos.Portal.Web`) invariants

Architecture (enforced by `tests/Pos.Portal.Web.Tests/PortalArchitectureTests.cs`):

- Exactly one project. csproj package references are exactly `sqlite-net-pcl`, `SQLitePCLRaw.bundle_green`,
  `SQLitePCLRaw.lib.e_sqlite3`, plus the single `Unpoly.Blazor.Shadcn` ProjectReference.
- **No** `Pos.Core`/`Pos.Data` reference at runtime, no EF Core/Npgsql/OIDC, no `ConnectionString`, no `AddDbContext`,
  no authentication/authorization, no `[Authorize]`, no account pages, plain `RouteView`.
- `AddAntiforgery()` + `UseAntiforgery()` are **required** (Razor component forms carry anti-forgery metadata;
  without it every page returns HTTP 500). This is a framework requirement, not a backend dependency.
- The price list is a deliberate copy in `PortalPlanCatalog` (+ `PortalCopy`), kept honest by
  `tests/Pos.Core.Tests/PortalPricingTests.cs`, which parses `PortalPlanCatalog.cs` text and compares it with
  `Pos.Core.LicensePlans.All`. **Editing a price requires editing both.**

Pages/endpoints: `/`, `/pricing`, `/download`, `/guides/install`, `/guides/backup`, `/contact`, `/portal`
(purchase), `/don-hang` (lookup: reference + phone), `/admin` (operator reconciliation), `/health/live`,
`POST /api/payments/payos/webhook`, `GET /license/{reference}?token=…`. `/admin` must stay out of the public nav.

Sale flow: buyer picks a package → order `POS-XXXXXX` recorded in SQLite under `POS_PORTAL_DATA_DIR` →
payment via `IPortalPaymentGateway` (`PayOsPaymentGateway` with HMAC-SHA256 both directions, or
`ManualTransferPaymentGateway` confirmed at `/admin`) → licence signed once and stored → buyer downloads it.

Safety rules that must not regress (covered by `PortalOrderTests`, `PayOsSignatureTests`):

- The amount always comes from the catalogue; nothing is accepted from the browser.
- A webhook with a bad signature is rejected (401); an amount mismatch marks the order `AmountMismatch` and issues
  no licence; duplicate/replayed notifications are no-ops (conditional `UPDATE`) and never issue a second licence.
- Licences download only for a paid order **and** the order's own token (constant-time comparison); lookup needs the
  reference **and** the purchase phone.
- Configuration is validated **lazily**: missing settings only block the purchase step with a Vietnamese reason
  (`Cổng thanh toán chưa được cấu hình` / `Chưa cấu hình khóa cấp license`); information pages must stay up.
  Startup logs a warning, and an error if the private key does not match `POS_LICENSE_PUBLIC_KEY_PEM`.

### Blazor static SSR gotchas (cost hours — read before editing these pages)

- Forms use `EditForm`/`FormName` + `[SupplyParameterFromForm]`. `@bind-Value` alone does **nothing**; every control
  needs an explicit `name="Model.Property"` attribute.
- `[SupplyParameterFromForm]` needs an explicit `FormName` matching the `EditForm`, and a page with two forms needs
  two distinct form names bound to two separate model properties (`AdminOrders.razor`: `admin` + `admin-orders`).
- The binder assigns **null** to unauthored/omitted controls → use a nullable backing property plus a never-null
  accessor (`public X? M { get; set; }` + `X Form => M ??= new()`), and normalise request strings with
  `request.X?.Trim() ?? ""`. Skipping this caused a live `NullReferenceException` on purchase.
- Prefer `public X? Purchase { get; set; }` over a property initializer: the initializer variant raises a permanent
  `BL0008` warning because the binder may overwrite it with null.
- An `EditForm` is only dispatchable if its handler was registered in the **render pass preceding dispatch**.
  A form nested inside `@if (_authorized)` fails with 400 "no form on the page currently has that name" — always
  render the form, and make only its *content* conditional.
- Every POST must replay the hidden `_handler` (form name) and `__RequestVerificationToken`. On multi-form pages,
  harvest only the intended form's hidden fields — sending both `_handler` values fails with 400.
- Responses HTML-encode Vietnamese characters as numeric entities (`đ` → `&#x111;`), so text assertions must
  HTML-unescape first.
- The library `Select` renders a real native `<select>`, so contract tests that ban native controls must be
  **case-sensitive** (Razor native elements are lowercase; library components are `<Input>`/`<Select>`).
- Optional inventory modules are dependency-normalized: US-9 recipes, US-10 suppliers/purchasing, US-11 stock alerts,
  hard-block and negative-stock settings require US-8 inventory. Enabling US-10 while US-8 is off automatically enables
  US-8; turning US-8 off turns dependent inventory modules off. In `/inventory`, optional module cards are hidden when
  their feature toggle is off rather than showing disabled controls.

## 6. Automated payment adapters

- `IPortalPaymentGateway` (`Name`, `CreateAsync`, `ParseNotification`) keeps the provider swappable; PayOS is the
  default (simplest automatic bank reconciliation for small Vietnamese vendors).
- PayOS: `POST {endpoint}/v3/payment-requests` with `x-client-id`/`x-api-key`; success = response `code == "00"` with
  `data.checkoutUrl`. Signing = HMAC-SHA256 over **alphabetically sorted `key=value` joined with `&`**, hex lowercase
  (`PortalPayments.cs` / `PayOsSignature`). Descriptions are capped to PayOS's 25-char limit (`Pos POS-XXXXXX`);
  return/cancel URLs are path-based (`{base}/don-hang/{reference}`). No QR dependency — the hosted page shows VietQR.
- Endpoint override: `POS_PAYOS_API_ENDPOINT` (empty ⇒ `https://api-merchant.payos.vn`).
- Env keys (all documented in `docs/deployment/CONFIGURATION.md`): `POS_PORTAL_PUBLIC_BASE_URL`,
  `POS_PORTAL_DATA_DIR` (default `%LOCALAPPDATA%\Pos.Portal`), `POS_PAYMENT_PROVIDER` (`payos`|`manual`),
  `POS_PAYOS_CLIENT_ID`, `POS_PAYOS_API_KEY`, `POS_PAYOS_CHECKSUM_KEY`, `POS_PAYOS_API_ENDPOINT`,
  `POS_LICENSE_PRIVATE_KEY_PEM`, `POS_LICENSE_PUBLIC_KEY_PEM`, `POS_PORTAL_ADMIN_TOKEN`,
  `POS_PORTAL_BANK_TRANSFER_INFO`. Any **new** env key must be added to the configuration catalog or the
  documentation gate fails.

## 7. Environment / tooling gotchas (Windows host)

- `dotnet build Pos.slnx` **fails with MSB3202** because `vendor/Unpoly.Blazor.Shadcn` is an uninitialised/empty
  submodule. This is pre-existing. **Build individual projects and test projects** instead. The component library
  actually resolves from the sibling checkout via the `..\..\..\Unpoly.Blazor.Shadcn\...` relative path.
- `dotnet run` for the website uses `launchSettings.json` (overriding `ASPNETCORE_URLS`): HTTPS `https://localhost:62445`
  and HTTP `:62446`, with plain HTTP redirecting (307). Smoke tests need `curl -k` against **62445**.
- Build with `-p:BuildTailwind=false` (the Tailwind target uses `npx --yes @tailwindcss/cli@4`).
- `src/Pos.App` must not be running when building it (`MSB3027` file lock) — stop `Pos.App` first.
- Test projects that open the real SQLite database need **direct** `SQLitePCLRaw.bundle_green` +
  `SQLitePCLRaw.lib.e_sqlite3` PackageReferences; passing them transitively is not enough under project
  references (`tests/Pos.Portal.Web.Tests`), otherwise xUnit fails with
  `DllNotFoundException: e_sqlite3`. After adding packages, run `dotnet restore` before `--no-restore` tests.
- In `tests/Pos.App.Tests/AccessibilityAuditTests.cs`, every **new `@inject`** on a rendered App surface needs a
  fake service registered in `RegisterAuthenticatedAppServicesAsync`, or the audit fails with
  "Cannot provide a value for property …".
- `OrderScreenConfiguratorTests.Customer_lookup_dialog_attaches_masked_member_to_cart` is a **known flaky** test and
  can fail a full `Pos.App.Tests` run for unrelated reasons.
- Smoke scripts on this host must live under a path both git-bash and Windows Python see (e.g. `C:/tmp/...`) —
  bash `/tmp` and Python `/tmp` (C:\tmp) are different places. Strip CR with `tr -d '\r'` from Windows-Python output,
  and make helper output end with a trailing newline, or the last hidden field (the antiforgery token) is dropped.
- `C:/tmp` scripts are deliberately **not** committed; the smoke flow is documented in the manual guide instead.
- WebView E2E is opt-in: set `POS_RUN_WEBVIEW_E2E=1`. Never report skipped E2E as passing.
- 2026-09-12 UAT documentation note: user confirmed `US08-18 ok`; `docs/testing/features/US-08-INVENTORY.md` marks US08-18 PASS. `docs/testing/features/US-09-RECIPES.md` was expanded to explicit screen-by-screen UAT steps because the prior recipe/auto-deduct cases were still too vague. User confirmed US09-01/03/04/05/06/11 OK. US09-13, US09-14, and US09-16 are PASS (AUTOMATED): the focused recipe test uses browser-context offline mode after a real app restart, verifies persisted history/stock/a single sale movement, guards payment double-click idempotency, and reconciles the paid recipe's revenue/COGS/gross-profit snapshot before and after a later recipe edit. User reported the `Khôi phục` button in ingredient groups had no icon; InventoryManagement.razor now uses the supported `history` icon for that button and user confirmed `US08-17 ok`, so US08-17 is PASS. `docs/testing/features/US-07-LOYALTY.md` was rewritten into an explicit screen-by-screen loyalty UAT guide because the original backfilled cases were vague; it now states where to configure loyalty, create/attach customers, view points, redeem, adjust/reverse, and verify history/ledger. `OrderScreen.razor` now checks recipe stock at product add-to-cart time whenever US-8 inventory and US-9 recipes are enabled (not only when US-11 hard block is on), using the effective recipe for the selected configuration plus current cart quantities; enabling AllowNegativeStock permits adding anyway, while checkout/RecordSale remains the final authoritative guard. Recipe math now treats a selected product+size/variant recipe as the final formula that replaces that product's default recipe; if no selected product+variant recipe exists, the product default recipe is used. User rejected the mental model of separate topping/add-on recipes for size formulas, so future recipe UX must keep explicit per-size/per-variant final formulas rather than base + additive option thinking. US09-07/08/10/12/15 are PASS (AUTOMATED): the recipe editor E2E now verifies edit persistence plus cleanup and 11-group filtering/pagination/responsive behavior; Core verifies one default plus three large-variant items across two ingredients; focused WebView verifies paid deduction, variant replacement and immediate insufficient-stock blocking; permission E2E covers both missing SettingsManage and missing SalesAccess. `Recipe_sale_offline_restart_retry_history_and_gross_margin_snapshot_remain_consistent` verifies US09-13/14/16 offline/restart persistence, payment double-click idempotency, history/ledger audit, and immutable paid-sale stock/cost snapshots after later recipe edits; US11-03/06/07/10 remain RETEST REQUIRED for the broader alert/hard-block flows.

## 8. Documentation gate rules (`tools/Pos.DocumentationGate`, `Pos.Core/DocumentationQuality`)

- Every relative markdown link inside `docs/` must resolve → **never delete a doc**, replace it with a short record.
- `docs/testing/features/US-NN-*.md` needs its metadata fields, all required `##` sections, the scenario words
  (happy path, invalid/boundary, disabled/unavailable, permission denial, restart/offline, failure/retry/recovery),
  and a checklist with `| ID |`, `| Trạng thái |`, `| Evidence / Issue |` plus valid statuses.
- Environment keys used in `src`/`tests` `.cs` (or `scripts/*.ps1`) must appear in
  `docs/deployment/CONFIGURATION.md`. Extra documented keys are tolerated, so removed keys stay as `REMOVED` rows.
- No literal secret assignments in `docs/**` markdown.
- Run it with: `dotnet run --project tools/Pos.DocumentationGate/Pos.DocumentationGate.csproj -c Debug -- .`
  Baseline: **Passed (35 guides, 36 environment keys)**.

## 9. Verified baseline (2026-09-11)

| Suite | Result |
|---|---|
| `tests/Pos.Core.Tests` | 377/377 |
| `tests/Pos.App.Tests` | 103/103 |
| `tests/Pos.Portal.Web.Tests` | 41/41 |
| `tests/Pos.E2E.Tests` | builds; not run (needs `POS_RUN_WEBVIEW_E2E=1`) |
| Documentation gate | Passed (35 guides, 36 environment keys) |

A real end-to-end smoke run of the manual-payment flow succeeded (purchase → operator confirmation → licence
download → **independent `openssl` verification** of the signature). Reproduce it from the manual guide rather than
trusting this line.

## 10. Open items / next steps

- Manual retest required: `LICWEB-01…LICWEB-20` (`docs/testing/features/LICENSE-PORTAL-WEBSITE.md`), notably a real
  PayOS sandbox payment, webhook duplicate/mismatch/forged cases, and **LICWEB-19 clean-profile rehearsal by someone
  other than the author** — required before General Availability.
- Device/licence reset and package upgrades are still manual (no self-service).
- Vendor-side obligation: back up `POS_PORTAL_DATA_DIR`. Losing it loses order history; installed licences keep
  working because verification is offline.
- Permissioned test `POS_PERMISSION_…`/role changes, migrations, and shared-shell changes have an active
  "`PASS` → `RETEST REQUIRED`" policy — see `AGENTS.md`.

## 11. Working alongside another workstream

More than one agent has edited this repository at the same time (menu/catalog, dining tables, customers, inventory,
and `tests/Pos.E2E.Tests/WebViewFnbRoadmapTests.cs` were/are being changed by another stream). Before committing:
check `git status`, and **stage only the files belonging to your task** (`git add -A -- <paths>`), never `git add -A`.
