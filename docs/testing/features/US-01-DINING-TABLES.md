# US-01 — Tables and areas

**Capability:** US-01 dining areas and tables · **Route:** **Bàn** (`/tables`) with the sales screen · **Applies to:** current
development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12 (not yet verified by
an independent tester)

> Manual UAT for areas and tables, plus the sales screen to confirm the operational effect. Out of scope: changing
> default permissions, real data, and any GA claim.

## How to use this checklist

1. Fill in the run header; use a dedicated UAT database/profile.
2. Run `US01-01` onwards in order; do not skip preconditions or cleanup.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.
4. Record evidence on the case row. An automated pass does not replace manual UAT.

| App version/commit | Database/profile | Tester | Date/time |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Scope

Create, edit, archive/restore and delete areas and tables, then confirm that a paid order moves the table status correctly
and that open bills keep their table snapshot.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); separate, backed-up test
  profile/database.
- Three synthetic accounts: one with `DiningManage`, one with only `SalesAccess`, one with neither. Open a shift if the sales
  screen requires one.
- The dining module enabled in **Cài đặt → Tính năng tùy chọn**.
- Record app version, schema, commit and start time; never capture secrets, real contact details or internal endpoints.

## Test data

| Item | Value |
|---|---|
| Area A | `Khu UAT-01` |
| Area B | `Khu UAT-01B` (for the delete/restore case) |
| Tables | `UAT-01A`, `UAT-01B` in `Khu UAT-01` |
| Kitchen station | `Bếp UAT-01` |
| Bar station | `Bar UAT-01` |
| Product | any active product with a small price |

Record baseline order, cash and table-status counts before starting. Do not use real organisation or customer data.

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US01-01 | Happy path | On **Bàn** create `Khu UAT-01` and tables `UAT-01A`/`UAT-01B`, assign the stations, save, then open a bill at `UAT-01A` from the sales screen and pay it. | Area and tables listed as `Available`; the open bill shows the table; after payment the table moves to `NeedsCleaning` and the order carries the table snapshot. | RETEST REQUIRED | Historical focused run covered area create/select plus restart persistence; table transfer/paid status retested separately. |
| US01-02 | Invalid/boundary | Try an empty area name, a duplicate area name, a duplicate table name in the same area, a name differing only by case or extra spaces, and a very long name. | Field-local errors; the store-unique area name and per-area unique table name are enforced after trimming and case folding; nothing saved. | RETEST REQUIRED | Uniqueness checks were added on 2026-09-19. |
| US01-03 | Disabled/unavailable | Disable the dining module in **Cài đặt → Tính năng tùy chọn**, save, then check the sidebar, the direct route and the sales screen table action. | No dining navigation, direct route denied, table action hidden, existing data kept. | RETEST REQUIRED | — |
| US01-04 | Permission denial | Sign in with `SalesAccess` only, then with an account holding neither permission. | Sales-only account sees no table management and cannot open `/tables`; the other account is denied everywhere. | RETEST REQUIRED | Historical permission run passed for privileged navigation and direct routes. |
| US01-05 | Restart/offline | After creating areas/tables and paying a bill, close the app completely, reopen with no network. | Areas, tables, statuses and the table snapshot on the order are restored; no duplicate record. | RETEST REQUIRED | — |
| US01-06 | Failure/retry/recovery | Delete an area that still has tables; double-click save on a new table; retry the same delete. | Deletion is refused while tables exist; repeated saves create one record; a retry never removes a second area. | RETEST REQUIRED | — |

## Mandatory execution details

- **Screens:** **Bàn** (`/tables`) and the sales screen.
- **Minimum synthetic data:** one area with two tables and a station assignment; record bill/order codes for the restart
  check.
- **Happy path:** create area → create tables → archive/restore → delete → open a bill at a table → pay it and read the new
  table status.
- **Invalid/boundary:** empty required fields, duplicate area/table names, over-long values, archived records.
- **Disabled/unavailable:** turn the module off and confirm the UI fails closed.
- **Permission denial:** check the navigation link, the direct URL and the submit action.
- **Restart/offline:** close the app completely and reopen the same profile.
- **Failure/retry/recovery:** double-click submit or retry the same operation; expect idempotency and no duplicate record.
- **Downstream comparison:** an area with tables cannot be deleted; table/bill/order snapshots agree; no duplicated order
  or cash.

## Related impact

- A paid order is the only thing that moves a table from `Occupied`/`AwaitingPayment` to `NeedsCleaning`; a transferred bill
  releases the source table back to `Available`.
- Existing paid orders keep the table name snapshot even if the table is renamed or archived later.
- The 2026-09-19 change only added whole-store unique area names and per-area unique table names after trimming and case
  folding; nothing else in billing changed.

## Cleanup

Cancel or finish synthetic bills, archive the UAT tables and areas (deletion only when empty), restore the module toggle and
the account permissions, and close the test shift.

## Automated test mapping

- Real app: `tests/Pos.E2E.Tests/Uno/UnoServiceModesAndTableBillsTests.cs` for table bills/status, plus the permission and
  navigation coverage in `UnoRoleMatrixTests`. Run with `POS_RUN_UNO_E2E=1`; a skipped test is **NOT RUN**.
- Core: dining-table contracts in `tests/Pos.Core.Tests`.
- Manual UAT is still required for layout, wording and operator behaviour.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No independent clean-machine dry-run. Physical printer/label hardware, native DPI scaling and Android behaviour are covered
by separate gates.
