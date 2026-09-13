# PROJECT MEMORY

Durable context for AI agents working on **Pos**. Read this before starting work; update it when a decision,
invariant, or verified baseline changes. It is not a changelog — only facts that change how future work must be done.

Last updated: 2026-09-13 (working tree: US-03 removal + US-27 validation/stacking E2E in progress).

---

## 1. Product direction (settled — do not re-litigate)

- Pos is an **offline-first, local-first F&B POS** for small and medium cafés/restaurants (single shop, or a small
  chain where **each branch runs its own local SQLite**). Large chains needing realtime cloud are explicitly out of scope.
- US-27 promotion/coupon validation must be field-local in the editor dialogs: coupon errors such as `Mã coupon phải có ít nhất 3 ký tự.` render directly under the related input with invalid state/`aria-invalid`, not only as a dialog-bottom form error. US27-08 is PASS (AUTOMATED) from `WebViewPromotionTests.Promotion_invalid_values_stay_open_and_cancel_does_not_create_rule` against `C:/tmp/pos-build-us27-final/.../Pos.App.exe`, covering invalid promotion validation plus coupon code `AB` showing the field-local error under **Mã coupon**.
- US27-04 is PASS (AUTOMATED) from `WebViewPromotionTests.Loyalty_redeem_live_reserves_points_and_discounts_exact_amount_before_payment`: exact cart is subtotal `100.000 ₫`, coupon `-10.000 ₫`, loyalty `-5.000 ₫`, promotion recalculated `-9.500 ₫`, VAT `6.040 ₫`, total `81.540 ₫`; loyalty ledger has reserve `-5`, no redeem before paid, available points `95`.
- US27-06 is PASS (AUTOMATED) after fixing loyalty reservation idempotency for cancel/reuse: each Apply loyalty redemption attempt now uses a distinct idempotency key so reusing the same points after a pre-payment release does not resurrect the already-released reservation. `WebViewPromotionTests.Coupon_and_loyalty_release_before_payment_allows_exact_reuse_without_paid_side_effects` passed, and the combined US27-04/06/07 rerun passed 3/3.
- US27-07 is PASS (AUTOMATED) from `WebViewPromotionTests.Paid_coupon_and_loyalty_refund_reverses_usage_once_with_exact_ledgers`: refund reverses coupon usage to 0, refunds redeemed points +5 exactly once, claws back earned paid-order points -755 exactly once, and returns available points to 100. Two Reverse ledger rows are expected because both the original Reserve and Earn rows are reversed once.
- US27-09 is PASS (AUTOMATED) from `WebViewPromotionTests.Disabled_unavailable_and_stacking_rules_explain_exact_application` against `C:/tmp/pos-build-us27-final/.../Pos.App.exe`: same-group non-combinable 10% vs 5% promotion excludes the lower rule with an explanation, disabled and minimum-not-met rules show explanatory notes, changing the 5% rule to a different group applies both discounts, and cart totals are exactly `97.200 ₫` then `91.800 ₫`.
- US02-01 is PASS (AUTOMATED) from a slow observation WebView run passing 3/3 with `POS_RUN_WEBVIEW_E2E=1 POS_E2E_STEP_DELAY_MS=5000`: table A→B transfer, split preview `48.600 ₫`/`48.600 ₫`, merge back to `97.200 ₫`, multiple open bills, split/merge persistence, restart and reopening a saved bill. US02-02 is PASS by user confirmation on 2026-09-13. US02-03 is PASS (AUTOMATED): bill/open-bill operations are core selling/payment functionality and intentionally have no feature toggle; a focused WebView rerun passed 3/3 against `C:/tmp/pos-build-feature-toggles/.../Pos.App.exe` after the optional-module toggle framework was added. US02-04/05/06 are PASS (AUTOMATED) from a focused WebView rerun passing 3/3: settings-only user without `SalesAccess` cannot open `/`, open bills survive split/merge/restart/reopen, and checkout lock/back/cancel-empty-session recovery reopens the bill without duplicate payment/order mutation.
- Product packaging rule: core menu management + order/payment/open-bill/checkout are always-on baseline features. Other operational modules are admin-configurable on/off even when included by the purchased licence package, so Lite/Standard/Pro customers can hide features they do not use and reduce UI clutter. Licence/package controls the maximum entitlement; local feature toggles control which entitled modules are visible/active on that store. Current optional toggles include reservations, self-order, online orders, reports/history/orders, cash ledger, shifts, workforce, financial corrections, payment reconciliation, e-invoices, promotions, pricing/service charge, dining tables, branch reports, inventory-family modules, customers, hardware support, data protection, data onboarding and support diagnostics; disabled module navigation is hidden and direct routes fail closed.
- US-23 `/reservations` editor validation must be field-local for identifiable field errors: customer name, phone, start time, end time, and party size errors render below the corresponding input with invalid state/`aria-invalid`; conflict/overbooking remains form-level. Reservation start/end time inputs use the same compact library `Input Type="time" step="60"` pattern as pricing. US23-02 is PASS by user confirmation on 2026-09-13.
- US-23 reservations/waitlist/deposits are local features with no separate module toggle/provider sandbox in the current build. US23-03 is PASS (AUTOMATED) for all applicable behavior from a full focused WebView run passing 7/7 with `POS_RUN_WEBVIEW_E2E=1 POS_E2E_STEP_DELAY_MS=3000 --filter "FullyQualifiedName~WebViewReservationTests|Name~reservations"`: authorized reservation/waitlist/deposit flows stay available and `/reservations` fails closed for a cashier without reservation permission. US23-01 and US23-05 have slow WebView evidence from `WebViewReservationTests` 2/2 passing; US23-06 has Core evidence from `ReservationTests` 6/6 passing for idempotent/retry/fault recovery contracts.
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
`Pos.Commercial.*` test projects. US-12 remote dashboard/cloud-sync guides and implementation artifacts are removed
from current documentation; do not add customer-facing US-12/cloud-dashboard docs unless a new product decision reverses
the local-first/no-cloud scope. `Directory.Packages.props` and all `packages.lock.json` were removed:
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
- 2026-09-13 requested US-02/03/04/05/13/14/16/17/18/19/22/23/25/27/28/29/33 automated verification was documented in the corresponding `docs/testing/features/US-*.md` guides. Passing evidence includes focused WebView/Core runs for US-02/03/04, US-13, US-16/17, US-19, US-23, US-25, US-27 partial live coupon/cart cases, US-28, US-29, plus `ReleaseQualityTests` for US-22. Do not present the full requested set as passing: US-14 online order E2E failed with `Sequence contains no matching element`; US-05/US-33 report/sales/payment/history flows are blocked by a checkout/session issue where `/checkout` shows an empty order code, disabled `Xác nhận thanh toán`, and `Nhập đủ tiền khách đưa.`. US-12 remains out of product scope and has no valid E2E/doc guide. User manually confirmed US27-01 coupon creation OK on 2026-09-13; the US-27 guide was corrected because the current `/promotions` UI has no reason/publish field and promotion rules are bill-level by minimum spend/priority/stacking, not item-scoped (no product selector). The promotion stacking group UX should not expose a raw auto-filled `default` text box: it now uses a searchable choice list (`Mặc định`, `Happy hour`, `Thành viên`, `Hóa đơn`, `Coupon`, existing groups) plus an explicit `Tùy chỉnh…` path for user-defined groups. User manually confirmed US27-02 and US27-03 OK on 2026-09-13; US27-05 is PASS (AUTOMATED) from `WebViewPromotionTests.Live_cart_applies_promotion_and_coupon_reserves_releases_then_consumes_once` rerun with `POS_RUN_WEBVIEW_E2E=1` and `POS_E2E_APP_PATH`, covering checkout reserve/release/re-reserve, cash payment, and coupon usage consumed exactly once. A focused WebView rerun for permission/restart/recovery evidence passed 17/17, including US-03 kitchen ticket persistence/idempotency and US-27 promotion create/edit/toggle/restart plus live coupon consume. The full expanded protected-route permission rerun passed 23/23 for routes such as `/promotions`, `/reports/daily`, `/branch-reports`, `/data-protection`, `/financial-corrections`, `/cash-ledger`, `/einvoices`, `/support`, `/hardware-support`, `/payment-reconciliation`, `/data-onboarding`, `/workforce`, `/self-orders`, and `/users`; an earlier failed attempt was transient and was superseded by this rerun. US-03 remains a useful optional F&B module for shops with separated bar/kitchen roles; for very small shops it should be marked not applicable in UAT rather than deleted from the product docs. US-12 cloud dashboard references must stay removed from feature guides; `tests/Pos.E2E.Tests/COVERAGE.md` now keeps only a no-cloud removal note, not historical cloud evidence.
- 2026-09-12 UAT documentation note: `docs/testing/features/US-24-CONTEXTUAL-PRICING.md` has been rewritten from a vague backfilled checklist into explicit screen-by-screen UAT steps for `/pricing`, sales, history/receipt, priority conflicts, service-charge VAT treatment, validation, permission denial, restart/offline and recovery. Pricing management UI should default timezone fields to `TimeZoneInfo.Local.Id`, use shortened/truncated searchable timezone combobox labels so the field stays inside the dialog, and follow the component library time example by using library `Input Type="time"` styled with `appearance-none`/hidden picker indicator for time-of-day; do not use the custom Air Datepicker `TimePicker` approach because invalid text like `fafds` can still reach `TimeOnly.Parse`. Price book/service charge range validation must reject `Hiệu lực từ` after `Hiệu lực đến` with `Hiệu lực từ phải nhỏ hơn hoặc bằng hiệu lực đến.` as a field-local `FieldError` directly under the effective-date picker, and when the dates are the same it must also reject start time >= end time with a field-local error directly under the end-time input; these must not appear as form-level bottom errors. Field-specific pricing validation such as `Mã rule là bắt buộc.`, name, channel, price, priority/version, service-charge value/minimum/group must render directly under the relevant field instead of the dialog bottom. User confirmed US24-01/02/03/05/08 OK manually on 2026-09-13. US24-04 is PASS (AUTOMATED) from `WebViewPricingTests.Published_price_book_and_service_charge_apply_and_survive_restart` rerun with `POS_RUN_WEBVIEW_E2E=1` on 2026-09-13. US24-09 is PASS (AUTOMATED) from `WebViewPricingTests.Dine_in_only_price_rule_does_not_apply_to_takeaway_cart`, run with `POS_RUN_WEBVIEW_E2E=1 POS_E2E_STEP_DELAY_MS=1500`, verifying a Tại bàn-only price book does not apply to a takeaway cart. US24-06 is PASS (AUTOMATED) from slow WebView `Fixed_non_taxable_service_charge_stacks_with_percentage_and_empty_cart_has_no_fixed_charge`. US24-07 is PASS (AUTOMATED) after rerunning slow WebView `Override_price_recalculates_percentage_service_charge` for price book -> override -> percentage service-charge recalculation and `Pos.Core.Tests` pricing suite for order snapshot/receipt/audit pricing contracts. Focused US-24 WebView evidence on 2026-09-13 passed for US24-10 permission denial, US24-11 restart persistence, and US24-12 stale-preview/retry/published-version recovery. After the user reported US-27 and lower README-listed guides were also vague, the generic UAT guides across `docs/testing/features/US-01`, `US-02..06`, `US-11`, and `US-13..34` were clarified with mandatory route/data/happy-path/validation/permission/restart/retry/downstream detail sections while preserving existing manual/automated statuses. No newly clarified case is manually confirmed by this documentation-only change. User confirmed `US08-18 ok`; `docs/testing/features/US-08-INVENTORY.md` marks US08-18 PASS. `docs/testing/features/US-09-RECIPES.md` was expanded to explicit screen-by-screen UAT steps because the prior recipe/auto-deduct cases were still too vague. User confirmed US09-01/03/04/05/06/11 OK. US09-13, US09-14, and US09-16 are PASS (AUTOMATED): the focused recipe test uses browser-context offline mode after a real app restart, verifies persisted history/stock/a single sale movement, guards payment double-click idempotency, and reconciles the paid recipe's revenue/COGS/gross-profit snapshot before and after a later recipe edit. User reported the `Khôi phục` button in ingredient groups had no icon; InventoryManagement.razor now uses the supported `history` icon for that button and user confirmed `US08-17 ok`, so US08-17 is PASS. `docs/testing/features/US-07-LOYALTY.md` was rewritten into an explicit screen-by-screen loyalty UAT guide because the original backfilled cases were vague; it now states where to configure loyalty, create/attach customers, view points, redeem, adjust/reverse, and verify history/ledger. `OrderScreen.razor` now checks recipe stock at product add-to-cart time whenever US-8 inventory and US-9 recipes are enabled (not only when US-11 hard block is on), using the effective recipe for the selected configuration plus current cart quantities; enabling AllowNegativeStock permits adding anyway, while checkout/RecordSale remains the final authoritative guard. Recipe math now treats a selected product+size/variant recipe as the final formula that replaces that product's default recipe; if no selected product+variant recipe exists, the product default recipe is used. User rejected the mental model of separate topping/add-on recipes for size formulas, so future recipe UX must keep explicit per-size/per-variant final formulas rather than base + additive option thinking. US09-07/08/10/12/15 are PASS (AUTOMATED): the recipe editor E2E now verifies edit persistence plus cleanup and 11-group filtering/pagination/responsive behavior; Core verifies one default plus three large-variant items across two ingredients; focused WebView verifies paid deduction, variant replacement and immediate insufficient-stock blocking; permission E2E covers both missing SettingsManage and missing SalesAccess. `Recipe_sale_offline_restart_retry_history_and_gross_margin_snapshot_remain_consistent` verifies US09-13/14/16 offline/restart persistence, payment double-click idempotency, history/ledger audit, and immutable paid-sale stock/cost snapshots after later recipe edits. `Stock_override_requires_permission_is_idempotent_and_persists_offline_restart` verifies US11-06/07/08/11: AllowNegativeStock only bypasses add-to-cart stock validation for an actor with InventoryOverride, override use shows a warning, the paid movement records order/actor once, and stock/alerts persist through an offline restart. User confirmed US08-07 and US11-01/02/03/04/05/06/07/09/10 OK after the follow-up UX change that renamed the settings toggles to **Chặn nhân viên bán món hết hàng** and **Cho quản lý duyệt bán vượt tồn**, added explanatory copy for using both together, and changed configurable product card badges from hard **Hết món** to soft **Kiểm tra khi chọn** while still validating exact selected configuration at add-to-cart time. `Stock_override_requires_permission_is_idempotent_and_persists_offline_restart` was rerun with `POS_RUN_WEBVIEW_E2E=1` after that UX change and passed, restoring PASS evidence for US11-08/11 plus the automated portions of US11-06/07. The local developer profile was seeded through public SQLite stores with `Bột US11` (20 g, minimum 10), `Bánh US11` (10,000 VND, 2 g recipe), and `Nước lọc US11` (no recipe) for manual US11-01 onward. User confirmed US07-01 through US07-11 OK, and later confirmed US07-14/15 OK, so `docs/testing/features/US-07-LOYALTY.md` marks US07-01..11 and US07-14/15 PASS; US07-12 and US07-13 are PASS (AUTOMATED). `/customers` now has a persisted **Danh mục hạng thành viên** backed by `ICustomerTierStore`/SQLite `customer_tiers`, and customer tier editing uses the shared `PosCombobox` from that catalog only (not stale assigned values). Renaming a tier migrates currently assigned customers from the old tier name to the new one, and the UI blocks deleting a tier currently assigned to any customer before calling the store, preventing stale extra choices such as an old `Thành viên VIP` label after a rename. Member/discount dialogs now have scrollable bodies and aligned coupon/loyalty action buttons; discount dialog buttons use supported icons (`badge-check`, `banknote`, `check`) instead of unsupported icon names. Focused E2E `Loyalty_item_count_policy_persists_and_earns_only_after_paid_order` passed with `POS_RUN_WEBVIEW_E2E=1`; `WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied` also passed with `POS_RUN_WEBVIEW_E2E=1` for 11 route-denial cases including `/customers`. The local developer profile also has US07 UAT data: loyalty policy item-count 7 points/item, redemption 1,000 VND/point, customers `0900000707` (`Khách loyalty UAT-US07`, paid earn `ORD-US07-EARN`, paid redeem `ORD-US07-REDEEM`, +3 adjust), `0900000710` (0 points), `0900000711` (3 points), `0900000714` (tier-edit test), and product `Trà loyalty UAT-US07` (20,000 VND).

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
