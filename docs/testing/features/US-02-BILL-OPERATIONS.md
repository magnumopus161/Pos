# US-02 — Bill transfer, merge and split

**Capability:** US-02 open-bill operations · **Route:** **Bill đang mở** (`/open-bills`) with the sales screen · **Applies to:**
current development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12 (not yet
verified by an independent tester)

> Manual UAT for moving a bill between tables, merging two bills and splitting lines into a new bill. Out of scope: changing
> permissions or defaults, real data, and any GA claim.

## How to use this checklist

1. Fill in the run header; use a dedicated UAT database/profile.
2. Run `US02-01` onwards in order; a failure stops the dependent cases.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.
4. Record evidence on the case row; an automated pass does not replace manual UAT.

| App version/commit | Database/profile | Tester | Date/time |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Scope

Open a bill at a table, add lines, transfer it to another table, split a line into a new bill, merge the two back together,
pay one bill and keep the other open. Every operation keeps a revision and an audit trail and never edits a bill that is
locked for payment.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); separate, backed-up test
  profile/database.
- Two synthetic accounts: one with `SalesAccess`, one without. Open a shift.
- Dining module enabled; two areas and two tables available.

## Test data

| Item | Value |
|---|---|
| Areas | `Khu A`, `Khu B` |
| Tables | `UAT-02A` (area A), `UAT-02B` (area B) |
| Product | `Trà UAT 02`, cheap, active |
| Standard bill | 2 lines of `Trà UAT 02` at table `UAT-02A` |

Record baseline order, cash, stock and open-bill counts before starting.

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US02-01 | Happy path — open, transfer, split, merge | Open a bill at `UAT-02A`, add 2 lines, transfer it to `UAT-02B`, split 1 line into a new bill, merge the two, pay one and leave the other open. | Source table released to `Available`, target table `Occupied`; split creates a new bill with the moved line and correct totals; merge restores one bill; the paid bill keeps its snapshot and the open bill keeps its lines. | RETEST REQUIRED | Historical focused F&B run passed 9/9 (transfer, split/merge recalculation, reopen and restart persistence). |
| US02-02 | Invalid/boundary | Try to transfer to an occupied table, split the only line of a bill, merge two bills in different states, and transfer a bill already locked for payment. | Each attempt is refused with a clear message; bill lines and totals unchanged. | RETEST REQUIRED | — |
| US02-03 | Disabled/unavailable | Disable the dining module, save, then check `/open-bills`, the transfer/split/merge actions and a direct route. | Actions hidden, route denied, existing bills readable but not movable. | RETEST REQUIRED | — |
| US02-04 | Permission denial | Sign in without `SalesAccess`. | No open-bill navigation, direct route denied, no mutation. | RETEST REQUIRED | — |
| US02-05 | Restart/offline | After a transfer + split, close the app completely and reopen with no network. | Bills, revisions, table assignments and line quantities restored; no duplicate bill or line. | RETEST REQUIRED | — |
| US02-06 | Failure/retry/recovery | Double-click the transfer confirm, retry the same split, then retry the same merge. | Exactly one revision per operation; no duplicated cash, stock movement or kitchen ticket. | RETEST REQUIRED | — |

## Mandatory execution details

- **Screens:** sales screen and **Bill đang mở** (`/open-bills`).
- **Minimum synthetic data:** two areas, two tables, one cheap product; record bill/order codes for the restart check.
- **Happy path:** open → transfer → split → merge → pay → keep one open.
- **Invalid/boundary:** at least five relevant rejections (occupied target, empty split, wrong state, locked bill, missing
  table).
- **Disabled/unavailable:** turn the module off and confirm the UI fails closed.
- **Permission denial:** navigation link, direct URL and submit action.
- **Restart/offline:** close the app completely, reopen the same profile.
- **Failure/retry/recovery:** repeat the same operation twice and compare revisions.
- **Downstream comparison:** bill id, table id, status, line quantities and receipt snapshot; no duplicated cash, stock or
  kitchen ticket.

## Related impact

- Table status follows the bill: transfer releases the source table and occupies the target; a paid bill moves its table to
  `NeedsCleaning`.
- Audit records the source/target bill and the revision; a locked (payment-in-progress) bill cannot be moved, split or
  merged.
- Kitchen tickets and stock movements must not be re-sent for lines that already left the kitchen or were already prepared.

## Cleanup

Finish or cancel each synthetic bill in its normal lifecycle, archive the UAT tables, restore toggles and permissions, and
close the test shift. Never delete immutable ledger rows.

## Automated test mapping

- Real app: `tests/Pos.E2E.Tests/Uno/UnoServiceModesAndTableBillsTests.cs` for bill/table operations; run with
  `POS_RUN_UNO_E2E=1`; a skipped test is **NOT RUN**.
- Core: `tests/Pos.Core.Tests` — bill operation contracts (transfer/split/merge recalculation and revisions).
- The LAN variants of transfer/split/merge (kinds 5–7) are automated only and must fail closed on an old Client.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No independent clean-machine dry-run. A LAN bill transfer/split/merge has automated recovery coverage only, and no physical
two-device run has been recorded.
