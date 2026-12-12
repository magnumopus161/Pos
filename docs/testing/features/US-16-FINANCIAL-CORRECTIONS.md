# US-16 — Cancellation and refund (financial corrections)

**Capability:** US-16 financial corrections · **Route:** **Hủy / hoàn tiền** (`/financial-corrections`) with `/history` ·
**Applies to:** current development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12
(not yet verified by an independent tester)

> Manual UAT for cancelling a paid transaction, refunding part of it and refunding it fully, with a reason.

## How to use this checklist

1. Fill in the run header; use a dedicated UAT database/profile.
2. Run `US16-01` onwards in order; a failure stops the dependent cases.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.
4. Record evidence on the case row; an automated pass does not replace manual UAT.

| App version/commit | Database/profile | Tester | Date/time |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Scope

Reverse a paid order — fully or partially — and confirm that cash, stock, loyalty, coupons, invoice and reports are reversed
exactly once and that the correction links back to the original order. Out of scope: changing permissions or defaults, real
data and any GA claim.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); separate, backed-up test
  profile/database.
- Two synthetic accounts: one with `FinancialCorrections.View/Create/Approve`, one without. Open a shift.
- A paid order to correct, containing at least one item, VAT, a service charge (if enabled) and a loyalty customer (if used).

## Test data

| Item | Value |
|---|---|
| Order | `UAT-16` paid order: 2 line items, VAT on, loyalty customer attached |
| Correction reason | `UAT16 hoàn tiền` |
| Partial refund | refund one line |
| Full refund | refund the remainder |

Record baseline order, cash-ledger, stock-movement, loyalty and invoice counts before starting.

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US16-01 | Happy path — cancel a paid order | Open `/history`, choose the `UAT-16` order, run the cancel action with reason `UAT16 hoàn tiền`. | Order shows a cancellation, cash ledger gets one matching reversal, stock returns once, and the reason plus operator are audited. | RETEST REQUIRED | — |
| US16-02 | Happy path — partial then full refund | Refund one line, then refund the remainder of the same order. | Two corrections link to the original order; the sum equals the order total; no double reversal. | RETEST REQUIRED | — |
| US16-03 | Invalid/boundary | Try an empty reason, a refund larger than the remainder, a second full refund of the same order, and a refund outside the shift. | Each attempt is refused with a field-local or dialog error; nothing is reversed twice. | RETEST REQUIRED | — |
| US16-04 | Permission denial | Sign in without the correction rights; check the navigation entry, `/financial-corrections` directly and a submit action. | No navigation, direct route denied, no mutation or audit row. | RETEST REQUIRED | — |
| US16-05 | Disabled/unavailable | Turn the financial-corrections feature toggle off, save, then reopen `/history` and the correction screen. | Correction actions hidden and the direct route refuses; existing corrections stay readable. | RETEST REQUIRED | — |
| US16-06 | Restart/offline | After one partial refund, close the app completely, reopen with no network, then finish the refund. | The earlier correction persists; the second one applies to the correct remainder; no duplicated reversal. | RETEST REQUIRED | — |
| US16-07 | Failure/retry/recovery | Double-click the confirm button and retry after a safe failure. | Exactly one correction and one ledger reversal; the audit shows a single entry. | RETEST REQUIRED | — |

## Related impact

- **Cash ledger:** the reversal appears once with the correction reference; close-shift expected cash must include it.
- **Stock and loyalty:** a cancelled paid order returns stock and reverses points/coupons once; a partial refund reverses
  only the refunded lines.
- **Invoice:** a correction of an issued e-invoice needs the provider-specific adjustment path; nothing here rewrites the
  original invoice record.
- **Reports:** net revenue, discount and payment mix must match the corrections; the original order stays immutable.

## Cleanup

Leave the corrections in place as audit records on the disposable profile, restore the toggles and permissions, verify the
cash ledger totals, and close the test shift.

## Automated test mapping

- Real app: correction flows in `tests/Pos.E2E.Tests/Uno/*` together with the cash-ledger group, run with
  `POS_RUN_UNO_E2E=1`; a skipped test is **NOT RUN**.
- Core: `tests/Pos.Core.Tests` — reversal idempotency, partial refund arithmetic and ledger linkage.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No independent clean-machine dry-run and no live payment-provider refund. Provider-side refunds (bank/EDC) must be handled
in the provider portal and reconciled manually.
