# US-11 — Stock alerts and out-of-stock blocking

**Capability:** US-11 stock alerts and blocking · **Applies to:** current development build (`src/Pos.Uno`) · **Schema:** 1 ·
**Owner:** Product QA · **Last verified:** 2026-12-12 (not yet verified by an independent tester)

> Manual UAT for the sales screen and **Kho**. The signature block below is still empty; this document does not by itself
> certify release readiness.

## How to use this checklist

1. Fill in the run header; use a dedicated UAT database/profile.
2. Run `US11-01` onwards in order; do not skip preconditions or cleanup.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.
4. Record evidence or the issue on the case row. Cases explicitly designated automated-only carry `PASS (AUTOMATED)` for
   local synthetic behaviour and still need a manual look at the badge and the blocked item.

| App version/commit | Database/profile | Tester | Date/time |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Scope

Check the badge, the low-stock warnings and the hard block on the sales screen, driven by the inventory and recipe data. Out
of scope: changing permissions or defaults, real data and any GA claim.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); separate, backed-up test
  profile/database.
- Two synthetic accounts: one with `SalesAccess` + `Inventory.Override`, one with `SalesAccess` only. Open a shift if the
  sales screen requires one.
- Enable or disable exactly the modules a case names.
- Record app version, schema, commit and start time; never capture secrets, real contact details or internal endpoints.

## Where the card lives

The **Cảnh báo & giá vốn (US-11)** card sits in **Quản lý món → Kho** (`/inventory`), below **Công thức món (US-9)**. It only
appears after **Cài đặt → Tính năng tùy chọn** has inventory (`Bật kho nguyên liệu (US-8)`) enabled.

## Test data

- Ingredient `Bột US11`, unit `g`, minimum stock `10`.
- Product `Bánh US11`, cheap, recipe `2 g` of `Bột US11` per unit.
- Product `Nước lọc US11` with no recipe, to check the **Chưa gắn công thức** state.
- Account `cashier-us11` with `SalesAccess` and no `Inventory.Override`; a manager account with both rights.
- Enable **Bật kho nguyên liệu (US-8)**, **Bật công thức trừ kho (US-9)**, **Bật cảnh báo hết món (US-11)** and **Chặn
  nhân viên bán món hết hàng**; start with "allow manager-approved oversell" off.
- Set stock with **Kiểm kê** documents and reason `UAT-US11 mức <n>` to `20`, `10` and `1`; never edit the database.

Record a baseline of `Bột US11` stock, movement count, paid order count and the four toggle values before starting.

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US11-01 | Happy path — enough stock | With stock `20`, sell one `Bánh US11` and pay. | Badge **Đủ hàng**, sale allowed, one deduction of `2 g`. | PASS (AUTOMATED) | `UnoInventoryAndStockDeductionTests` covers the deduct path; manual badge check still wanted. |
| US11-02 | Low-stock threshold | Set stock to `10` (equal to the minimum) and reopen the sales screen. | Badge **Sắp hết**, item still sellable. | RETEST REQUIRED | — |
| US11-03 | Out of stock by recipe | Set stock to `1` so the recipe cannot be satisfied, then sell. | Badge **Hết món**; with the hard block on, the item cannot be added; no deduction. | PASS (AUTOMATED) | Covered by the stock-deduction suite; manual screenshot required. |
| US11-04 | Invalid/boundary | Try empty required fields, duplicate code/name, negative values, wrong unit, inverted date range, stale revision. | Field-local error, nothing saved, stock unchanged. | RETEST REQUIRED | — |
| US11-05 | Product without a recipe | Sell `Nước lọc US11`. | Shown as **Chưa gắn công thức**, never treated as out of stock, sells normally. | RETEST REQUIRED | — |
| US11-06 | Cashier cannot approve oversell | Keep stock `1`, enable **Cho quản lý duyệt bán vượt tồn**, sign in as `cashier-us11`, try to sell. | Sale blocked and no approval control is offered; message names the manager approval requirement. | RETEST REQUIRED | — |
| US11-07 | Authorised override | Stock `1`, both toggles on, sign in as the manager with `Inventory.Override`, add `Bánh US11`, enter the oversell reason and complete the sale. | Sale completes with an approval that records the order and the actor; one movement with the override reason. | RETEST REQUIRED | — |
| US11-08 | No double deduction | After US11-07, reopen the paid order/history, refresh the route and try to complete it again. | No second movement, no second order; stock and ledger unchanged. | RETEST REQUIRED | — |
| US11-09 | Alerts disabled | Turn **Bật cảnh báo hết món (US-11)** off with stock still low; refresh the sales screen; turn it back on. | No **Sắp hết**/**Hết món** badge while off, badge returns immediately when on, stock data never changes. | RETEST REQUIRED | — |
| US11-10 | Hard block off | Low stock, sign in as `cashier-us11`, turn **Chặn nhân viên bán món hết hàng** off and oversell approval off, add the item. | Item can be added; the badge still warns; exactly one deduction on payment. | RETEST REQUIRED | — |
| US11-11 | Restart/offline | Record stock, movement count, approval audit and badge states; close the app, reopen without network, sign in. | Same stock, same movements, same approval audit, same badge; nothing recomputed from stale data. | RETEST REQUIRED | — |

## Mandatory execution details

- **Screens:** **Kho** (`/inventory`), **Cài đặt** (`/settings`), the sales screen.
- **Minimum synthetic data:** one low-stock ingredient and one product whose recipe consumes it; record record/order codes
  so they can be re-checked after a restart.
- **Happy path:** configure the low/out thresholds, sell down below the threshold, read the badge, then try to sell while
  out of stock. Refresh or reopen the record after each save.
- **Invalid/boundary:** empty required fields, duplicate code/name/phone, negative or non-integer values, inverted
  date/time, archived records.
- **Disabled/unavailable:** turn the toggle off and confirm the UI fails closed; for a feature that is always local, write
  "not applicable" and check the route permission instead.
- **Permission denial:** check the navigation link, the direct URL and the submit action; expect `Access denied`/hidden
  action and no mutation.
- **Restart/offline:** close the app completely, reopen the same profile, optionally with no network.
- **Failure/retry/recovery:** double-click submit or retry the same data; expect idempotency with no duplicate record,
  ledger row, order or ticket.
- **Downstream comparison:** exactly one stock movement; the out-of-stock item is blocked or warned according to the
  setting; the stock report agrees. Any mismatch is a `FAIL`.

## Related impact

- The badge reflects only current stock, the minimum threshold and the recipe; it never changes stock.
- Stock decreases only when the order is paid, never when an item is viewed or added to the cart.
- With **Chặn nhân viên bán món hết hàng** on, the sales screen checks stock at **Thêm vào giỏ** using the selected
  variant/size recipe; the final checkout re-checks and fails closed.
- One order writes its sale movement once; an override movement must trace back to the order and the actor.
- A product without a recipe is **Chưa gắn công thức**, not out of stock.
- Minimum evidence: screenshots of **Đủ hàng**/**Sắp hết**/**Hết món**, the blocked item, and the override order code with
  the movements filtered for `Bột US11`.

## Cleanup

- Cancel unpaid carts; never delete or edit movements of a paid order.
- Restore the four toggles to the recorded baseline, restore the two test accounts' permissions, and archive the synthetic
  product/ingredient.
- Check orders, cash and the ledger: only US11-07 may have produced a paid order and a sale movement.

## Automated test mapping

- Project `tests/Pos.E2E.Tests`, filter `FullyQualifiedName~Uno` with `POS_RUN_UNO_E2E=1`; the stock/recipe behaviour is in
  `UnoInventoryAndStockDeductionTests` and the menu/option effect in `UnoProductOptionsAndCombosTests`.
- Core: `tests/Pos.Core.Tests/InventoryTests.cs` and the recipe tests.
- A skipped test is **NOT RUN**; an automated pass does not turn a manual case into `PASS`.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No independent clean-machine dry-run. Alerts depend on recipes being configured; the LAN path preflights stock at checkout
preparation with automated evidence only, and physical Android behaviour is untested.
