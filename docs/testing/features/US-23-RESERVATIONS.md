# US-23 — Reservations, waitlist and deposits

**Capability:** US-23 reservations · **Route:** **Đặt bàn** (`/reservations`) plus the sales screen · **Applies to:** current
development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12

## How to use this checklist

1. Use a dedicated, backed-up UAT profile/database.
2. Run `US23-01` onwards in order.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.

## Scope

Booking creation, the daily timeline, overlapping-booking conflicts and overrides, check-in and **Xếp bàn** onto a bill, the
waitlist, and deposits as a liability (collect, apply, refund, forfeit).

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); a separate UAT profile.
- Accounts: one with `Reservations.View`, one with the manage/check-in rights, one with `Reservations.Deposits`, one with no
  reservation rights.
- A synthetic table and at least two free tables in one area.

## Test data

| Item | Value |
|---|---|
| Customer | `Khách UAT-23`, phone ending `0023` |
| Table | `UAT-23` and a second table in the same area |
| Deposit | `100.000 ₫` cash, then a small transfer with an external reference |

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US23-01 | Happy path | Create a booking for the table, open the daily timeline, check the guest in, then **Xếp bàn** and open the bill. | The booking shows on the timeline with a masked phone, check-in changes its state, and the bill carries the booking/customer/table snapshot. | RETEST REQUIRED | — |
| US23-02 | Invalid/boundary | Book the same table at an overlapping time, book in the past, leave name/phone empty, and enter a negative or fractional deposit. | Overlap is refused unless an override reason is given (reason kept immutably); past/empty/invalid amounts are refused field-locally. | RETEST REQUIRED | — |
| US23-03 | Disabled/unavailable | Archive the booked table, then open the booking; open `/reservations` with the module off. | The booking keeps its table snapshot and reports the archived table; the module-off state is explained. | RETEST REQUIRED | — |
| US23-04 | Permission denial | Sign in with view-only rights and try to create/edit/check in; without deposit rights and try to collect. | Actions are hidden or refused; view-only still reads the timeline with masked phones. | RETEST REQUIRED | — |
| US23-05 | Restart/offline | After the flows above, restart with no network and reopen the timeline and the booking. | Bookings, states and deposit balances restored exactly. | RETEST REQUIRED | — |
| US23-06 | Deposits | Collect `100.000 ₫` cash, then **Áp dụng tiền cọc** on a bill, then refund part and forfeit the rest with reasons. | The deposit is a liability (not revenue, not a discount), application is capped by the remaining total, and refund/forfeit are capped by the available balance and require a reason. | RETEST REQUIRED | — |
| US23-07 | Failure/retry/recovery | Double-submit the booking, re-apply the deposit, and reverse a refund attempt that exceeded the balance. | One booking, one allocation, and the over-refund is refused with the balance unchanged. | RETEST REQUIRED | — |
| US23-08 | Waitlist | Add a walk-in to the waitlist, seat it, then cancel another entry. | The waitlist keeps order and timestamps; seating converts the entry and leaves the cancellation audited. | RETEST REQUIRED | — |

## Related impact

- A seated booking attaches its snapshot to the bill; paying the bill does not rewrite the booking.
- Deposit money is separate from sales revenue: the close-shift cash figure and the daily report must reconcile without double
  counting.
- Override reasons become audit evidence and cannot be edited afterwards.

## Cleanup

Seat or cancel every synthetic booking, refund or forfeit the deposit balance to zero, and archive the synthetic table.

## Automated test mapping

- Real app: `UnoReservationsAndDepositsTests` (booking, overlap, check-in, deposit apply/refund), run with `POS_RUN_UNO_E2E=1`; a
  skipped test is **NOT RUN**.
- Core: overlap rules, deposit liability arithmetic and allocation caps in `tests/Pos.Core.Tests`.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No online/guest booking channel and no SMS/notification delivery; the daily timeline is not realtime across devices.
