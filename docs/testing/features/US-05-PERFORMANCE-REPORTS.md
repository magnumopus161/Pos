# US-05 — Item, option and shift reports

**Capability:** US-05 reporting · **Route:** **Báo cáo** (`/reports`) · **Applies to:** current development build (`src/Pos.Uno`) ·
**Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12

## How to use this checklist

1. Use a dedicated, backed-up UAT profile/database.
2. Run `US05-01` onwards in order.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.

## Scope

Revenue by day and shift, top products and options, payment mix, discount/VAT/service-charge totals and export, reconciled against
the paid orders and the cash ledger.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); a separate UAT profile.
- Two synthetic accounts: one with reporting access, one without.
- A shift containing at least two paid orders (one cash, one card if enabled) and one void/refund when the guide asks for it.

## Test data

| Item | Value |
|---|---|
| Shift | `UAT-05` |
| Orders | 2 paid (cash, card) + 1 reversed order |
| Products | two different products, one with an option |
| Period | the business date of the shift |

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US05-01 | Happy path | Open **Báo cáo** for the business date, read the summary, the product list, the payment mix and the shift detail; export once. | Totals equal the sum of the paid orders; the reversed order is shown as a correction, not as revenue; the export matches the screen. | RETEST REQUIRED | — |
| US05-02 | Invalid/boundary | Choose an empty date range, an inverted range, a future date and a very wide range. | Empty result explained clearly; inverted range refused; no crash and no partial numbers. | RETEST REQUIRED | — |
| US05-03 | Disabled/unavailable | Disable a module that feeds a report (for example inventory cost) and reopen. | The report still loads and marks the unavailable section instead of showing a wrong zero. | RETEST REQUIRED | — |
| US05-04 | Permission denial | Sign in without reporting access; check navigation, `/reports` directly and an export action. | Denied route and export, no data leak. | RETEST REQUIRED | — |
| US05-05 | Restart/offline | Restart with no network and reopen the same report. | Identical numbers; reports are computed locally. | RETEST REQUIRED | — |
| US05-06 | Failure/retry/recovery | Re-open the report repeatedly and re-export; then reverse an order and reopen the report. | No duplicated revenue from re-opening or re-exporting; the reversal changes the totals once. | RETEST REQUIRED | — |

## Related impact

- Cash ledger, shift close and the payment report must agree with these totals; a mismatch is a `FAIL`.
- Cost and margin sections depend on purchase receipts and recipes; a zero cost without a receipt must stay flagged.
- Exports are files on the shop machine only; nothing is uploaded.

## Cleanup

Restore the date range and filters, delete exported files that are not needed as evidence, and keep the shift data.

## Automated test mapping

- Real app: `UnoReportsShiftCloseAndCashLedgerTests` (daily revenue, product totals, export), run with `POS_RUN_UNO_E2E=1`; a skipped
  test is **NOT RUN**.
- Core: `DailyRevenueReportTests` and report aggregation contracts in `tests/Pos.Core.Tests`.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No independent clean-machine run. Multi-branch aggregation is US-32/BRANCH-REPORTS territory and is file-based, not realtime.
