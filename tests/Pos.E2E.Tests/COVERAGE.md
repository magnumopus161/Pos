# E2E coverage and UI quality contract

## Status — full 273-case release WebView suite green; release candidate remains No-Go

Latest complete real-app gate: `artifacts/release-gate/us22-automated-final4/test-results/webview-tests.trx` — **273 passed / 0 failed / 0 skipped** in 28m51s. Its selected keyboard/page-quality subset is **87 passed / 0 failed / 0 skipped**. This supersedes older failing full-suite counts below; explicit feature gaps and required manual release evidence remain open.

### US-30 documentation gate

US-30 changes no route, shared UI, product behavior, persistence or E2E bootstrap, so no new WebView case applies and the prior 273-case real-app result is not rerun or re-labeled as new evidence. `DocumentationQualityTests` executes pass/fail fixtures for complete docs, missing sections, broken links, undocumented code/script environment keys and suspicious secret assignments. `scripts/test-documentation.ps1` validates the repository's 30/30 manual guides and emits `documentation-evidence.json`; `ReleaseQualityTests` proves that automated documentation evidence cannot replace the required signed non-author clean-machine dry-run. Applicable feature guides map back to the existing named real WebView groups below.

### Route/action inventory (2026-09-06 repair audit)

| Page/route | Primary executed coverage | Remaining explicit gap |
|---|---|---|
| Setup `/setup` | `WebViewBoundaryTests`, design audits | Concurrent setup |
| Login/logout `/login`, `/logout` | `WebViewInteractionTests`, `WebViewBoundaryTests` | Throttling/expiry |
| Open/close shift `/open-shift`, `/close-shift` | `WebViewBoundaryTests` | Crash resume |
| Reservations `/reservations` | `WebViewReservationTests` create/search/edit, conflict override/audit, waitlist/check-in, deposit receive/refund/forfeit/application, paid checkout and restart; `WebViewUserTests` cashier denial; responsive axe surface audits | Physical front-desk UAT |
| Table QR self-order `/self-orders` + LAN guest API | `WebViewSelfOrderTests` issue/encode QR, guest menu/server price, submit, source/table queue and automatic kitchen routing; `SelfOrderTests` expiry/rotate/idempotency/options/audit; role denial and surface audit | Physical phone scan and trusted-LAN/firewall UAT |
| Delivery/online orders `/online-orders` | `WebViewOnlineOrderTests` mapping failure, idempotent reprocess, kitchen dispatch, provider-paid completion and channel report; `OnlineOrderTests` mapping/payment/stock exceptions and SQLite persistence; permission denial plus responsive/axe audits | Real partner API/credential/contract certification; COD adapter workflow |
| Sales `/` | cart, option, combo, discount, FnB and inventory groups; hard stock block and authorized override | Automatic refund transition remains outside sales page |
| Checkout `/checkout` | `WebViewPaymentTests`, checkout-edge, local QR, and `WebViewPaymentReconciliationTests` verified SePay simulation | Live merchant/provider certification |
| Orders `/orders` | `WebViewHistoryTests` search/reset/pagination | UI cancel/refund actions |
| History `/history` | `WebViewHistoryTests` combined reset/date/snapshot | Refund reversal workflow |
| Report `/reports/daily` | `WebViewReportTests` | Inventory margin drill-down |
| Promotions `/promotions` | `WebViewPromotionTests` create/edit/cancel/validation/toggle/restart plus live promotion and coupon reserve/release/consume; loyalty earn/redeem/reversal in `WebViewFnbRoadmapTests` | Cross-device coupon-limit synchronization |
| Menu `/menu-management` | catalog/option/combo groups; `Menu_combined_filters_clear_to_defaults_and_restore_first_page` | Restore archived entities |
| Inventory `/inventory` | optional inventory FnB test covers ingredient edit/count, supplier fields/receipt, product+option recipes, hard block and override; Core accounting matrix covers reversal/snapshots | Multi-line receipt convenience UI |
| Settings `/settings` | `WebViewSettingsTests`, FnB roadmap including loyalty policy, adjustment and order reversal | Additional permission-denial combinations; the legacy cloud settings card is hidden unless `POS_ENABLE_LEGACY_CLOUD_SETTINGS=1` and is internal-only |
| Remote dashboard (removed) | **Removed 2026-09-11** with the local-first/no-cloud pivot: `src/Pos.Cloud` and `WebViewCloudSyncTests` no longer exist, so the dashboard has no E2E coverage | Reintroducing any vendor cloud dashboard requires a new approved spec, hosting plan, security review and fresh E2E evidence |
| Hardware support `/hardware-support` | `WebViewHardwareSupportTests` covers bounded receipt/label/drawer/network outcomes, retry, restart logs, permission denial, diagnostic export and narrow layout; `WebViewCommercialSafetyTests` sends a paid order over TCP 9100 through CrossEscPos 1.2.0 and saves the rendered receipt | Physical receipt/label/drawer certification and native device disconnect/recovery remain manual onsite evidence |
| Support/distribution `/support` | `WebViewDistributionTests` covers version/schema/channel visibility, signed license import, restart persistence, expired-license new-sale blocking and retained support access; `WebViewCommercialSafetyTests` covers device probes and redacted diagnostic export | Production CA-backed signing and dedicated clean-machine install/upgrade/uninstall retention remain release-runner evidence |
| Workforce `/workforce` | `WebViewWorkforceTests` covers clock-in, break, restart recovery, clock-out, schedule persistence and reasoned correction; Core covers overnight overlap, swap, stale version, retention/export authorization | Multi-branch sync remains future work under the documented fail-closed conflict contract |
| Payment reconciliation `/payment-reconciliation` | `WebViewPaymentReconciliationTests` covers verified settlement, matched/missing classification, reasoned resolution and restart persistence; `WebViewQualityTests` audits 320/390/1024/1440 widths | Live SePay merchant/account certification and external callback-relay deployment |
| E-invoice reconciliation `/einvoices` | `WebViewEInvoiceTests` covers non-legal sandbox warning, paid-order issuance/reconciliation, refund correction queue, adjustment and restart; quality cases cover 320/390/1024/1440 | Live SePay tenant/tax-authority issuance, email, adjustment/replacement and legal acceptance remain onsite evidence |
| Users `/users` | `WebViewUserTests` | In-use role deletion |
| Access denied `/access-denied` | navigation/permission groups | All claim permutations |
| Not found | surface audit | Back-navigation behavior |

“Xóa bộ lọc” is executed for Orders, History and Menu. The combined History test verifies search/status reset, first-page behavior and preservation of the selected business date. The Menu test verifies search/status reset and restoration of populated first-page rows. These are real WebView runs, not component-only assertions.

All new test orchestration and assertions are C# / NUnit. Playwright .NET drives the **real Windows MAUI application's WebView2**, not a substitute website or bUnit render. Small JavaScript expressions inside C# query browser-only APIs (computed styles, fonts, focus). axe-core is a JavaScript accessibility engine invoked through its C# package. Appium tests remain available for the native accessibility tree and window integration.

Each new test owns a process, temporary SQLite directory and WebView2 profile. Authenticated surface audits use the existing Debug-only bootstrap; the first-run functional flow does not bypass setup or login. Tests do not use the shop's database. Run on a dedicated Windows test account, not a live cashier workstation.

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

#### US-20 Windows distribution and offline licensing
- `TestResults/us20-review-final2.trx`: **6 passed / 0 failed / 0 skipped** across real distribution, QR self-order, and waiter WebView regressions. The 2 distribution cases verify signed license import, app/build/schema/channel status, restart persistence, expired-license counter-sale blocking, and retained support access.
- `DistributionTests`: **8 focused Core/Data tests** cover signed-envelope and DPAPI-state tamper/deletion rejection, WAL-safe legacy database copy, SQLite pre-migration backup/integrity, bounded signed update compatibility and channel/path rejection, unresolved-payment update blocking, authorization, durable offline grace, expiry and clock rollback.
- Focused SelfOrder/Waiter Core tests verify expired licensing blocks new LAN orders while an existing waiter bill remains editable.
- The reviewed fail-closed scripts produced and Authenticode-verified a local test-signed Pilot `1.0.2.3` MSIX with stable `BeansAndBills.POS` / `CN=Beans and Bills` identity, then generated and self-verified a checksum-bound ECDSA update envelope. Temporary certificates were removed after the run. This validates packaging logic only—not production signing or clean-machine certification. US-20 remains `In progress` until the dedicated runner supplies the production certificate and prior signed package.

#### US-12 remote dashboard and offline-first cloud sync — dashboard app removed
- **Removed 2026-09-11:** the vendor dashboard app `src/Pos.Cloud` and the `WebViewCloudSyncTests` suite were deleted with the local-first/no-cloud repositioning, so the historical rows below are no longer reproducible and must not be cited as current evidence.
- Historical `TestResults/us12-cloud-sync-review.trx`: **2 passed / 0 failed / 0 skipped** against the real Windows POS plus an actual loopback `Pos.Cloud` process. It verified disabled default, successful local sale while cloud was unreachable, retry status and durable pending state after restart, signed paid-sale projection, unauthenticated API rejection, owner login, top-item/dashboard content and 390px no-overflow behavior.
- `CloudSyncTests`: **12 focused Core/Data tests** still cover settings persistence, zero I/O while disabled, durable exponential retry with redacted errors, exact-body HMAC, missing-secret rejection, nonce replay prevention, duplicate/older sequence handling, strict privacy allowlisting and malformed-field rejection for the legacy client kept behind `POS_ENABLE_LEGACY_CLOUD_SETTINGS=1`.
- No vendor dashboard is shipped or sold; the legacy client-side sync code is scheduled for removal together with the cloud-sync outbox in a future schema-breaking release.

#### US-19 SePay production eInvoice
- `TestResults/us19-related-final.trx`: **20 passed / 0 failed / 0 skipped** across the HĐĐT, Settings and Navigation groups.
- `TestResults/us19-einvoice-navigation-final.trx`: final **6 passed / 0 failed / 0 skipped** US-19 and navigation rerun.
- `TestResults/us19-einvoice-quality.trx`: **4 passed / 0 failed / 0 skipped** at 320/390/1024/1440 widths with axe/overflow/shared-surface checks.
- `TestResults/us19-einvoice-confirm-final.trx`: final correction-confirmation workflow **1 passed / 0 failed / 0 skipped**.
- Deterministic sandbox/WebView and HTTP contract tests are software evidence only. Live SePay tenant and legal/provider acceptance are not claimed.

#### US-25 integrated SePay payments and reconciliation
- `TestResults/us25-payment-reconciliation-reviewed.trx`: **2 passed / 0 failed / 0 skipped** against the real Windows MAUI WebView. A DEBUG-only child-process adapter drives one provider-verified paid checkout plus matched reconciliation, and one missing-provider discrepancy with mandatory reason and restart-persistent audit. This is deterministic workflow evidence, not live merchant certification.
- `TestResults/us25-page-quality.trx`: **93 passed / 0 failed / 0 skipped** across all current page-quality cases, including `/payment-reconciliation` at 320, 390, 1024 and 1440 CSS pixels with axe, overflow, font and shared-surface checks.
- `TestResults/us25-dynamic-qr-final.trx`: **1 passed / 0 failed / 0 skipped** verifies legacy local VietQR unknown-state restart recovery and manual settlement after the provider-funded atomic-commit repair. The surrounding payment/settings/navigation regression run passed 16 cases and exposed unsupported reservation/reconciliation icon names; those names were replaced. `us25-navigation-final.trx` then passed 4/5 with one transient 320px trigger-readiness timeout, and the focused `us25-mobile-navigation-rerun.trx` passed both 320px and 390px cases with zero failures/skips.
- Focused Core tests cover authenticated API polling, unique exact account/reference/amount matching, timeout/duplicate fail-closed behavior, HMAC freshness/signature checks, no secret persistence, provider-funded open-bill atomic commit, all reconciliation classes, idempotent reruns, restart audit and authorization before provider I/O.

#### US-13 table QR self-order
- `TestResults/us13-focused-complete.trx`: **11 passed / 0 failed / 0 skipped** against the real Windows MAUI WebView and loopback LAN HTTP host. It covers QR issue, guest menu retrieval, server-authoritative total, idempotent submit, QR source/table visibility, automatic bar/kitchen ticket routing, navigation, cashier route denial and the self-order surface audit.
- `SelfOrderTests`: token rotate, expiry and forgery fail closed; product/options are revalidated against current POS data; DineIn pricing/service charge/VAT are calculated locally; staff and automatic routing persist open bill/table/kitchen/audit state.

#### US-14 delivery/online orders
- `TestResults/us14-online-orders-final3.trx`: **1 passed / 0 failed / 0 skipped** through the real Windows MAUI WebView, covering missing mapping → exception queue → reprocess → kitchen → provider-paid completion → channel/payment report.
- `TestResults/us14-online-quality-permission-final.trx`: **6 passed / 0 failed / 0 skipped** covering the functional flow, cashier direct-route denial, and `/online-orders` axe/overflow/shared-surface audits at 320/390/1024/1440.
- `TestResults/us14-navigation-final2.trx`: **5 passed / 0 failed / 0 skipped** for desktop/mobile navigation and supported icons.
- `OnlineOrderTests`: **5 passed / 0 failed / 0 skipped** for authorization, idempotency/conflict detection, mapping reprocess, out-of-stock and payment mismatch hold, SQLite lifecycle and immutable delivery/payment snapshots.
- Downstream payment/FnB/report/history/self-order selection passed **43/46** on the combined run; the open-bill restart and two report variants passed on immediate rerun. Loyalty restart identified that the shared `AddToCart` E2E helper did not wait for cart render before terminating the app; after synchronizing that helper, the focused restart case passed in `us14-loyalty-recovery-final.trx`.
- Full WebView regression exceeded the 30-minute harness timeout as one invocation, then completed as four exhaustive partitions with **314 passed / 0 failed / 0 skipped**: `us14-full-webview-a.trx` (84), `us14-full-webview-b.trx` (73), `us14-full-webview-c1.trx` (124), and `us14-full-webview-c2.trx` (33).

#### US-23 reservations, waitlist, and deposits
- `TestResults/us23-focused-final.trx`: **3 passed / 0 failed / 0 skipped** against the real Windows MAUI WebView, including cashier route denial. The flows cover booking creation, masked phone search, conflict block and reasoned override audit, waitlist creation, cash deposit receipt/refund/forfeit, process restart, table check-in, customer/table context on checkout, deposit-credit application, paid order, and zero remaining liability.
- `ReservationTests`: focused Core/SQLite coverage verifies legal transitions, atomic table occupation, unauthorized rejection before mutation, conflict audit, masked restart search, idempotent liability entries, cash-drawer deltas, full sales revenue, atomic paid application, and over-application rollback.
- `TestResults/us23-responsive-a11y.trx`: **4 passed / 0 failed / 0 skipped** for the reservations route at 320, 390, 1024, and 1440 CSS pixels, including axe, overflow, font, and shared-surface checks.

#### US-29 workforce attendance and scheduling
- `TestResults/us29-workforce-quality-final.trx`: **5 passed / 0 failed / 0 skipped** covering real clock/break/restart/out, schedule and correction persistence plus axe/overflow/shared-surface checks at 320/390/1024/1440.
- `TestResults/us29-navigation-final.trx`: **5 passed / 0 failed / 0 skipped** covering supported icons, desktop collapse, mobile sheet, route selection and focus behavior.
- Core tests cover permission migration, separate attendance lifecycle, overlap/overnight schedule, atomic versioned swap, correction audit, retention, permissioned CSV and attendance-bound order/revenue attribution.

#### US-22 release quality and security gate
- `artifacts/release-gate/us22-automated-final4`: Release build passed with zero warnings/errors; Core **219/219**, App **75/75**, migration/restore **5/5**, real WebView **273/273**, and selected keyboard/page-quality **87/87** passed with zero skips. Online NuGet audit reported zero vulnerable direct or transitive packages.
- The fail-closed decision is correctly **No-Go**: this local run used a dirty pre-commit worktree, and P0 prerequisite, independent security, rollback rehearsal, native Windows/DPI, physical hardware, known-issue triage, and final release approvals remain missing/unsigned.
- The complete WebView run covers 320, 390, 1024 and 1440 CSS-width surface audits, mobile navigation icon geometry/routing/focus return, dialog keyboard containment, all functional groups, accessibility checks, overflow checks, and Blazor console/page-error monitoring. CSS viewport evidence does not replace native Windows/DPI sign-off.

#### US-21 hardware support and diagnostics
- `TestResults/escpos-settings-focused.trx`: **4 passed / 0 failed / 0 skipped**. `TestResults/escpos-vietnamese-font-final.trx`: final Vietnamese-font regression **1 passed / 0 failed / 0 skipped**. The paid-order case configures both the app profile and loopback virtual printer for Windows-1258, completes a cash sale, and sends the actual ESC/POS stream through the independent CrossEscPos 1.2.0 interpreter/ImageSharp renderer. It asserts Vietnamese heading/product/note/financial labels before rendering, initialization, exactly one cut, exactly one parsed receipt, no duplicate send, and attaches the correctly rendered PNG. The other three cases cover receipt setting persistence and file-preview behavior.
- `TestResults/us21-hardware-support.trx`: **3 passed / 0 failed / 0 skipped**. Real WebView flows verify receipt preview success, disabled label and unconfigured drawer states, safe retryable network failure, unique correlation evidence across process restart, cashier navigation/direct-route denial, diagnostic export and 390 × 844 layout.
- Focused Core receipt/support tests: **17 passed / 0 failed / 0 skipped**. They verify receipt generation/completion, no order mutation, timeout/retry, restart persistence, log rotation, allowlisted ZIP redaction and authorization before I/O.
- CrossEscPos loopback now verifies Windows-1258 decoding and Vietnamese glyph rendering in software. It does not certify a physical printer's code-table mapping, paper feed, cutter, USB/driver behavior, or any physical printer model.
- App suite: **74 passed / 0 failed / 0 skipped**; app and E2E project builds succeed with **0 warnings / 0 errors**.
- This is software evidence only. No physical model is certified; independent onsite hardware/checklist sign-off remains a P0 release gate.

#### Promotions, filters and accounting repair
- `TestResults/us6-us11-focused-final.trx`: **3 passed / 0 failed / 0 skipped**. Real WebView flows verify customer history after the new ledger controls, persisted item-count earn timing, loyalty adjustment/order reversal, ingredient edit/count, supplier receipt fields, product+option recipe authoring, out-of-stock hard block, and authorized negative-stock override.
- Core suite: **202 passed / 0 failed / 0 skipped** and App suite: **69 passed / 0 failed / 0 skipped** after durable inventory sale snapshots, idempotent stock/loyalty reversals, perpetual valuation and margin reliability gating.
- A post-change complete WebView attempt exceeded the 30-minute harness timeout and produced no completed TRX. Before termination it exposed seven failures: six pre-existing flaky/known suites (dynamic QR navigation, dining status timing, dialog focus trap, option validation timing, unpaid-checkout recovery) plus one customer-history locator ambiguity caused by the new reversal select; that introduced locator was repaired. Do not treat this attempt as a passing complete gate.
- `TestResults/loyalty-item-count.trx`: **1 passed / 0 failed / 0 skipped**. Real restart flow verifies persisted item-count earning policy, zero points before payment, and points credited only after a paid order.
- `TestResults/repair-all-pages-green.trx`: **200 passed / 0 failed / 0 skipped**. Complete real WebView route suite after repairing checkout initialization races, customer attach lifecycle, mobile navigation/icon assertions, sales scroll accessibility, and a topping-test rerender race.
- `TestResults/repair-cross-feature.trx`: **25 passed / 0 failed / 0 skipped**. Real WebView coverage includes promotion CRUD/validation/cancel/toggle/restart, Orders/History reset and pagination, combined Menu reset, optional inventory state, and all payment methods.
- `TestResults/filter-history-final2.trx` and `filter-menu-final2.trx`: **1 passed each / 0 skipped**, focused combined-reset evidence.
- Core suite: **176 passed / 0 failed / 0 skipped**. Added >100 customer-order lifetime aggregation, >500 stock movements, perpetual moving average, missing ingredients, repeated product lines, idempotent replay, and atomic paid-order/stock rollback.
- App suite: **69 passed / 0 failed / 0 skipped**; app build succeeds with **0 warnings / 0 errors**.
- This evidence does not mark the remaining gaps in the route table as complete.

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
- Restart tests retain the isolated database/profile and kill/relaunch the actual app without bootstrap. US-18 now reauthenticates and resumes the persisted open shift, synchronously autosaved cart/open bill, and unresolved payment session; focused tests assert recovery banners, safe draft discard, and `Unknown` provider handling.
- Intermediate failures caused by missing open-shift setup, change-event blur, incorrect selector/role assumptions and missing discount reason were corrected in test code, then rerun. Production receipt failure remains red.
- Full surface run: **33 failed / 0 passed**, not skipped. 27 reached the audit; six narrow-width cases timed out on a hidden page heading. Failures remain visible, not waived or repaired by changing production CSS.
- Confirmed axe IDs include `meta-viewport` (zoom disabled), `color-contrast` (login/open shift/users), `aria-allowed-attr` (open shift), `select-name` (daily report), and landmark/heading best-practice findings.
- Narrow-width heading visibility failures: orders, history, report, settings, users, close shift. Investigate viewport behavior and layout using attached screenshots before prescribing a fix.
- Original Appium suite was not executed in this implementation pass.

## Feature completion matrix

| Area | Still required beyond implemented cases |
|---|---|
| Setup/auth | Password reveal, throttle/lockout and expiration, concurrent first setup, Unicode/length boundaries |
| Authorization | All permission claims; hidden navigation AND blocked direct routes/actions; role changes; admin safeguards |
| Shifts | Overnight business-date/time boundaries, disabled/all-disabled templates, handover notes, closed-shift immutability |
| Categories | Rename, duplicate, deactivate, archive with assigned products, ordering/filter persistence |
| Products | Invalid price/name, availability, archive filter/restore if supported, image upload/remove/invalid file, restart persistence |
| Options | Group/value edit/archive, multi-select maximum interaction, reorder, inactive values, insufficient active values after assignment, option-based line merging |
| Combos | Edit/archive, slot reorder, category eligibility, product/option/surcharge flags and amounts, inactive items, option requirements within slots |
| Cart | Option-based merge/distinction, long names, inventory changed before checkout |
| Discounts/VAT | Fixed/percent bounds, line/order adjustments, rounding, inclusive/exclusive VAT, audit totals |
| Payments | Integrated provider failure/success (local adapter only returns pending/unknown), expiration/cancel UI if supported, additional disabled-method combinations |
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

## US-28 mobile waiter LAN evidence

`WebViewWaiterTests` is a real, non-skipped suite. `Manager_pairs_phone_waiter_edits_table_bill_and_sends_one_kitchen_delta` opens the standalone waiter HTML client at a 390×844 viewport, pairs through the protected POS page, edits an unpaid table bill and verifies one kitchen delta plus the persisted device. `Api_retry_conflict_restart_and_revocation_fail_closed` verifies identical HTTP retry output, changed-payload key rejection, stale revision conflict, restart persistence and immediate revocation. `Plaintext_waiter_transport_fails_closed_without_explicit_debug_loopback_switch` proves waiter routes reject non-TLS requests while the local POS remains available. Core matrix coverage is in `WaiterOrderingTests`; final waiter-plus-guest LAN regression TRX: `TestResults/us28-lan-final.trx` (4 passed, 0 skipped).
