# US-29 — Workforce, attendance and scheduling

**Capability:** US-29 workforce · **Route:** **Nhân sự** (`/workforce`) · **Applies to:** current development build (`src/Pos.Uno`) ·
**Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12

## How to use this checklist

1. Use a dedicated, backed-up UAT profile/database.
2. Run `US29-01` onwards in order.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.

## Scope

Clock-in/break/clock-out, schedules (with overnight shifts), shift swaps, attendance corrections with audit, CSV export and
retention deletion — all without touching the cashier sales shift.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); a separate UAT profile.
- Accounts: one with the workforce permissions (clock/schedule/correct/export), one employee without management rights.
- Two synthetic employees so a swap can be performed.

## Test data

| Item | Value |
|---|---|
| Employee | `UAT-29 Nhân viên` |
| Schedule | morning `08:00–12:00`, an overnight `22:00 → next-day 06:00` |
| Correction | reason `Sửa giờ vào UAT-29` (3–300 characters) |

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US29-01 | Happy path | Clock in, start a break, end it, clock out, then view the daily record. | Correct timestamps in 24h `HH:mm`, break time excluded from worked hours, and no cashier shift opened or closed. | RETEST REQUIRED | — |
| US29-02 | Invalid/boundary | Clock out without clocking in, clock in twice, start a break twice, schedule an overnight shift with the wrong end date, and enter a 2-character or 301-character correction reason. | Each is refused with a clear reason; the overnight shift only validates with the next-day end date. | RETEST REQUIRED | — |
| US29-03 | Disabled/unavailable | Delete the employee, then open their attendance rows; open the page with the workforce module unsupported on the profile. | History stays readable and attributed; the unavailable state is explained instead of throwing. | RETEST REQUIRED | — |
| US29-04 | Permission denial | Sign in without the workforce permissions and try to clock, schedule, correct and export. | Every action is hidden or refused; the employee can only clock for themselves. | RETEST REQUIRED | — |
| US29-05 | Restart/offline | After the flows above, restart with no network and re-read the record and reports. | Records, schedules and totals are restored exactly; nothing requires the network. | RETEST REQUIRED | — |
| US29-06 | Failure/retry/recovery | Correct a record twice, swap a shift between two employees with a reason, then export CSV twice. | Each correction bumps a version and writes one audit row with actor and reason; the swap moves exactly one shift; exports contain hours/lateness/orders/revenue only, never payroll. | RETEST REQUIRED | — |
| US29-07 | Retention deletion | Attempt retention deletion with an open attendance record, then after clocking out with a cutoff date. | Blocked while a record is open; allowed only on a backed-up database and only for completed attendance before the cutoff. | RETEST REQUIRED | — |

## Related impact

- Attendance never opens or closes a cashier shift; a clock-out cannot close the sales shift.
- Reports aggregate date-range hours, lateness, orders and revenue per employee; a mismatch with the sales report is a `FAIL`.
- Corrections are the only way to fix time; never edit SQLite directly.

## Cleanup

Remove the synthetic schedules, close any open record, and delete the exported files once captured as evidence.

## Automated test mapping

- Real app: `UnoWorkforceAttendanceTests` (clock in/break/out, correction audit, export), run with `POS_RUN_UNO_E2E=1`; a skipped test
  is **NOT RUN**.
- Core: worked-hour arithmetic, overnight schedules, version bumping and retention rules in `tests/Pos.Core.Tests`.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No payroll integration, no biometric/device clock source, and no independent clean-machine run.
