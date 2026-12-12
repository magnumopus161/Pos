# US-17 — Cash ledger and paid in/out

**Capability:** US-17 cash ledger · **Route:** **Sổ quỹ** (`/cash-ledger`) · **Applies to:** current development build
(`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12

## How to use this checklist

1. Use a dedicated, backed-up UAT profile/database.
2. Run `US17-01` onwards in order.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.

## Scope

Opening cash, sale and change movements, paid-in/paid-out entries with a reason, reversal of a cash entry, and the reconciliation
that the shift close reads.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); a separate UAT profile.
- Two synthetic accounts: one with the cash-ledger permissions (`CashLedger.View/Create/Reverse`), one without.
- An open shift with opening cash `1.000.000` (or the value you record).

## Test data

| Item | Value |
|---|---|
| Shift | `UAT-17`, opening cash recorded |
| Sale | one small cash order |
| Paid-in | `50.000 ₫`, reason `Nạp tiền lẻ UAT-17` |
| Paid-out | `20.000 ₫`, reason `Mua đá UAT-17` |
| Reversal | reverse the paid-out entry with reason `Nhập nhầm UAT-17` |

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US17-01 | Happy path | Sell one cash order, then record a paid-in and a paid-out with reasons, and read the ledger. | Sale and change rows appear automatically; each manual entry keeps its reason and operator; the running balance matches the arithmetic. | RETEST REQUIRED | — |
| US17-02 | Invalid/boundary | Try an empty reason, a zero or negative amount, a non-integer amount, a paid-out larger than the balance with negative balances disallowed, and a duplicated submit. | Each attempt is refused field-locally; the balance never goes below the configured floor; no duplicate row. | RETEST REQUIRED | — |
| US17-03 | Disabled/unavailable | Disable the cash-ledger feature (or close the shift) and try to add an entry. | The route refuses and the action is hidden; existing rows stay readable. | RETEST REQUIRED | — |
| US17-04 | Permission denial | Sign in without the create/reverse permission; check navigation, the direct route and a submit action. | Denied route and action, no row created. | RETEST REQUIRED | — |
| US17-05 | Restart/offline | After the entries above, close the app, reopen with no network, reopen the ledger. | Rows and balance restored; no recalculation drift; no duplicate from the reopen. | RETEST REQUIRED | — |
| US17-06 | Failure/retry/recovery | Reverse the paid-out entry, retry the reversal, then close the shift and compare the expected cash. | One reversal row, balance restored once, close-shift expected cash equals the ledger total. | RETEST REQUIRED | — |
| US17-07 | Shift close reconciliation | Close the shift with exact counted cash, then with a discrepancy and a mandatory note. | Exact cash closes cleanly; a discrepancy requires the note before it can close, and the report records both figures. | RETEST REQUIRED | — |

## Related impact

- The close-shift report and the daily revenue report read this ledger; a mismatch there is a `FAIL`, not a rounding issue.
- A reversal never deletes the original row: both remain with their reasons and actors.
- A card or QR sale adds no cash movement; only the cash part of a combined tender does.

## Cleanup

Leave the ledger intact, close the shift through the UI, and archive the synthetic shift only on the disposable profile.

## Automated test mapping

- Real app: `UnoReportsShiftCloseAndCashLedgerTests` (sale/change rows, paid in/out, reversal, close-shift discrepancy), run with
  `POS_RUN_UNO_E2E=1`; a skipped test is **NOT RUN**.
- Core: ledger arithmetic, reversal and close-shift contracts in `tests/Pos.Core.Tests`.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No independent clean-machine run and no physical drawer count reconciliation have been recorded.
