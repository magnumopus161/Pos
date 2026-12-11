# Windows Debug DevTools and rendered-startup verification

Owner: Development / Support. App 1.0.0, schema 1. Last verified: 2026-10-22.

## Scope and safety

Local developer/support diagnostic, not a cashier workflow or a remote-debugging service. Windows Debug enables WebView2 native shortcuts. `--open-devtools` opens one native DevTools window after first navigation; absent/misspelled flags do not auto-open it. Release and Android do not compile this opt-in. No new role/permission, data migration, provider setting, secret, backup format or operator/trainer workflow. Feature matrix/business functionality: **No impact**. Do not distribute Debug builds as signed-release acceptance. Do not export customer storage, credentials, tokens or unredacted network payloads.

Publish the complete app to a new normal-integrity directory outside a Low-labelled workspace. Check uncompressed `wwwroot/_content/BlazorHybrid.TitleBarKit/titlebar.css` and `titlebar.js`; an executable that merely stays alive or a stylesheet at the root is not sufficient. Preserve the normal data directory and never delete its authority lock to bypass startup failure. Updating or rolling back requires stopping the old instance and switching to the complete matching binary/assets; schema and backup compatibility are unchanged.

## Manual checks

1. Start the complete Debug publish normally. Verify a visible, usable screen, a small titlebar cup icon, and no giant SVG hiding the content. DevTools must not auto-open. The supported DevTools path in this repository is step 2 (`--open-devtools`); F12/Ctrl+Shift+I is compiled in as a convenience but its key delivery is **not verified** — automation could not focus the WebView and a posted F12 to the `Chrome_WidgetWin_1` host opened nothing, so treat it as untested on your hardware rather than guaranteed.
2. Close POS normally. Start the same executable with `--open-devtools`. Verify a separate native DevTools window exists; inspect Console for red errors, and inspect Network if resources fail. Do not assume a native responding window means the Blazor UI is healthy.
3. Close/restart with `--open-devtool` (missing final s). The app must work without auto-opening DevTools. Restart without arguments and confirm the opt-in is not persisted in application data.
4. Verify stylesheet loading in Elements/computed styles: the titlebar icon must be compact and the actual titlebar stylesheet must be loaded under its RCL namespace. If absent, republish complete assets; do not rewrite design tokens to hide the packaging error.
5. If a Debug-only diagnostics build fails during native startup, retain the exit code/Event Log and do not reset user data. Native WinUI startup faults observed during investigation are not certified fixed by the deferred DevTools change. Release absence is guarded by compilation/source contracts; a signed Release/manual keyboard acceptance remains separate.
6. Cleanup: close DevTools and disposable test instances, retain only the intended normal POS instance. Synthetic E2E profiles must not replace customer data. Do not attach raw diagnostic payloads to support documents.

## Automated evidence

- `tests/Pos.Uno.Tests/TestResults/devtools-optin-contracts.trx`: **21/21 PASS**, including Windows Debug-only settings, opt-in/deferred opening, and absence of temporary console interception.
- `tests/Pos.E2E.Tests/TestResults/devtools-native-and-assets.trx`: **6/6 PASS**, no skipped tests, `POS_RUN_UNO_E2E=1`; focused `Uno diagnostics checks (DevTools are Debug-only and no longer part of the Uno app)` (default/misspelled/explicit flag, actual native DevTools window, actual titlebar CSS loading and compact SVG, hidden Blazor error UI) plus `WebViewAssetPreflightTests` (complete and missing-asset boundaries). Uses disposable real-app data and the complete fresh publish, with TEMP/TMP in a workspace test directory for Playwright.
- `tests/Pos.E2E.Tests/TestResults/titlebar-shell-regression.trx`: **2/2 PASS** — `Custom_title_bar_is_accessible_and_toggles_native_maximize_state` and `Page_navigation_preserves_shell_and_document` on the same fixed publish, i.e. the titlebar is accessible and the shell survives in-app navigation instead of being covered by an oversized icon.
- Root cause of the reported "broken screen" is recorded above: a copied `bin/Debug` folder lacks `wwwroot/_content/BlazorHybrid.TitleBarKit/titlebar.css`, so the raw viewBox SVG in `Routes.razor` has no 1rem constraint and covers the window. Publishing (not copying) fixes it; the pre-existing `WebViewApp.ValidateTitleBarAssets` guard is what kept the E2E harness from ever hitting this.
- Real normal-profile native DevTools Console inspected at the login screen: no JavaScript errors shown; Unpoly informational messages only. Runtime probe confirmed the titlebar stylesheet loaded 18 rules and the Blazor error UI was hidden. Temporary script/console capture was removed from final source.

No full operational E2E suite was run: the affected surface is Debug diagnostics and deployment asset integrity, not sales/payment/authentication logic. Physical keyboard F12 and signed-release acceptance remain manual checks; no prior business-feature UAT PASS is renewed by this evidence.
