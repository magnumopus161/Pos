# US-04 — Cup labels

**Capability:** US-04 cup labels · **Applies to:** current development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product
QA · **Last verified:** 2026-12-12 (not yet verified by an independent tester)

> Manual UAT for the label preview/printer action on the sales screen and the label settings. Out of scope: changing
> permissions or defaults, real data, and any GA claim.

## How to use this checklist

1. Fill in the run header; use a dedicated UAT database/profile.
2. Run `US04-01` onwards in order; do not skip preconditions or cleanup.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.
4. Record evidence on the case row; an automated pass does not replace manual UAT.

| App version/commit | Database/profile | Tester | Date/time |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Scope

Print (or preview) one label per cup from a cart, reprint a single label, and confirm that cancelling a line removes its
pending label. Financial totals are unaffected by label printing.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); separate, backed-up test
  profile/database.
- Two synthetic accounts: one with `SalesAccess` + `SettingsManage`, one without. Open a shift.
- **Cài đặt → Tính năng tùy chọn** / label settings: `LabelPrinterSettings.Enabled` decides whether the footer and per-line
  print/reprint actions appear at all (default off).
- A label adapter is configured: **TCP9100** to a label printer, a vendor share, or the preview path when no hardware is
  available.

## Test data

| Item | Value |
|---|---|
| Product | `Trà sữa UAT-04` |
| Options | `Ít đá`, `50 đường` |
| Customer name | `UAT04` |
| Standard cart | 2 cups with different options |

Record baseline order, cash, stock and label counts before starting.

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US04-01 | Happy path | Enable label printing, create a cart with 2 cups and different options, preview a label, print both, then reprint one. | One label per cup with product, options, customer name and sequence; reprint produces exactly one more label and no new order line. | RETEST REQUIRED | Preview path is automated; physical label render and size are manual. |
| US04-02 | Invalid/boundary | Print with an empty cart, with label printing disabled, with an unreachable printer, and after cancelling a line. | Refused with a clear message; no label for the cancelled line; sale can still be completed. | RETEST REQUIRED | — |
| US04-03 | Disabled/unavailable | Turn `LabelPrinterSettings.Enabled` off, save, re-enter the sales screen. | Footer and per-line print/reprint actions are hidden; nothing else changes. | RETEST REQUIRED | — |
| US04-04 | Permission denial | Sign in with the account without `SettingsManage`; check the settings page and a direct route. | Label settings denied; printing from a cart follows the sales permission only. | RETEST REQUIRED | — |
| US04-05 | Restart/offline | After printing labels for a cart, close the app completely, reopen with no network. | Cart, printed-label state and sequence restored; no duplicate label or line. | RETEST REQUIRED | — |
| US04-06 | Failure/retry/recovery | Double-click print and retry after a printer timeout. | No duplicate order/line; a failed print never blocks the sale. | RETEST REQUIRED | — |

## Mandatory execution details

- **Screens:** sales screen (cart) and **Cài đặt** for the adapter/enable setting.
- **Minimum synthetic data:** one product with two options, one customer name; record order codes.
- **Happy path:** two cups with different options → preview → print → reprint one → complete the sale.
- **Invalid/boundary:** at least five screen-relevant rejections (empty cart, disabled feature, unreachable printer,
  cancelled line, oversized note).
- **Disabled/unavailable:** turn the feature off and confirm fail-closed behaviour.
- **Permission denial:** navigation link, direct URL, submit action.
- **Restart/offline:** close the app completely and reopen the same profile.
- **Failure/retry/recovery:** repeat the print action and compare label/order counts.
- **Downstream comparison:** one label per cup carrying order/line/options/sequence; a reprint creates no order or line; a
  cancelled line has no active label.

## Related impact

- Label printing is recorded as a marked preview/print job and changes no financial value.
- The stock movement comes from the paid order only; cancelling a line before payment must not deduct stock.
- Selecting `LabelPrinterSettings.Enabled` affects both the footer action and the per-line print/reprint actions.

## Cleanup

Cancel unfinished carts, keep the printed evidence, remove preview files, restore the label adapter/enable setting and the
account permissions, and close the test shift.

## Automated test mapping

- Real app: `tests/Pos.E2E.Tests/Uno/*` label/preview coverage together with the sales/checkout tests, run with
  `POS_RUN_UNO_E2E=1`; a skipped test is **NOT RUN**.
- Core: `tests/Pos.Core.Tests` — label payload (order, line, options, sequence) and idempotency.
- Physical label size, font and alignment stay manual on real hardware.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No physical label printer is certified on this machine, and no Android or clean-machine pass has been recorded. Only the
preview/TCP path is automated.
