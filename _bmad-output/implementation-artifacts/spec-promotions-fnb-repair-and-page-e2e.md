---
title: 'Repair promotions and US-6–US-11 with page-wide E2E coverage'
type: 'bugfix'
created: '2026-09-06'
status: 'in-progress'
baseline_commit: 'fa79361b3022421012255b7e0d78aeab54f0e57a'
review_loop_iteration: 0
context:
  - '{project-root}/AGENTS.md'
  - '{project-root}/_bmad-output/specs/spec-fnb-market-gap-roadmap/stories.md'
  - '{project-root}/tests/Pos.E2E.Tests/README.md'
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** Promotions and US-6–US-11 have incomplete workflows, incorrect accounting, inconsistent component usage, and insufficient executed E2E evidence. Other pages also need comprehensive interaction coverage, particularly filter clearing.

**Approach:** Reproduce defects, repair domain/store contracts and UI, then execute real WebView2 regressions across all pages. Retain all requested goals, delivered in dependency-ordered batches without silently deferring failures.

## Boundaries & Constraints

**Always:** Preserve existing `src/Pos.App/wwwroot/app.css` changes. Use Unpoly.Blazor.Shadcn equivalents, shared compact flat styling, and the product editor as the dialog reference. Preserve offline operation, existing data, idempotent migrations, financial snapshots, authorization and audit. Keep US-8–US-11 optional with dependency-safe toggles. Update feature-matrix and coverage evidence.

**Ask First:** Destructive migration, production data/device access, external provider transactions, or changing agreed financial semantics.

**Never:** Treat skipped/interrupted tests as passed; weaken assertions to hide defects; replace the actual MAUI app with a test website; claim exhaustive correctness from screenshots. Do not implement US-12–US-14.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|---|---|---|---|
| Reset filters | Combined search/status/category/shift/cashier filters; later page | Documented defaults, synchronized controls, first page, correct restored rows/totals; preserve selected history date | Empty source remains a valid empty state |
| Paid sale/retry | Repeated product lines, topping quantities, insufficient stock | Exactly-once atomic local financial/loyalty/stock effects using durable recipe/cost snapshots | No partial commit or duplicate effects |
| Customer totals | More than 100 paid orders | Complete lifetime summary, browsable history, masked unauthorized PII | Deny protected actions |
| Inventory valuation | More than 500 movements; receipts separated by consumption | Complete stock and perpetual moving-average valuation | Missing cost/recipe prevents misleading margin |
| Corrections | Refund/void, loyalty adjustment, stock count | Reasoned, authorized, idempotent compensating ledger entries; retain originals | Reject invalid balance/state transitions |
| Editors/toggles | Invalid, cancel, edit, repeated save, restart, disabled module | Predictable dialogs, persisted valid state, disabled features inactive | Visible recoverable errors |

</frozen-after-approval>

## Code Map

- `src/Pos.App/Components/Pages/PromotionManagement.razor`: `SavePromotionAsync` does not close/reset the editor; `BuildRule` parses numbers/dates. Reproduce before repair.
- `src/Pos.App/Components/Pages/{MenuManagement,Orders,TransactionHistory}.razor`: `ClearFilters`; history retains date. Existing `WebViewHistoryTests` covers basic clearing, not every combined state.
- `src/Pos.Data/SqliteOrderStore.cs`: `SavePaidAsync` commits before stock; `CustomerSummaryAsync` inherits the 100-order cap.
- `src/Pos.Data/SqliteInventoryStore.cs`: `StockAsync`/`GrossMarginAsync` use capped movements; `RecordSaleAsync` keys omit line identity; `AverageCost` ignores consumption.
- `src/Pos.Core/{Inventory,Discounts,Order,AuthorizedStores,Authentication}.cs`: domain, ledger, lifecycle and permission contracts; keep in-memory/SQLite behavior aligned.
- `src/Pos.Data/{SqliteDiscountStore,SqliteCatalogStore,SqliteAuthenticationStore}.cs`: loyalty/customer/settings persistence and permission migration.
- `src/Pos.App/Components/Pages/{Settings,InventoryManagement,OrderScreen,Checkout}.razor`: incomplete roadmap workflows and component audit targets.
- `tests/Pos.E2E.Tests/{WebViewFeatureFixture,WebViewApp}.cs`: isolated app/database, real UI, restart and diagnostics; Preferences are not fully isolated.
- `tests/Pos.E2E.Tests/{COVERAGE.md,WebViewHistoryTests.cs,WebViewFnbRoadmapTests.cs}`: reuse flows; existing coverage is explicitly incomplete.

## Tasks & Acceptance

**Execution:**
- [ ] `tests/Pos.E2E.Tests/COVERAGE.md` — inventory all 18 page files and applicable actions/states, mapping each to named tests; include redirects/error routes and all reset controls.
- [ ] `tests/Pos.E2E.Tests/WebViewPromotionTests.cs`, `WebViewHistoryTests.cs`, `WebViewSalesTests.cs` — add failing promotion and combined-filter regressions, including restored data and repeated clearing.
- [ ] `src/Pos.Core/*.cs`, `src/Pos.Data/*.cs`, `tests/Pos.Core.Tests/*.cs` — repair atomicity, complete aggregates, snapshot/idempotency, costing and reversal contracts; test matrix boundaries and failures.
- [ ] `src/Pos.App/Components/Pages/Settings.razor`, `OrderScreen.razor`, `Checkout.razor` — finish US-6/7 history, privacy, earn modes, period tiers, redemption/adjustment/reversal workflows.
- [ ] `src/Pos.App/Components/Pages/InventoryManagement.razor`, `Settings.razor`, `OrderScreen.razor` — finish US-8–11 CRUD, stock slips/count/ledger, option recipes, supplier receipts, reliable margin and authorized audited overrides.
- [ ] `src/Pos.App/Components/Pages/PromotionManagement.razor`, `src/Pos.App/Styles/app.tailwind.css`, `tests/Pos.App.Tests/*.cs` — repair promotion flows and enforce shared Shadcn surfaces across affected pages.
- [ ] `tests/Pos.E2E.Tests/WebView*Tests.cs` — cover every page's applicable happy/invalid/empty/disabled/permission/keyboard/reset/restart paths; assert persisted effects and payment-to-stock/loyalty integration.
- [ ] `_bmad-output/feature-matrix.md`, `tests/Pos.E2E.Tests/COVERAGE.md` — record final counts, TRX paths, remaining blockers and AC-level status.

**Acceptance Criteria:**
- Given roadmap US-6–11, when reviewed against each criterion, then working UI/store behavior and named passing evidence support every Done claim.
- Given all page routes, when coverage is audited, then each applicable action/state has executed evidence or an explicitly unresolved blocker.
- Given equivalent editors and controls, when inspected at desktop/narrow widths and create/edit/error states, then shared typography, density, colors and keyboard behavior remain consistent.

## Spec Change Log

- 2026-09-06: First repair batch completed. Promotion editor closing, controlled filter resets, lifetime customer summaries, atomic payment/inventory effects, full movement aggregates, perpetual moving-average costing, repeated-line keys, missing-ingredient availability, and checkout customer snapshot integrity were repaired. Remaining task checkboxes intentionally stay open until all listed US-6–US-11 workflows and page-wide evidence are complete.

## Verification

Latest executed evidence:
- Core: 176 passed, 0 failed, 0 skipped.
- App: 69 passed, 0 failed, 0 skipped.
- Build: 0 warnings, 0 errors.
- Real WebView focused cross-feature: `tests/Pos.E2E.Tests/TestResults/repair-cross-feature.trx` — 25 passed, 0 failed, 0 skipped.
- Combined filter resets: `filter-history-final2.trx`, `filter-menu-final2.trx` — 1 passed each, 0 skipped.
- Full real WebView route suite: `tests/Pos.E2E.Tests/TestResults/repair-all-pages-green.trx` — 200 passed, 0 failed, 0 skipped in 22m56s.
- CSS preservation: generated `src/Pos.App/wwwroot/app.css` is byte-identical to `artifacts/repair-baseline/app.css` after the final build.

- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore`
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore`
- `dotnet build src/Pos.App/Pos.App.csproj -c Debug`
- Run affected WebView groups first with `POS_RUN_WEBVIEW_E2E=1` and distinct TRX files. Then run all WebView tests: `dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --filter 'TestCategory=WebView' --logger 'trx;LogFileName=repair-all-pages.trx'` with the flag set. Require completed counts, zero failures/skips, and review screenshots/console errors; report blockers otherwise.

Baseline revision: `fa79361b3022421012255b7e0d78aeab54f0e57a`. Implementation remains in progress because the unchecked US-6–US-11 workflows and explicit coverage gaps above are not yet complete.
