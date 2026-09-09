# Visible Windows MAUI E2E tests

## C# WebView2 feature and UI-quality tests (no Appium required)

Requires an interactive Windows test account, installed WebView2 runtime, .NET/MAUI SDK and a Debug app build. Use a dedicated test account: app Preferences are not fully isolated. The C# harness sets CDP only on its child process and deletes only its own temporary directories.

```powershell
dotnet build src/Pos.App/Pos.App.csproj -c Debug
$env:POS_RUN_WEBVIEW_E2E = '1'
# Optional: $env:POS_E2E_APP_PATH = 'C:\path\to\Pos.App.exe'
dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --filter 'TestCategory=WebView' --logger 'trx;LogFileName=webview.trx'
```

Feature flows only: `--filter 'TestCategory=WebView&TestCategory=Functional'`.
Surface audits only: `--filter 'Name~Surface_'`.

Latest complete release selection: **273 passed / 0 failed / 0 skipped** (28m51s). Evidence: `artifacts/release-gate/us22-automated-final4/test-results/webview-tests.trx`. The selected keyboard/page-quality subset is **87/87**. Allow at least 45 minutes on slower runners; interrupted runs without final counts are not passing evidence. This automated success does not replace native DPI, physical hardware, security, rollback, P0 prerequisite, or final approval evidence.

```powershell
powershell -ExecutionPolicy Bypass -File scripts/run-release-gate.ps1 `
  -Evidence C:\secure\pos-release-evidence.json
```

Focused groups: `--filter 'FullyQualifiedName~WebViewBoundaryTests'`, `WebViewSettingsTests`, `WebViewPaymentTests`, `WebViewPaymentReconciliationTests`, `WebViewUserTests`, `WebViewCartTests`, `WebViewOptionTests`, `WebViewComboTests`, `WebViewDynamicQrTests`, `WebViewReportTests`, `WebViewHistoryTests`, `WebViewSelfOrderTests`, or `WebViewFnbRoadmapTests` for dining table, transfer-table, bar/kitchen ticket and cup-label roadmap flows. `WebViewPaymentReconciliationTests` uses the DEBUG-only `POS_E2E_SEPAY` child-process simulation; it proves the real UI/process/persistence workflow but is not live merchant certification. Restart scenarios terminate/relaunch the process using the same isolated database, reauthenticate through the login form, and open a new shift as required by the current application contract.

## Affected-test selection rule for agents

Do **not** run the full WebView E2E suite by default. Pick the smallest E2E set that covers the changed behavior, after running relevant fast unit/component tests. If `POS_RUN_WEBVIEW_E2E` is not set and tests skip, report them as skipped/not-run, not passed.

| Changed area | Fast tests first | Focused E2E filter |
|---|---|---|
| Setup/login/session/route protection/open shift | `AuthenticationTests`, `FirstRunSetupTests`, `LocalLoginTests`, `ShiftOpeningGateTests`, `SessionLogoutTests` | `FullyQualifiedName~WebViewBoundaryTests` and/or `FullyQualifiedName~WebViewUserTests` |
| Roles/users/permissions/navigation visibility | `RoleAuthorizationTests`, app authorization tests | `FullyQualifiedName~WebViewUserTests` |
| Cart, product search, notes, discounts in cart | `ConfigurableCartTests`, `DiscountsTests` | `FullyQualifiedName~WebViewCartTests` |
| FnB dining tables, table transfer, bar/kitchen ticket sending, cup labels | `DiningTableTests`, `KitchenTicketTests`, `CupLabelTests`, affected cart/payment tests | `FullyQualifiedName~WebViewFnbRoadmapTests` plus payment/settings groups only when checkout or settings persistence changed |
| Menu/products/categories/catalog persistence | `CatalogCategoryTests`, `SqliteProductStoreTests` | `FullyQualifiedName~WebViewSalesTests` plus specific catalog flow names if present |
| Options/topping/size/modifier | option-related core/store tests | `FullyQualifiedName~WebViewOptionTests` |
| Combo behavior | combo-related core/store tests | `FullyQualifiedName~WebViewComboTests` |
| Checkout/payment/cash/card/QR/wallet/split/provider reconciliation | `PaymentTests`, `PaymentProviderReconciliationTests`, `SqliteOrderStoreTests` | `FullyQualifiedName~WebViewPaymentTests`; for local QR `FullyQualifiedName~WebViewDynamicQrTests`; for SePay/reconciliation `FullyQualifiedName~WebViewPaymentReconciliationTests` |
| Receipt, printer, e-invoice, cash drawer settings | `ReceiptTests`, `ReceiptCompletionTests`, settings/store tests | `FullyQualifiedName~WebViewSettingsTests` plus payment/history tests only if checkout/history UI changed |
| Order history/orders search/export/pagination | `SqliteOrderStoreTests` | `FullyQualifiedName~WebViewHistoryTests` |
| Reports/revenue/close shift | `DailyRevenueReportTests`, `CloseShiftTests` | `FullyQualifiedName~WebViewReportTests` and/or close-shift boundary tests |
| Optional cloud sync and remote dashboard | `CloudSyncTests` | Build `Pos.App` and `Pos.Cloud`, then `FullyQualifiedName~WebViewCloudSyncTests` with real WebView enabled |
| Layout/theme/design tokens/shared components/responsive/a11y | `DesignSystemContractTests`, `AccessibilityAuditTests`, affected page component tests | `Name~Surface_` for affected surfaces; broaden if shell/layout changed |
| Cross-cutting models, SQLite migrations, order/payment lifecycle, auth/session, app shell | all relevant fast suites | Multiple affected focused groups; use full functional filter only if risk spans many flows |

Example focused run:

```powershell
$env:POS_RUN_WEBVIEW_E2E = '1'
dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --filter 'FullyQualifiedName~WebViewPaymentTests|FullyQualifiedName~WebViewHistoryTests' --logger 'trx;LogFileName=focused-payment-history.trx'
```

When reporting, include: changed areas, selected tests, omitted full-suite rationale, failures/skips, and recommended broader follow-up if confidence is still limited.

No Playwright browser installation is needed: tests connect to the app's existing WebView2 runtime. Without `POS_RUN_WEBVIEW_E2E=1` they skip, which must not be reported as a passing E2E run. CI must set this flag, fail on test failures and check executed test counts.

Screenshots, browser console/page-error logs for feature fixtures, axe JSON (including incomplete checks), and computed styles are attached to test results under the test output `webview-artifacts/` directory, separated by run/test. Keep TRX and attachments as build artifacts. Known accessibility findings intentionally fail the audits; production layout has not been changed to hide them.

See [COVERAGE.md](COVERAGE.md) for implemented cases, remaining feature coverage, standards, skills and manual review requirements. **Coverage is expanded but not complete; see the remaining-feature matrix.**

## Native Appium tests

These NUnit/Appium tests launch the real unpackaged `Pos.App.exe`, create an isolated SQLite database, and operate the visible MAUI `BlazorWebView` through Windows UI Automation. They do not replace the fast bUnit tests.

## One-time setup

1. Enable **Windows Developer Mode**.
2. Install Appium and its Windows driver:

   ```powershell
   npm install -g appium
   appium driver install windows
   ```

3. Install Microsoft **WinAppDriver 1.2.1** as Administrator from:
   `https://github.com/microsoft/WinAppDriver/releases/download/v1.2.1/WindowsApplicationDriver_1.2.1.msi`

   The runner also accepts a non-admin administrative-image extraction at:
   `%LOCALAPPDATA%\WinAppDriver\Windows Application Driver\WinAppDriver.exe`.

## Watch the tests

From the repository root:

```powershell
.\scripts\run-e2e.ps1
```

Slow the actions down to make every click easier to follow:

```powershell
.\scripts\run-e2e.ps1 -StepDelayMs 1500
```

Run one feature:

```powershell
.\scripts\run-e2e.ps1 -Filter "FullyQualifiedName~Menu_option_group"
.\scripts\run-e2e.ps1 -Filter "FullyQualifiedName~Sales_card"
.\scripts\run-e2e.ps1 -Filter "FullyQualifiedName~History_date"
```

Capture the full design-review screenshot pack for UI/UX fixes. This mode launches the MAUI app per route and captures the native window directly, so it does not need Appium/WinAppDriver UI automation:

```powershell
.\scripts\run-e2e.ps1 -CaptureScreenshots -StepDelayMs 4000
```

By default screenshots are written to `artifacts\design-screenshots`. Override with `-ScreenshotDir C:\temp\pos-shots`.

Each test gets a fresh temporary database and removes it afterward. A screenshot is written to the test output `screenshots` directory when a test fails. The app only honors the `--e2e-data` database override in Debug builds.
