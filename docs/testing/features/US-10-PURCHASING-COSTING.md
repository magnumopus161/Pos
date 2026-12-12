# US-10 — Suppliers, purchasing and cost of goods

**Capability:** suppliers, purchase receipts and moving-average cost · **Applies to:** current development build
(`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12

> Manual UAT guide for the current screens. Never use real supplier data. Automated tests do not replace manual
> confirmation of content, layout and operator behaviour.

## How to use this checklist

Fill in the run header, execute the cases in order, and record one status plus evidence per case. A case accepts exactly
one status: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.

| App version/commit | Database/profile | Tester | Date/time |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Scope

Checked on **Quản lý món → Kho** (route `/inventory`):

- create, search, edit, archive and restore a supplier;
- select the supplier on a purchase receipt;
- increase stock and write the matching stock movement;
- moving-average cost calculation;
- validation, permissions, feature toggle, write idempotency and persistence.

Out of scope: supplier payments, accounts payable, purchase invoices and external supplier integrations — none of those
belongs to US-10.

## Prerequisites

1. A dedicated, already backed-up UAT profile/database.
2. One account holding `SettingsManage`.
3. One account **without** `SettingsManage`.
4. Inventory and purchasing enabled in **Cài đặt → Tính năng tùy chọn**.
5. No internet, provider, sandbox or hardware required.
6. If the data below already exists, append the run time (for example `-1430`) to every name in this run.

## Test data

| Item | Value |
|---|---|
| Ingredient group | `UAT-US10` |
| Ingredient | `Sữa UAT-US10` |
| Unit | `ml` |
| Minimum stock | `5` |
| Opening stock | `0` |
| Supplier | `NCC UAT-US10` |
| Phone | `0900000010` |
| E-mail | `uat-us10@example.invalid` |
| Address | `10 Đường UAT` |
| Note | `Dữ liệu kiểm thử US-10` |

If the new ingredient does not start at stock `0`, stop and use another name; continuing with existing stock makes the
cost result wrong.

## Cost formula and reference data

Moving-average cost after a receipt:
`(old stock × old cost + received quantity × receipt unit price) / new stock`

Reference sequence for this guide:

- Receipt 1: `10 ml × 20.000 = 200.000`; stock `10`; cost `20.000`.
- Receipt 2: `5 ml × 26.000 = 130.000`; stock `15`; cost `(200.000 + 130.000) / 15 = 22.000`.
- Zero-price receipt: `1 ml × 0 = 0`; stock `16`; cost `330.000 / 16 = 20.625`.

## Case table

| ID | Group | What is checked | Pass condition | Status | Evidence / issue |
|---|---|---|---|---|---|
| US10-01 | Happy path | Create a supplier, then search by name, phone and e-mail. | Supplier is stored correctly and appears in the purchase-receipt supplier combo box. | RETEST REQUIRED | Manual 2026-09-12 confirmed OK. Automated 2026-09-19 `Purchasing_supplier_and_moving_average_cost` searched by supplier name, updated phone and e-mail prefix before receipt selection. 2026-12-12: the module write/settlement code changed again; the earlier PASS is historical. |
| US10-02 | Happy path | Edit the supplier and refresh. | Record updates, no duplicate created. | RETEST REQUIRED | Manual 2026-09-12 OK; historical after later store changes. |
| US10-03 | Happy path | First stock receipt. | Stock `10`, cost `20.000`, one `+10` movement. | RETEST REQUIRED | Manual 2026-09-12 OK; historical after later store changes. |
| US10-04 | Happy path | Second receipt. | Stock `15`, moving-average cost `22.000`, one `+5` movement. | RETEST REQUIRED | Manual 2026-09-12 OK; historical after later store changes. |
| US10-05 | Invalid/boundary | Missing selection; quantity/unit price empty, text, `0` or negative. | Invalid input is rejected and stock is unchanged. | RETEST REQUIRED | Manual 2026-09-12 OK; historical. |
| US10-06 | Invalid/boundary | One unit at unit price `0`. | Stock `16`, cost `20.625`. | RETEST REQUIRED | Manual 2026-09-20 confirmed the repaired zero-cost receipt. Automated coverage: `Purchasing_supplier_and_moving_average_cost` plus the in-memory and SQLite costing tests. |
| US10-07 | Failure/retry/recovery | Double-click the receive button. | Exactly one movement and one stock increase. | RETEST REQUIRED | Automated 2026-09-12 focused idempotency passed; historical after later store changes. |
| US10-08 | Happy path | Archive and restore the supplier. | History kept; supplier disappears from and returns to the combo box. | RETEST REQUIRED | Automated 2026-09-12 archive/restore passed; historical. |
| US10-09 | Disabled/unavailable | Turn the purchasing module off. | The US-10 card is hidden, no new write is possible, existing data remains. | RETEST REQUIRED | Automated 2026-09-12 `Inventory_optional_cards_follow_feature_toggles_and_dependencies` passed; historical. |
| US10-10 | Permission denial | Open the route with an account lacking the permission. | Route and action are denied, no mutation. | RETEST REQUIRED | Automated 2026-09-12 cashier route-denial test passed for `/inventory`; historical. |
| US10-11 | Restart/offline | Refresh and restart with no network. | Supplier, stock, cost and ledger are restored, never doubled. | RETEST REQUIRED | Automated 2026-09-12 restart/persistence coverage passed; a physical offline toggle was not re-run. |

## Steps per case

**US10-01 — create and find a supplier**
1. Sign in with the `SettingsManage` account.
2. Open **Quản lý món → Kho** and scroll to the **Nhà cung cấp & nhập hàng (US-10)** card.
3. Enter supplier `NCC UAT-US10`, phone `0900000010`, e-mail `uat-us10@example.invalid`, address `10 Đường UAT`, note
   `Dữ liệu kiểm thử US-10`.
4. Press **Thêm NCC** once.
5. Search by `UAT-US10`, then `0900000010`, then `uat-us10@`.
6. Clear the filter and open the **NCC** combo box on the receipt form. Expected: success notice, one record, present in
   the combo box.

**US10-02 — edit** change the phone to `0900000011`, save, refresh the page. Expected: one record with the new phone, no
duplicate, and the new phone still finds it.

**US10-03 / US10-04 — receipts** on the receipt form choose supplier `NCC UAT-US10`, ingredient `Sữa UAT-US10`, then
`10 × 20.000` and receive. Repeat with `5 × 26.000`. Expected: stock/cost exactly as in the case table, one movement per
receipt, and the cost column on the ingredient list showing the new moving average.

**US10-05 — invalid input** submit with no supplier, then with empty, alphabetic, `0` and negative quantity or unit
price. Expected: field-local error, nothing written, stock unchanged.

**US10-06 — zero-price receipt** receive `1 × 0`. Expected: stock `16`, cost `20.625`, movement recorded.

**US10-07 — double submit** double-click **Nhập** / press it twice quickly. Expected: one movement, one stock increase.

**US10-08 — archive/restore** archive the supplier, confirm it disappears from the combo box but keeps its history, then
restore it and confirm it is selectable again.

**US10-09 — module off** disable purchasing in **Cài đặt → Tính năng tùy chọn**, re-enter inventory. Expected: the US-10
card is hidden, no write path exists, previous data is unchanged.

**US10-10 — permission denial** sign in as the account without `SettingsManage`, try the route directly. Expected:
denied navigation and no mutation.

**US10-11 — restart/offline** with data created above, disable the network (or just restart), reopen inventory. Expected:
supplier, stock, cost and movements restored exactly once.

## Cleanup

Archive the UAT supplier and ingredient on the disposable profile, delete the UAT receipts and movements through an
approved correction (never by editing SQLite), and restore the feature toggles.

## Related impact

- Kitchen/recipe screens that consume cost now show the new moving-average value; check one product's gross margin.
- Reports that read stock movements show the new receipts.

## Automated test mapping

- Core: `tests/Pos.Core.Tests/InventoryTests.cs` — movements, moving-average cost, idempotency.
- Real app: `tests/Pos.E2E.Tests/Uno/UnoInventoryAndStockDeductionTests.cs` (inventory, stock deduction, supplier flows).
- Run with `POS_RUN_UNO_E2E=1`; an unset variable skips the suite, and a skipped test is **NOT RUN**, not a pass.
- Automated tests do not replace manual UAT of content, layout and operator behaviour.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Approver: ____ · Issue/limitation: ____ · Signature: ____

## Known limitations

No independent dry-run on a clean machine/profile/database has been recorded. US-10 does not cover supplier payables,
supplier payments, purchase invoices or online supplier integration.
