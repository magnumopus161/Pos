---
id: spec-close-shift-revenue-report
title: Close shift and shift revenue report
status: done
baseline_commit: 9e2edbbc72190ba5aeb24296ebe00cf2b9b0dbe7
implementation_date: 2026-09-05
sources:
  - _bmad-output/specs/spec-close-shift-revenue-report/SPEC.md
  - _bmad-output/specs/spec-close-shift-revenue-report/stories.md
---

# Close shift and shift revenue report

## Story

Implement the close-shift flow and shift revenue reporting from the canonical close-shift SPEC so cashiers can reconcile and close the current work session, and owners can review immutable shift reports later.

## Acceptance Criteria

- [x] Current open shift screen shows cashier, business date, shift, opened time, and opening cash.
- [x] Shift revenue is calculated only from paid orders belonging to the current `WorkSessionId`.
- [x] Revenue totals are grouped by cash, QR/transfer, card, e-wallet, and other.
- [x] System cash equals opening cash plus succeeded cash payment amount, without adding change.
- [x] Actual cash entry is required, non-negative, and bounded.
- [x] Cash difference is shown as matched, shortage, or overage.
- [x] Non-zero cash difference requires a note before closing.
- [x] Closing saves an immutable close-shift report and marks the work session closed.
- [x] Closed sessions are no longer valid for checkout/payment.
- [x] Shift report history is visible from transaction history and can be exported from saved snapshots.

## Tasks/Subtasks

- [x] Add close-shift domain contracts, calculations, service, and permission.
- [x] Extend work session state with open/closed metadata and session clearing after close.
- [x] Persist close-shift reports with one successful report per work session.
- [x] Block payment completion against closed work sessions.
- [x] Add cashier-facing `/close-shift` UI with compact Shadcn cards and transaction review.
- [x] Add shift report history/detail/export to transaction history.
- [x] Wire service and store registrations in MAUI DI.
- [x] Add core tests for calculation, note validation, close behavior, idempotent storage, and closed-session payment rejection.
- [x] Run full regression validation.

## Dev Agent Record

### Debug Log

- Initial build failed because `JsonSerializer` was missing in the SQLite authentication/session store; added `System.Text.Json`.
- Build then failed on `IReadOnlySet` collection expression use in migration helper; replaced with explicit `HashSet<PosPermission>` instances.
- New close-shift page had ambiguous overloaded `ReloadAsync` callbacks; replaced with a single `ReloadClickedAsync` handler.
- Transaction history initially used a non-existent `DialogContent` component; converted to the existing project `Dialog` pattern.

### Completion Notes

- Added `CloseShiftService` to produce drafts, validate actual cash, require notes for differences, save closed reports, and clear the current shift.
- Extended work sessions with `WorkSessionStatus`, close timestamp/user metadata, and a `Shifts.Close` permission.
- Added SQLite close-shift report persistence inside the existing work-session store, including unique work-session report protection.
- Added `/close-shift` navigation and page for current-shift reconciliation.
- Added saved shift reports to `/history`, including detail dialogs and CSV export from stored snapshots.
- Added core tests for revenue/payment grouping, system cash math, note enforcement, close persistence, idempotency, and closed-session payment rejection.

### Verification

- `dotnet test` passed: Core 114 passed, App 33 passed, E2E 3 skipped.
- `dotnet build` passed with 0 warnings and 0 errors.

## File List

- `_bmad-output/feature-matrix.md`
- `_bmad-output/implementation-artifacts/spec-close-shift-revenue-report.md`
- `src/Pos.App/Components/Layout/NavMenu.razor`
- `src/Pos.App/Components/Metric.razor`
- `src/Pos.App/Components/Pages/CloseShift.razor`
- `src/Pos.App/Components/Pages/TransactionHistory.razor`
- `src/Pos.App/MauiProgram.cs`
- `src/Pos.App/wwwroot/app.css`
- `src/Pos.Core/Authentication.cs`
- `src/Pos.Core/CloseShift.cs`
- `src/Pos.Core/Payment.cs`
- `src/Pos.Data/SqliteAuthenticationStore.cs`
- `tests/Pos.Core.Tests/CloseShiftTests.cs`

## Change Log

- 2026-09-05 — Implemented close-shift reconciliation, immutable shift reports, history/export UI, persistence, permissions, and tests.

## Status

review
