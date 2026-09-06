# E2E coverage and UI quality contract

## Status — expanded functional suite, NOT full feature coverage

All new test orchestration and assertions are C# / NUnit. Playwright .NET drives the **real Windows MAUI application's WebView2**, not a substitute website or bUnit render. Small JavaScript expressions inside C# query browser-only APIs (computed styles, fonts, focus). axe-core is a JavaScript accessibility engine invoked through its C# package. Appium tests remain available for the native accessibility tree and window integration.

Each new test owns a process, temporary SQLite directory and WebView2 profile. Authenticated surface audits use the existing Debug-only bootstrap; the first-run functional flow does not bypass setup or login. Tests do not use the shop's database. MAUI Preferences are not fully isolated by the SQLite/profile directory: the existing bootstrap clears the remembered username. Run on a dedicated Windows test account, not a live cashier workstation.

### Implemented

- Actual UI setup → login → open shift.
- 30 boundary cases: invalid setup/login, anonymous direct-route protection, opening cash invalid/min/max, presets/clamping/reset, closing cash validation and match/short/over reconciliation with required reasons, restart requiring reauthentication.
- 13 settings cases: VAT invalid/min/max/decimal and process persistence, malformed/overlapping shift times and reset, seller validation/persistence, receipt configuration, file-preview print success, unconfigured drawer failure, disabled cash method absent from checkout.
- 13 payment cases: QR/card/wallet reference and confirmation requirements, whitespace reference rejection, persisted paid order after restart, split allocation and tender boundaries/change, method-switch reset, keypad cap/backspace/exact cash, unpaid checkout session recovery, empty checkout redirect.
- 13 users/roles cases: credential validation, case-normalized duplicate username, self-disable guard, edit preserving password, inactive login rejection, role create/search/cancel, explicit cashier role assignment and six hidden-navigation/direct-route permission denials.
- 5 cart cases: identical-line merge, quantity/remove at zero, distinct notes/edit-to-merge, clear, search/category/cancel, 10%/20% discounts requiring reason and VAT recomputation/reset.
- 9 option, 8 combo and 2 local dynamic-QR cases (details in focused execution evidence below).
- 9 report cases: cash/split payment reconciliation after restart (revenue, count, average, VAT, product, employee and tender amounts), previous-day/shift/cashier filters, blank/future date rejection and recovery, immutable product/option snapshots after catalog edits, peak-hour/range/CSV coverage, and manual-discount metrics/export.
- 12 focused FnB US-1–US-4 cases: area/table CRUD and all statuses, table/payment/takeaway lifecycle and restart persistence, transfer plus discounted split/merge totals and payment locking, station routing and immutable ticket details, incremental/cancel/reprint kitchen lifecycle, label feature/profile persistence, complete non-financial preview content, and item reprint without cart duplication.
- 7 history/orders cases: code/cashier/product search, no-match reset, previous-day empty/export-disabled state, future-navigation guard, cancelled/refunded filters excluding paid sales, receipt snapshot after catalog changes/restart, nine-sale pagination without missing/duplicate orders and last-page filter reset.
- Wrong password → error → successful retry.
- Category/product creation → product edit → search miss/hit → archive.
- Product → cart → cash checkout, underpayment disabled → saved order in history.
- Product dialog keyboard activation, focus containment in both directions, Escape, focus restoration.
- 11 initial surfaces × 3 CSS viewport widths (1440, 1024, 390): readiness, screenshot, axe, horizontal page overflow, font loading and card/dialog background token checks.
- JSON inventory of rendered font family/size/weight/line-height, foreground/background, radius and shadow.

The style inventory is evidence, not yet a full cross-page typography or visual regression assertion. A screenshot without an approved comparison baseline is **not** a visual regression test. Surface audits do not exercise every control on a page. Empty states alone do not cover populated/loading/error states.

### Execution evidence

#### Checkout/setup design expansion
- Added 22 design cases and 7 checkout edge cases in C#: five payment methods, initial/selected-hover/ready states, 320–1440 CSS widths, large tender values, Vietnamese names/notes, local QR pending/unknown/error, setup default/error, and setup typography compared to the product editor.
- Assert rendered axe violations, loaded fonts, role-based type limits, text clipping, button target minimums, page overflow, shared panel spacing, and payment-action hit testing. Screenshots are review evidence, not approved pixel-diff baselines or full WCAG certification.
- Before fixes: 16/16 initial design cases failed; cash keypad white-on-sand contrast 1.13:1, setup labels 16px. Fixed library button variants, shared form typography/spacing, missing checkout main landmark, narrow cash amount layout and phantom customer-icon padding. Disabled actions retain readable neutral text.
- Rebuilt MAUI app: `TestResults/checkout-design-regression.trx`: **45 passed / 0 failed / 0 skipped** (29 new cases plus existing payment/QR and first-run regressions). Covers stale unavailable/archived products, changed-cart totals, rapid double-confirm persistence and method-switch customer/note preservation.
- Intermediate test bugs corrected: checkbox font is not text-input typography; navigation readiness; hidden calendar table rows excluded from order-row counts; recovery vs validation alerts disambiguated. No app failure suppressed.
- Full all-feature/surface suite not rerun in this expansion. Existing sidebar narrow-layout and dialog-keyboard findings remain unresolved.

#### Bug-fix verification (latest)
- Production fixes: receipt character-column/mm conversion; viewport zoom restriction removed; setup main/heading; report select labels; sidebar navigation landmark; invalid radio aria-pressed removed; login/open-shift text and inactive-tab contrast; accessible sales/login/open-shift headings. No bulk density or layout restyling.
- Rebuilt actual MAUI app. `TestResults/bugfix-functional.trx`: **113 passed / 1 failed / 0 skipped, 114 total** (112 functional, one keyboard, one sales surface audit). Both 58/80 receipt restart cases pass, including previously unreachable invoice-mode assertion. All functional cases and sales surface audit pass. Keyboard test fails with focus escaping product dialog at Tab step 7; unresolved, not suppressed.
- `TestResults/bugfix-verified.trx`: eight passes (receipt widths, setup/report/login/users desktop and login/open-shift narrow audits); sales heading-order failed in that intermediate run and then passed after adding a menu section heading in the latest run.
- Narrow main-area failure localized via `readiness.json`: library `Styles/ui.behavior.css` mobile sidebar width 100% consumes the entire flex row, leaving main width zero. No speculative mobile layout workaround applied yet. Other surfaces need a fresh full audit after final fixes.
- Earlier paper-width failure descriptions and audit counts below are historical, superseded by these verified results. Intermittent Blazor error remains undiagnosed; do not claim it fixed.

- Latest focused catalog/QR run: **19 passed / 0 failed / 0 skipped** (2m39s), `TestResults/catalog-qr-expanded.trx`. Nine option cases cover invalid names/selection bounds, blank/duplicate values, persisted required/optional assignments and surcharge totals. Eight combo cases cover invalid numeric inputs, no-slot rejection/cancel, persisted allowed-product/required-quantity configuration and completed combo sales. Two local dynamic-QR cases cover exact payload amount, pending/unknown status, same-session recovery, manual confirmation, duplicate-create prevention and stale split amount rejection.
- Latest complete functional + keyboard run: **111 passed / 1 failed / 0 skipped, 112 total** (14m15s). Evidence: `TestResults/webview-functional-112-complete.trx` and `.log`. All 14 new report/history cases passed. Per-test screenshots and console/page-error logs are attached under `webview-artifacts`.
- Earlier 112-case attempt was terminated at the tool's 15-minute limit and has no completed TRX; do not count it as a successful suite run. `TestResults/webview-functional-112.log` records the paper-width failure and an intermittent unhandled Blazor error after login/open-shift during the receipt-snapshot restart test. That test passed in both the initial focused run and the subsequent complete run. Root cause remains unknown; it is not considered fixed. Console/page-error collection was added for future recurrence (events before CDP attachment are not captured).
- Historical 79-case run: **78 passed / 1 failed / 0 skipped** (10m43s), `TestResults/webview-functional-expanded.trx`.
- Remaining functional failure: `Receipt_seller_validation_and_saved_configuration_survive_restart`. Saved paper width reloads with no selected value: `Settings.razor` loads `Printer.PaperWidth.ToString()` (32/48 character columns) into a select whose values are 58/80 millimeters. Seller fields persist successfully before this assertion. Invoice-mode persistence assertion comes after it and is **not reached**. No production fix or test suppression applied.
- Restart tests retain the isolated database/profile and kill/relaunch the actual app without bootstrap. The current login contract clears in-memory WorkSession; tests explicitly open a new shift when accessing protected settings/history after login. This does not claim crash recovery of an existing shift/cart.
- Intermediate failures caused by missing open-shift setup, change-event blur, incorrect selector/role assumptions and missing discount reason were corrected in test code, then rerun. Production receipt failure remains red.
- Full surface run: **33 failed / 0 passed**, not skipped. 27 reached the audit; six narrow-width cases timed out on a hidden page heading. Failures remain visible, not waived or repaired by changing production CSS.
- Confirmed axe IDs include `meta-viewport` (zoom disabled), `color-contrast` (login/open shift/users), `aria-allowed-attr` (open shift), `select-name` (daily report), and landmark/heading best-practice findings.
- Narrow-width heading visibility failures: orders, history, report, settings, users, close shift. Investigate viewport behavior and layout using attached screenshots before prescribing a fix.
- Original Appium suite was not executed in this implementation pass.

## Feature completion matrix

| Area | Still required beyond implemented cases |
|---|---|
| Setup/auth | Remember-account persistence, password reveal, throttle/lockout and expiration, concurrent first setup, Unicode/length boundaries |
| Authorization | All permission claims; hidden navigation AND blocked direct routes/actions; role changes; admin safeguards |
| Shifts | Overnight business-date/time boundaries, disabled/all-disabled templates, handover notes, crash recovery of existing shift, closed-shift immutability |
| Categories | Rename, duplicate, deactivate, archive with assigned products, ordering/filter persistence |
| Products | Invalid price/name, availability, archive filter/restore if supported, image upload/remove/invalid file, restart persistence |
| Options | Group/value edit/archive, multi-select maximum interaction, reorder, inactive values, insufficient active values after assignment, option-based line merging |
| Combos | Edit/archive, slot reorder, category eligibility, product/option/surcharge flags and amounts, inactive items, option requirements within slots |
| Cart | Option-based merge/distinction, long names, inventory changed before checkout, cart persistence/crash behavior |
| Discounts/VAT | Fixed/percent bounds, line/order adjustments, rounding, inclusive/exclusive VAT, audit totals |
| Payments | Integrated provider failure/success (local adapter only returns pending/unknown), expiration/cancel UI if supported, simultaneous/double-submit idempotency, additional disabled-method combinations, interrupted payment/process recovery |
| Receipts/devices | Print failure/retry, cash drawer failure, invoice failure/retry; sandbox contract tests separate from physical device checks |
| Orders | Populated non-paid states. Cancel/void/refund transitions, reason/permission and post-cancel totals cannot currently be driven through UI: status enums/filter labels exist but no cancel/refund UI action was found. Keep these as missing features/coverage, not passing or skipped E2E cases. |
| History/reports | Calendar month/year/leap-day boundaries, multiple cashiers and shifts/day reconciliation, non-paid populated totals, CSV escaping edge cases, shift-report drill-down |
| Settings | All payment flags off, every flag's persistence, provider configuration/health, active shift boundaries; fix and rerun failing paper-width persistence before claiming receipt settings coverage |
| Users/roles | Role delete/in-use protection, permission change/relogin semantics, role deactivation, admin-role protection, password reset/new-password login, custom role combinations |
| Routes/shell | Access denied, not found, back navigation, sidebar collapse/mobile navigation, native window resize/DPI |

For every feature add happy path, invalid input, unavailable/disabled state, persistence where relevant, and permission denial. Assert user-visible results and persisted effects, not only that a click completed. Bootstrap may arrange unrelated state but must not perform the behavior under test.

## UI / a11y acceptance rules

Sources of truth: root `AGENTS.md`, `src/Pos.App/Styles/app.tailwind.css`, `wwwroot/brand.css`, `wwwroot/compact.css`, and the product add/edit dialog. Do not import a skill's generic fonts, dark theme, shadows, oversized controls or palette into this compact flat POS.

Next contracts to implement:

1. Compare equivalent page titles, fields, buttons, tables and editor dialogs against a reviewed role/state specification: family, loaded Vietnamese glyphs, size, weight, line-height, spacing, borders and radii. Not every text element should have the same size.
2. Verify semantic foreground/background tokens in default/hover/focus/selected/disabled/error states. Keep focus outlines separate from forbidden decorative shadows.
3. Text contrast WCAG AA: 4.5:1 normal, 3:1 large (24 CSS px normal or about 18.67 CSS px bold), not 18px normal. Non-text contrast 3:1 where required. Handle alpha/composited backgrounds; don't compare raw hex tokens alone.
4. WCAG 2.2 target-size rules and exceptions, accessible names, role/state, label/error association, keyboard order, visible/unobscured focus, dialog accessible name and focus return, radio/select keyboard behavior.
5. Responsive desktop/narrow, long Vietnamese text, content scrolling, no unintended overlap/clipping, 200% zoom and 320 CSS px reflow where applicable. CSS viewport emulation is not native DPI or Windows resizing coverage.
6. Review and approve screenshot baselines before pixel-diff gating. Fixed WebView2 version, viewport, DPI, seed data and time; mask only volatile IDs/timestamps. Never auto-approve a failing image.
7. Manual NVDA + native UIA checks, Windows high contrast, reduced motion, zoom, color-independent status meanings and UX review. Record reviewer/results; automated success cannot certify WCAG conformance or aesthetic quality.

Axe currently uses `RunAxeLegacy`: normal axe aggregation creates a new browser page, unsupported by WebView2. This compatibility API is deprecated. Cross-origin frames are not fully audited; inspect `Incomplete` and `frame-tested` results and keep migration on the maintenance backlog. No rule exclusions or baseline suppressions are configured. Axe's default scan includes both enabled WCAG rules and best-practice rules; these are not all legal conformance failures.

## Skills researched

- Existing [accessibility](https://skills.sh/addyosmani/web-quality-skills/accessibility): evidence-led WCAG audit. Read; use W3C criteria for exact thresholds.
- Existing `ui-ux-design-system` (`dhananjaym182/ai-ui-design-skills`): consistency checklist. Read; project design rules override conflicting generic defaults.
- Installed locally [playwright-blazor-testing](https://skills.sh/aaronontheweb/dotnet-skills/playwright-blazor-testing): C# selectors, Blazor waits, diagnostics. Read; adapt web examples to WebView2 (no standalone browser/server).
- Additional candidate [design-system-patterns](https://skills.sh/wshobson/agents/design-system-patterns): found, not installed/reviewed.
- Additional candidate [a11y-playwright-testing](https://skills.sh/fugazi/test-automation-skills-agents/a11y-playwright-testing): found, not installed/reviewed.

The installed skill CLI reported a Snyk High Risk badge. Its Markdown was reviewed before using its guidance; no scripts from that skill were executed. Skills are guidance, not validators or evidence of conformance.
