---
title: 'Fix transaction history calendar and date filtering'
type: 'bugfix'
created: '2025-11-24'
status: 'done'
review_loop_iteration: 0
baseline_commit: '42112d381de97f06614ee4731b60c22510af3aaf'
context: []
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** The transaction-history calendar renders every month label as “Tháng 13” and every year label as the value after the configured year range. Selecting a valid historical date also fails to reliably reload and display transactions for that date.

**Approach:** Remove deferred Razor closure capture from month/year option rendering, and handle the calendar radio input at the earliest reliable DOM event so the selected date is parsed, stored, and loaded before the popover’s JavaScript close behavior runs.

## Boundaries & Constraints

**Always:** Preserve the current Vietnamese UI, existing `IOrderStore.ByDateAsync(DateOnly)` query path, pagination reset, selected-date label, and future-date restriction. Keep the fix local to transaction history unless verification proves a shared component defect.

**Ask First:** Any change to the sibling `Unpoly.Blazor.Shadcn` repository, order-store contract, database schema, or transaction-history UX beyond correcting this calendar behavior.

**Never:** Modify the generated `src/Pos.App/wwwroot/app.css`, allow future dates to become active filters, or touch the unrelated untracked configuration files that the user explicitly allowed us to ignore.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|---------------|----------------------------|----------------|
| Calendar options | Calendar opens | Labels show months 1–12 once each and every configured year once | No loop-variable terminal values appear |
| Historical date | User chooses a valid date before today | Selected date updates, page resets to 1, and `ByDateAsync` reloads that date | Loading state clears in `finally` |
| Today | User chooses today | Today remains selected and its transactions are shown | No redundant reload is required when already selected |
| Future date | Date is after today | Date cannot become the active filter | Ignore any synthetic invalid event and retain current data |
| Invalid event | Missing or malformed value | Current date and results remain unchanged | Return without querying the store |

</frozen-after-approval>

## Code Map

- `src/Pos.App/Components/Pages/TransactionHistory.razor:43-67` — calendar popover, month/year `for` loops whose child fragments capture terminal loop values, and the bubbled `change` handler attachment.
- `src/Pos.App/Components/Pages/TransactionHistory.razor:246-266` — calendar year bounds and month/year state setters.
- `src/Pos.App/Components/Pages/TransactionHistory.razor:290-331` — date-based store reload, adjacent-day navigation, date parsing, future-date guard, and pagination reset.
- `src/Pos.Data/SqliteOrderStore.cs:85-93` — read-only evidence that `ByDateAsync` filters persisted orders by the supplied ISO date.
- `C:/Users/DELL/source/repos/Unpoly.Blazor.Shadcn/src/Unpoly.Blazor.Shadcn/Components/Calendar.razor:107-116` — read-only evidence: days are native radio inputs with ISO `yyyy-MM-dd` values.
- `C:/Users/DELL/source/repos/Unpoly.Blazor.Shadcn/src/Unpoly.Blazor.Shadcn/wwwroot/ui.js:2998-3043` — read-only evidence: popover calendars close on `change`, after JavaScript updates the visible date label.

## Tasks & Acceptance

**Execution:**
- [x] `src/Pos.App/Components/Pages/TransactionHistory.razor` — render stable month/year option values, bind date selection before the popover close event, disable future calendar days, and retain guarded date loading.

**Acceptance Criteria:**
- Given the transaction-history page is open, when the date popover is displayed and a valid historical day is selected, then the trigger label, calendar selection, query date, result list, pagination, and revenue all reflect that selected day.
- Given the month/year selectors are rendered, when their options are inspected, then month labels are 1 through 12 and year labels exactly cover `CalendarFromYear` through `CalendarToYear`.
- Given today is the maximum allowed date, when a future day event is attempted, then no future query is issued and the currently selected date remains active.

## Spec Change Log

## Verification

**Commands:**
- `dotnet build src/Pos.App/Pos.App.csproj -f net10.0-windows10.0.19041.0 --no-restore` — expected: Razor and C# compile successfully with no errors.
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore` — expected: existing order persistence/query tests pass.

**Results:**
- App build passed with an isolated output path (the normal output was locked by the running `Pos.App` process, PID 48012).
- 54 existing tests passed; calendar interaction still requires the manual check below because the MAUI page has no component-test harness.

**Manual checks (if no CLI):**
- Open `/history`, verify month/year option text, select a prior date that has distinguishable transactions, and confirm the label and rows reload for that date; confirm future dates cannot alter the filter.

## Suggested Review Order

**Calendar rendering**

- Stable iteration values prevent terminal loop-variable labels from leaking into every option.
  [`TransactionHistory.razor:43`](../../src/Pos.App/Components/Pages/TransactionHistory.razor#L43)

**Date selection**

- Input handling runs before popover close; future dates are disabled at presentation.
  [`TransactionHistory.razor:62`](../../src/Pos.App/Components/Pages/TransactionHistory.razor#L62)

- Guarded handler parses ISO dates, resets pagination, and reloads the selected day.
  [`TransactionHistory.razor:317`](../../src/Pos.App/Components/Pages/TransactionHistory.razor#L317)
