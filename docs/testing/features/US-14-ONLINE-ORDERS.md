# US-14 — Online and delivery orders

**Capability:** US-14 online orders · **Route:** **Đơn online** (`/online-orders`) plus `/checkout` · **Applies to:** current
development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12

## How to use this checklist

1. Use a dedicated, backed-up UAT profile/database.
2. Run `US14-01` onwards in order.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.

## Scope

The `SourceOrders` table (one order per `(store, channel, external_id)`), duplicate rejection, completing an order into a bill, and
the rule that price, stock and reports only change after the bill is paid.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); a separate UAT profile.
- Accounts: one with `SalesAccess`, one without.
- Inbound JSON orders built from the documented schema (no real aggregator account, no customer PII).

## Test data

| Item | Value |
|---|---|
| Order | channel `test`, `external_id` `UAT14-0001` |
| Lines | one mapped product, one unmapped item, quantity and price mismatch on purpose |
| Customer | synthetic name, phone ending `0014` |

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US14-01 | Happy path | Import one valid inbound order, open **Đơn online**, complete it into a bill and pay. | One `SourceOrders` row, the mapping state visible, one bill, and the paid order appears in reports and stock movements once. | RETEST REQUIRED | — |
| US14-02 | Invalid/boundary | Import the same `external_id` twice, a missing product, a zero/negative quantity, a price mismatch and an unsupported channel. | The duplicate is refused by the unique key, and each invalid payload is rejected with a readable reason and no row. | RETEST REQUIRED | — |
| US14-03 | Disabled/unavailable | Unmap the product, then import a line referring to it; disable the channel and re-import. | The unmapped line is clearly marked and cannot be completed until resolved; a disabled channel refuses the order. | RETEST REQUIRED | — |
| US14-04 | Permission denial | Sign in without `SalesAccess` and open `/online-orders`. | The route and its actions are denied and nothing is rendered. | RETEST REQUIRED | — |
| US14-05 | Restart/offline | Import, restart with no network, reopen the list and complete the bill. | The order row and its state persist; completing offline works because everything is local. | RETEST REQUIRED | — |
| US14-06 | Failure/retry/recovery | Complete the same order twice, retry after an interrupted completion, and pay the resulting bill. | Exactly one bill and one payment; a second completion is refused or resumes the original bill. | RETEST REQUIRED | — |

## Related impact

- Prices on inbound orders are not trusted: the POS recomputes from the catalogue, so a price mismatch shows up as a difference, not
  as a cheaper sale.
- Stock only moves when the bill is paid; an imported-but-unpaid order changes nothing.
- Duplicate protection is per store and channel; never create a second row to fix a mapping problem.

## Cleanup

Delete the synthetic inbound orders, cancel or complete the resulting bill, and confirm no stock movement was created by the imports.

## Automated test mapping

- Real app: `UnoOnlineOrdersTests` (import, duplicate, complete, pay), run with `POS_RUN_UNO_E2E=1`; a skipped test is **NOT RUN**.
- Core: unique-key handling, mapping and price-recompute contracts in `tests/Pos.Core.Tests`.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No live aggregator integration, no webhook or polling receiver, and no delivery-status tracking: orders are imported, not synced.
