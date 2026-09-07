# Review: Select / Combobox / Calendar / DatePicker

## Scope and evidence

Static review of all Razor call sites under `src/Pos.App/Components`, app bootstrap/theme source, referenced sibling library `../Unpoly.Blazor.Shadcn`, and existing E2E tests. Lenses: correctness, integration/edge cases, verification gaps. No implementation changes. Existing uncommitted `wwwroot/app.css` left untouched.

## Findings

### P1 — History date selection cannot reach the Blazor change handler

- `src/Pos.App/Components/Pages/TransactionHistory.razor:63-69,512-525` attaches `@onchange` to Calendar.
- Library `Components/Calendar.razor` splats attributes onto its root DIV, while selectable days are nested radio inputs. There is no SelectedChanged callback.
- Blazor EventDelegator lists `change` among non-bubbling events; it does not search ancestor handlers for this event. Confirmed against upstream `src/Components/Web.JS/src/Rendering/Events/EventDelegator.ts` (nonBubblingEvents and dispatchGlobalEventToAllElements).
- Consequently clicking a day changes the DOM radio and library JS closes the popover, but `_date` and the loaded report remain unchanged. Adding `data-date-label` would only cosmetically change the label, not fix the filter.
- Fix: provide an explicit Blazor-compatible date-selection callback/adapter, e.g. a validated bubbling input event path or JS bridge carrying ISO date. Keep future-date guard, pagination reset, and reload. Do not invent unsupported Calendar binding parameters.

### P1 — Calendar month arrows use SSR/Unpoly navigation in a Blazor Hybrid page

- History mounts the library Calendar without a navigation adapter (`TransactionHistory.razor:63`).
- Library Calendar renders previous/next as anchors with query strings and `up-target`. It reads query month/year before the Month parameter.
- `src/Pos.App/wwwroot/index.html:38-53` loads Unpoly for compilers but does not disable its navigation handling; a comment saying navigation is unwanted is not a runtime safeguard.
- Those arrows are not callbacks to `_calendarMonth`. The result risks fragment requests/navigation instead of local state changes; query state can override the external month/year selectors.
- Fix: adapt calendar navigation to local Blazor state and suppress the SSR navigation path. Test both arrows and month/year selection, including route stability. Exact runtime failure mode still needs WebView reproduction.

### P2 — Inventory uses Select rather than the requested searchable Combobox

- `InventoryManagement.razor:58,59,71,72`: supplier, purchase ingredient, recipe product, recipe ingredient.
- These are library `<Select>` calls, not hand-written native `<select>`; however the library renders native selects and decorates them through JS. They are not equivalent to its searchable Combobox component.
- Library `wwwroot/ui.js:2606-2608` returns immediately for a select with no options. App bootstrap only compiles added DOM nodes; async option population does not explicitly recompile the existing parent select. This is a concrete lifecycle risk for initially empty inventory lists and can leave the native control visible. Exact affected runtime sequence requires reproduction.
- Use the existing Combobox composition with explicit Blazor value updates and searchable options. Preserve labels, empty state, current value, reload reconciliation, and feature-disabled behavior.

### P2 — Promotion dates are native datetime-local popups, not styled Calendar instances

- `PromotionManagement.razor:114,118` uses `<Input type="datetime-local">` in both create and edit states.
- The browser owns the popup; app theme CSS cannot make its internal calendar match the library surface. Adding Calendar CSS alone cannot fix this.
- Use a shared library-based date selection adapter plus time input (the library DatePickerTime example explicitly separates date and time). Preserve the current local date/time conversion, minute precision, edit roundtrip, and end > start validation.

### P2 — Three additional native date controls have the same mismatch

- `DailyRevenueReport.razor:33,37`: report start/end dates.
- `Settings.razor:371`: customer birthday.
- Replace through the same adapter, not separate per-page calendars. Preserve report maximum date/range rules and nullable birthday clearing.

### P1 — Direct replacement with DatePicker is blocked by current integration

- No `<DatePicker>` call sites currently exist in the app.
- `wwwroot/index.html` loads toastify and ui.js but no Air Datepicker JS/CSS. Library `ui.js:2855-2856` silently skips DatePicker initialization if `window.AirDatepicker` is absent.
- Library `Components/DatePicker.razor` binds onchange on the visible text input. `ui.js:2862-2885` instead creates a hidden sibling and dispatches change on that sibling. That cannot invoke the visible input's Blazor handler. Display value is localized, while binding expects ISO.
- The calendar popup is placed in document.body (`ui.js:2880`), which needs explicit testing with the native modal promotion dialog: z-index alone cannot raise body content above the dialog top layer.
- Before migrating: resolve assets, ISO callbacks, programmatic value synchronization, clearing, and modal/top-layer behavior in a shared integration. Do not consider a compiling `<DatePicker @bind-Value>` sufficient evidence.

### P2 — Tests validate native APIs, not the requested interactions

- `tests/Pos.E2E.Tests/WebViewHistoryTests.cs:30-43` covers previous/next DAY buttons only, not selecting a calendar date or navigating months.
- `WebViewFnbRoadmapTests.cs:287` uses SelectOptionAsync for recipe product. Settings and report tests also use SelectOptionAsync; report tests use positional native-select locators (`WebViewReportTests.cs:61-74`).
- Update tests to operate visible Combobox triggers/options and actual date selection. Assert both visible date and loaded records/saved values, not merely a checked radio or closed popup.

## Complete call-site inventory

22 library Select calls across 9 pages:

| Page | Lines | Count |
|---|---|---:|
| InventoryManagement | 58,59,71,72 | 4 |
| DailyRevenueReport | 41,50,112 | 3 |
| MenuManagement | 31,38 | 2 |
| Kitchen | 14 | 1 |
| OpenBills | 52,59 | 2 |
| PromotionManagement | 95 | 1 |
| Settings | 130,137,162,263,288,295 | 6 |
| OrderScreen | 286 | 1 |
| TransactionHistory | 49,55 | 2 |

Date controls: one library Calendar in History, zero DatePicker call sites, three Input Type=date, two Input type=datetime-local. No hand-written native select tags found in app Razor. Select itself is a legitimate library component; migration priority follows the user's Combobox requirement and visual/search consistency, not an assertion that every library Select is intrinsically invalid.

## Recommended implementation order

1. Shared Blazor-compatible calendar/date adapter with local navigation, ISO value contract, clear/disabled support and modal-safe popover.
2. Fix History date and month selection; prove records reload.
3. Migrate promotion date+time, report date range, birthday through that adapter.
4. Migrate inventory to searchable library Combobox; apply a shared single-select pattern to the remaining controls where consistent with the requested UI policy.
5. Update focused interaction tests and compare create/edit, empty/populated, disabled/enabled, desktop/narrow layouts against the product editor theme.

## Validation status

## Resolution (implemented after review)

- Added shared `PosDatePicker`, composing the library Calendar with explicit Blazor input callbacks, local month navigation, month/year controls, bounds and clear support.
- Added shared searchable `PosCombobox`; migrated all dynamic entity/catalogue selectors. Remaining Select call sites are short static enumerations.
- Migrated every app date and datetime-local field; promotion now pairs Calendar date selection with library time Input.
- Added AGENTS.md rules, design-contract enforcement and real interaction regressions.
- Verification: 72 app tests passed; 43 targeted domain tests passed. Calendar/history/promotion groups passed 34/34 in `component-migration-related-final.trx`; after the final dynamic-selector migration, affected FnB/report/menu groups passed 23/23 in `dynamic-combobox-final.trx`, both with `POS_RUN_WEBVIEW_E2E=1`. An earlier broad run exposed two unrelated/flaky test failures; both targeted reruns passed, and the strict locator was corrected. Full WebView suite was not run.
