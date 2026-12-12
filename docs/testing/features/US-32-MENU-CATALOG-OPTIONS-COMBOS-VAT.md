# US-32 — Menu, catalogue, VAT, options and combos

**Capability:** US-32 catalogue authoring · **Routes:** **Quản lý món** (`/menu`), sales screen, `/history` · **Applies to:**
current development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12

> Everything the till can sell is authored here: categories, products, options, combos and the VAT rate. A mistake in this guide
> shows up as a wrong price or a missing item at checkout.

## How to use this checklist

1. Sign in with an account holding `Catalog.Manage` (see [`../TEST-ACCOUNTS.md`](../TEST-ACCOUNTS.md)).
2. Open a shift when the case checks the sales screen.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.

| App version/commit | Database/profile | Tester | Date/time |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Scope

Category create/edit/archive, product create/edit/archive/availability, product photos, option groups and values, product-option
assignment (single and bulk), combos with component quantities, and the shop VAT rate with its pricing mode.

## Prerequisites

- A UAT database with at least one category and one product; a small synthetic image for the photo case.
- Names that include Vietnamese diacritics and a deliberately long product name.

## Test data

| Item | Value |
|---|---|
| Category | `UAT Menu` |
| Product | `UAT Trà sữa`, long Vietnamese name variant |
| Option groups | `Size`, `Đường`, `Topping` |
| Combo | `UAT Combo` with two components |
| VAT rates | `0`, `8`, `10`, `100` percent |
| Prices | integer VND only |

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US32-01 | Happy path | Create category → product with photo and options → combo → set VAT; then sell the product and the combo, and read the receipt and history. | Each record saves once, the product appears on the sales screen with its options, the combo deducts per component, and the receipt shows price, discount, service charge and VAT lines separately. | RETEST REQUIRED | — |
| US32-02 | Invalid/boundary | Try empty names, a duplicate name (including one matching an archived record), a negative or fractional price, a VAT rate above 100, an option group with no values, a combo with zero quantity, and an oversized image. | Field-local errors, nothing saved, no orphan assignment; archived-name collisions must be resolved by restore or permanent delete, not by renaming around the check. | RETEST REQUIRED | — |
| US32-03 | Disabled/unavailable | Disable a dependent module (for example inventory/recipes) and reopen the catalogue. | Dependent cards disappear, catalogue editing still works, existing data is untouched. | RETEST REQUIRED | — |
| US32-04 | Permission denial | Sign in without `Catalog.Manage`; check navigation, `/menu` directly and a save action. | Route denied, no save, no audit row. | RETEST REQUIRED | — |
| US32-05 | Restart/offline | After creating the records, close the app, reopen with no network. | Categories, products, options, combos, photos and the VAT policy restored; nothing lost or duplicated. | RETEST REQUIRED | — |
| US32-06 | Failure/retry/recovery | Double-click save, retry after a conflict, archive then restore, and archive an option group that is assigned to products. | One record per attempt; a conflict can be corrected and retried; archiving a group removes its assignment but leaves paid-order snapshots intact. | RETEST REQUIRED | — |
| US32-07 | Bulk option assignment | Use **Áp tùy chọn hàng loạt** → **Thêm**/**Gỡ** for several products (including a whole category), then verify each product's option badge. | Assignment applies exactly to the chosen products and is reversible; the badge reflects reality. | RETEST REQUIRED | — |
| US32-08 | VAT policy | Change the rate and the pricing mode, confirm **Xác nhận đổi cách tính**, restart, then sell one item. | Rate and mode persist; an inclusive price of `25.000 ₫` at 10% yields `2.273 ₫` tax inside the total; at 0% the VAT line is hidden. | RETEST REQUIRED | Automated end to end; the wording of the confirmation panel still needs a human look. |

## Related impact

- Prices flow into price books, promotions and receipts; a catalogue edit never rewrites a paid order.
- Option groups drive the configurator and cup labels; combos drive stock deduction per component.
- The VAT rate feeds every new quote; an invalid stored row fails closed (new quotes refused) rather than guessing.

## Cleanup

Archive the UAT category, products, options and combos; restore the VAT rate and mode to the shop baseline; remove the synthetic
image; never delete paid-order snapshots.

## Automated test mapping

- Real app: `UnoProductOptionsAndCombosTests` (options, combos, configurator), `UnoVatPolicyAndCheckoutEdgeTests` (VAT rate/mode
  and restart), `UnoInventoryAndStockDeductionTests` (combo component deduction). Run with `POS_RUN_UNO_E2E=1`; a skipped test is
  **NOT RUN**.
- Core: catalogue, option and combo contracts plus VAT policy tests in `tests/Pos.Core.Tests`.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No independent clean-machine dry-run. Cross-unit recipe conversion is unsupported, and item-scoped promotions have no UI in this
build.
