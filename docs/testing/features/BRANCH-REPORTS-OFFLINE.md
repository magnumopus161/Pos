# US-L11 — Offline branch reports (file-based multi-branch)

**Capability:** US-L11 offline branch export and HQ aggregation · **Route:** **Báo cáo chi nhánh** (`/branch-reports`) ·
**Applies to:** current development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12

## How to use this checklist

1. Record app/commit, environment and time.
2. Run the cases in order and record `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.
3. On a failure, put the issue and redacted evidence on that row.

## Scope

A branch exports a `.posreport` file for a period; HQ imports several files and aggregates them. No cloud, no realtime sync, no
branch-to-branch channel. Out of scope: changing permissions or defaults, real shop data, and any GA statement.

## Prerequisites

- UAT databases with at least two distinct branch identities (two profiles/machines or two test databases), each with a few paid
  orders in the same period.
- An account with `Reports.Orders` for export, and one that also has `Data.ImportManage` for aggregation; an account with neither.
- **Cài đặt → Định danh cửa hàng local** filled in with organization/branch/device before exporting.

## Test data

| Item | Value |
|---|---|
| Branch A / B | two distinct store identities, same period |
| Period | one day and a 31-day range crossing a month |
| Tampered file | a copied `.posreport` with one amount edited |

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| USL11-01 | Happy path — export | In branch A open `/branch-reports`, choose a period with orders, choose a folder and press **Xuất báo cáo kỳ**. | A `.posreport` is written with the store key and period in its name; the UI shows the path; the file carries organization/branch/device identity, gross/net revenue, order count, VAT, payments, cash ledger and top products. No `.partial` residue remains. | RETEST REQUIRED | — |
| USL11-02 | Happy path — aggregate | As manager open `/branch-reports`, select the A and B files and press **Tổng hợp**. | The aggregate identity, gross/net revenue, order count and VAT are shown, the per-branch table matches each file, and chain-wide top products add up. | RETEST REQUIRED | — |
| USL11-03 | Invalid/boundary | Export a single day, a long period, a reversed period, and select many files at once. | A reversed period is refused before writing; valid periods export correctly; multi-file selection works and lists what was chosen. | RETEST REQUIRED | — |
| USL11-04 | Invalid — checksum | Edit an amount inside one `.posreport`, then import it together with valid files. | The edited file is rejected for a checksum mismatch while the valid files still aggregate. | RETEST REQUIRED | — |
| USL11-05 | Invalid — file/schema | Import malformed JSON, a file missing a field, an empty file, a file over 8 MB and a nonexistent path. | Each is rejected with its own Vietnamese message; the failing files are listed and the valid aggregate stays visible. | RETEST REQUIRED | — |
| USL11-06 | Duplicate handling | Import the same file twice in one aggregation and again in a later one; then import an overlapping period from the same branch. | A repeated export ID or a re-export of the same branch/period is skipped, an overlapping period is refused, revenue is never counted twice, and the UI says so. | RETEST REQUIRED | — |
| USL11-07 | Permission denial | Sign in with only `Reports.Orders`: open the page and try to aggregate; also with neither permission. | Export is allowed, the aggregation area asks for the import permission and the call is blocked; without `Reports.Orders` the route denies. | RETEST REQUIRED | — |
| USL11-08 | Restart/offline | Export with no network, restart the app, then import the retained file. | Export and import work fully offline, the file survives the restart and no cloud request occurs. | RETEST REQUIRED | — |
| USL11-09 | Downstream | After exporting/importing, check the daily revenue report, the cash ledger and the transaction history of each branch. | No order or ledger row is created; the figures are unchanged; backup/restore still works. | RETEST REQUIRED | — |

## Related impact

- Branch reports only read paid orders and the cash ledger; they never create or edit an order. If an aggregate disagrees with the
  branch's own report, stop and compare the period and the file set before trusting either number.
- The identity block in the file comes from **Định danh cửa hàng local**; a missing identity makes the aggregate ambiguous.

## Cleanup

Delete the synthetic `.posreport` files from shared folders, remove the import temp folder, close the test shift and verify database
integrity.

## Automated test mapping

- `tests/Pos.Core.Tests/BranchReportTests.cs`: round-trip/tamper/atomic export, aggregation, dedup/overlap and foreign-organization
  rejection.
- Real app: branch-report coverage in `tests/Pos.E2E.Tests/Uno/*` (export through the UI, multi-file aggregation, aggregate survives a
  restart), run with `POS_RUN_UNO_E2E=1`; a skipped test is **NOT RUN**.
- UI contracts: `DesignSystemContractTests` (page header/picker/permission, no native date or select) and `AccessibilityAuditTests`.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

- The report aggregates one VAT line from a rate inferred from total revenue; a shop using several VAT rates in one period needs a
  breakdown before this is used for tax filing.
- SHA-256 detects an accidental edit but is not a signature and does not prove the sender; only accept files over an approved
  internal channel.
- No realtime sync, no detection of a missing branch and no import history: every aggregation must select the complete intended set.
- No independent clean-machine dry run of the branch-report flow has been recorded.
