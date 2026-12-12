# US-09 — Recipes and automatic stock deduction

**Capability:** US-09 recipes and stock deduction · **Applies to:** current development build (`src/Pos.Uno`) ·
**Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12 (not yet verified by an independent tester)

> This guide states which screen to open, what to press, what to type and where to read the result. An automated pass
> proves only the slice named in the Evidence column.

## How to use this checklist

1. Use a dedicated UAT database/profile and no real shop data.
2. Run from `US09-01` onwards; sale cases reuse the data created earlier.
3. Before every case that moves stock, record current stock and the ledger row count for both UAT ingredients.
4. On a failure, stop that case, capture redacted evidence and file the issue. Never edit data to make a case pass.

| App version/commit | Database/profile | Tester | Date/time |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Scope

- **Happy path:** create product/option/ingredients, save product and option recipes, pay an order and see stock deducted
  exactly per recipe.
- **Invalid/boundary:** missing target/ingredient, quantity empty/text/zero/negative, duplicate ingredient in one recipe.
- **Disabled/unavailable:** US-09 off hides the recipe card; US-09 does not work while US-08 is off.
- **Permission denial:** an account without inventory rights cannot open or edit recipes; an account without sales rights
  cannot create a sale movement.
- **Restart/offline:** recipes, stock and ledger are local SQLite and stay correct after restart with no network.
- **Failure/retry/recovery:** double-clicking or retrying payment never duplicates a paid order or a sale movement.
- **Edge cases (M3):** a combo uses each component's product/variant recipe; an inactive ingredient blocks the whole
  movement set; reports distinguish a documented zero cost (a receipt exists) from stock with no cost basis yet.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md).
- An administrator account with `SettingsManage` and `SalesAccess`, plus one account missing those rights for the denial
  case. Open a shift if the sales screen requires one.
- **Cài đặt → Tính năng tùy chọn**: enable US-08 and US-09; leave US-11 and "allow selling below stock" off unless a case
  asks for them. With US-08+US-09 on, **Thêm vào giỏ** must already check stock.
- Record a baseline before starting: ingredient count, ledger row count, current stock of the UAT ingredients, paid order
  count.

## Screen flow

- **Settings:** product card **Tính năng tùy chọn** — checkboxes **Bật kho nguyên liệu (US-8)**, **Bật công thức trừ kho
  (US-9)**, **Bật cảnh báo hết món (US-11)**, "block selling below stock"; then **Lưu tính năng**.
- **Inventory/recipes:** **Quản lý món → Kho** → card **Nguyên liệu (US-8)** for ingredients and stock documents, card
  **Công thức món (US-9)** for recipes.
- **Menu:** **Quản lý món** → create `Cà phê sữa UAT-US09`, option group `Size UAT-US09` with option `Lớn UAT-US09`,
  attach the option group to the product.
- **Sale:** sales screen → pick product and option → **Thêm vào giỏ** → **Hoàn tất** → tender → **Xác nhận thanh toán**.
- **Verify after the sale:** back to **Kho**; read the ingredient stock card and filter **Sổ biến động** by
  ingredient/reason/type **Bán**. `/history` shows the order.

## Test data

| Item | Value |
|---|---|
| Product | `Cà phê sữa UAT-US09` |
| Product price | `50000` (any UAT price, but record it) |
| Option group | `Size UAT-US09` |
| Option | `Lớn UAT-US09` |
| Ingredient 1 | `Sữa đặc UAT-US09`, unit `ml`, minimum stock `100` |
| Ingredient 2 | `Cà phê bột UAT-US09`, unit `g`, minimum stock `50` |
| Opening stock | condensed milk `1000 ml`; ground coffee `500 g` |
| Product recipe | condensed milk `30 ml`; ground coffee `15 g` |
| Large-size recipe | condensed milk `40 ml`; ground coffee `15 g` — this is the **final total** for size L, not an addition to the default recipe |
| Standard order | `2 × Cà phê sữa UAT-US09`, each with option `Lớn UAT-US09` |

### Expected result for the standard order

- Size L replaces the default recipe: condensed milk `40 × 2 = 80 ml` → stock `1000 - 80 = 920 ml`.
- Ground coffee `15 × 2 = 30 g` → stock `500 - 30 = 470 g`.
- One ledger movement per ingredient with type/reason **Bán**. Creating, editing or deleting a recipe must never create a
  movement.

## Cases

| ID | Purpose | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US09-01 | US-09 depends on US-08 | Disable US-08, try to keep US-09 enabled, save, reopen settings. | Saving is refused or US-09 is forced off; no recipe card appears. | RETEST REQUIRED | Historical automated coverage only. |
| US09-02 | US-09 off hides recipes | Enable US-08, disable US-09, save, open **Kho**. | No **Công thức món (US-9)** card; existing recipes are preserved but not editable. | RETEST REQUIRED | — |
| US09-03 | Prepare base data | Create the product, option group, option, both ingredients and opening stock. | All records saved; stock `1000 ml` / `500 g`; no ledger movement from recipe edits. | RETEST REQUIRED | — |
| US09-04 | Default product recipe | Card **Công thức món (US-9)** → target **Món mặc định** → product → add both ingredients `30` / `15` → save. | Recipe listed with two lines; totals per unit as entered. | RETEST REQUIRED | — |
| US09-05 | Variant recipe | Target **Biến thể của món** → product + `Lớn UAT-US09` → lines `40` / `15` → save. | Variant recipe stored separately from the default one. | RETEST REQUIRED | — |
| US09-06 | Recipe validation | Try: no product/size, no ingredient, empty quantity, `abc`, `0`, negative, and the same ingredient twice. | Field-local error per attempt; nothing saved. | RETEST REQUIRED | — |
| US09-07 | Edit and revert a recipe | Change condensed milk `30` → `35`, save, then back to `30`. | Both saves persist; no stock movement either time. | RETEST REQUIRED | — |
| US09-08 | Search, filter, paging | Create at least 11 synthetic recipes; search `Cà phê sữa`; filter by target type; page forward/back. | Correct subset per filter; paging keeps the filter. | RETEST REQUIRED | — |
| US09-09 | Delete a recipe | Select an unused synthetic recipe, press delete, cancel the dialog, then confirm. | Cancel keeps it; confirm removes it with a success notice and no stock effect. | RETEST REQUIRED | — |
| US09-10 | Automatic deduction on payment | Record stock/ledger, sell `2 ×` the product with size L, pay cash. | `920 ml` and `470 g`; one **Bán** movement per ingredient. | RETEST REQUIRED | `UnoInventoryAndStockDeductionTests` covers deduction paths. |
| US09-11 | Inactive ingredient blocks the set | Mark one ingredient archived/inactive, then sell the product. | Sale refused with a clear message; no partial movement. | RETEST REQUIRED | — |
| US09-12 | Combo components | Sell a combo whose components have recipes. | Each component deducts per its own product/variant recipe, once. | RETEST REQUIRED | — |
| US09-13 | Restart/offline | Restart with no network, reopen **Kho** and `/history`. | Recipes, stock and ledger unchanged; no duplicated movement. | RETEST REQUIRED | — |
| US09-14 | Double submit | Double-click **Xác nhận thanh toán**. | One paid order and one movement set. | RETEST REQUIRED | — |

## Related impact

- Stock alerts (US-11) react to the new stock levels; low/out thresholds should fire only after a deduction, never from a
  recipe edit.
- Reports that read stock movements must show one **Bán** row per ingredient per paid order, and the gross margin of the
  product must use the current moving-average cost.
- Archiving an ingredient or recipe stops future deductions but leaves history intact.

## Cleanup

Archive the synthetic product, option group and ingredients on the disposable profile; delete the synthetic recipes;
restore the feature toggles; leave the ledger untouched; close the test shift.

## Automated test mapping

- Real app: `tests/Pos.E2E.Tests/Uno/UnoInventoryAndStockDeductionTests.cs` (ingredient creation, recipe deduction, stock
  blocking) together with `UnoProductOptionsAndCombosTests` for combo/variant recipes. Run with `POS_RUN_UNO_E2E=1`; a
  skipped test is **NOT RUN**.
- Core: `tests/Pos.Core.Tests/RecipeTests.cs` — recipe resolution, variant precedence, inactive-ingredient blocking and
  idempotency.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No independent clean-machine dry-run has been recorded. Cross-unit conversion is **not** supported: recipe quantities must
use the ingredient's own unit. The LAN path preflights stock at checkout preparation and records the movement atomically at
settlement, and that path is automated-only.
