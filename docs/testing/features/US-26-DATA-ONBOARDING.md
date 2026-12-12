# US-26 — Data import and onboarding

**Capability:** US-26 onboarding and CSV import · **Route:** **Nhập dữ liệu** (`/data-onboarding`) and `/store-setup` · **Applies to:** current development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12

## How to use this checklist

1. Use a dedicated, backed-up UAT profile/database.
2. Run `US26-01` onwards in order.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.

## Scope

The eight-step setup wizard and CSV v1 import for categories, products, options, customers, ingredients, opening stock and
suppliers, including duplicate policy, error preview and batch rollback.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); a separate UAT profile.
- An account with `Data.ImportManage` and one without; the CSV templates shipped by the app.
- Synthetic CSV files with: a valid set, a duplicate row, an invalid date, an unknown ingredient unit and an over-long value.

## Test data

| Item | Value |
|---|---|
| Products CSV | 3 rows, one duplicating an existing product |
| Opening stock CSV | 2 rows, one with an unknown unit |
| Customers CSV | 2 synthetic people with masked phones |

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US26-01 | Happy path | Walk `/store-setup` through its steps, then import the valid CSV set from **Nhập dữ liệu** and check the catalogue and opening stock. | Progress is saved locally, **Vào bán hàng** stays available, the import preview lists every row and the committed data appears in the catalogue and inventory. | RETEST REQUIRED | — |
| US26-02 | Invalid/boundary | Import a file with a duplicate key, a bad date, an unknown unit, a wrong column count and a row over the length limit; try XLSX. | Each problem is listed with file and row before commit; choosing **Từ chối** stops the batch; XLSX is rejected as unsupported. | RETEST REQUIRED | — |
| US26-03 | Disabled/unavailable | Import while the inventory module is off (opening-stock rows), then with the file store unavailable. | Inventory rows are refused with a clear reason; a missing file is reported without a partial commit. | RETEST REQUIRED | — |
| US26-04 | Permission denial | Sign in without `Data.ImportManage`; check navigation, the route and an import submit. | Denied route and action, no partial write. | RETEST REQUIRED | — |
| US26-05 | Restart/offline | Import a batch, restart the app, reopen the wizard and the import history; repeat offline. | The imported data and wizard step persist; nothing depends on the network. | RETEST REQUIRED | — |
| US26-06 | Failure/retry/recovery | Import, then roll the batch back; retry the same file; import a newer dependent batch first. | Rollback removes exactly that batch; a retry does not duplicate rows; a newer dependency blocks rollback with a clear message. | RETEST REQUIRED | — |

## Related impact

- Imported catalogue prices feed price books and checkout; imported opening stock feeds recipes and cost.
- Import never creates orders, cash movements or invoices.
- Rollback is per batch and must not touch later dependants; never fix import data by editing SQLite.

## Cleanup

Roll back the synthetic batches, archive the imported products, and restore the wizard state.

## Automated test mapping

- Real app: onboarding/import coverage in `tests/Pos.E2E.Tests/Uno/*`, run with `POS_RUN_UNO_E2E=1`; a skipped test is **NOT RUN**.
- Core: CSV parsing, duplicate policy, batch rollback and dependency ordering in `tests/Pos.Core.Tests`.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

XLSX is unsupported; cross-unit conversion is unsupporte
