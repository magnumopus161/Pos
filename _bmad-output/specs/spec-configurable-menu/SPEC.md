---
id: SPEC-configurable-menu
companions:
  - stories.md
sources: []
---

> **Canonical contract.** This SPEC and the files in `companions:` are the complete, preservation-validated contract for what to build, test, and validate. Source documents listed in frontmatter are for traceability only.

# Configurable Menu, Product Options, and Combos

## Why

The current sales screen adds a product immediately when its card is selected, and the current catalog stores category as free text. This does not model how configurable drinks are sold. A cashier must first choose a category and product (for example `Trà sữa` → `Trà sữa Phúc Long`), then configure required and optional choices such as size, toppings, sugar level, ice handling, and future choices defined by an administrator. Each configured item also needs its own note. Categories, option groups, option values, and their pricing must be data-driven rather than hard-coded in Razor or C#.

## Sales flow

1. Cashier selects or filters by an administrator-defined category.
2. Cashier selects a product/type within that category.
3. If the product has configuration groups, a product configurator opens instead of adding directly to the cart.
4. The cashier completes required groups and may complete optional groups in administrator-defined order.
5. The cashier may enter a note specific to that configured item.
6. The configurator shows the live unit price and adds the completed configuration to the cart.
7. A product with no assigned option groups may still be added directly, unless the cashier opens it to add a note.

## Capabilities

- **CAP-1 — Managed categories**
  - **intent:** Categories are first-class catalog records managed by administrators, not arbitrary strings entered on each product.
  - **success:** An administrator can create, rename, activate/deactivate, and archive a category. Categories have no administrator-defined display order and are automatically sorted alphabetically by display name wherever they appear. Product create/edit uses a shadcn combobox populated from active categories and cannot save an unknown free-text category.

- **CAP-2 — Product-to-category assignment**
  - **intent:** Every sellable product belongs to one configured category and appears under that category on the sales screen.
  - **success:** Saving a product requires a valid active category ID. Renaming a category updates its display everywhere without rewriting product records. Archived categories cannot be selected for new products, while existing historical data remains readable.

- **CAP-3 — Generic option groups**
  - **intent:** Administrators can configure reusable option groups without code changes. `Kích cỡ`, `Topping`, `Mức đường`, and `Cách để đá` are examples of the same generic model, not hard-coded fields.
  - **success:** An administrator can create a group, set its label, selection mode, display order, and active state. `Single` has fixed cardinality of one; `Multiple` exposes the minimum used when an assignment is required and the maximum allowed. Whether the group is required is configured only when assigning it to a product. Adding a new group such as `Nhiệt độ` requires no Razor/C# enum or schema change.

- **CAP-4 — Option values and price adjustments**
  - **intent:** Each option group contains administrator-managed values with optional price adjustments.
  - **success:** Values such as `Size M`, `Size L +9.000 ₫`, `Trân châu +10.000 ₫`, `50% đường`, or `Đá riêng` can be created, reordered, activated/deactivated, and archived. The configurator and total update from persisted data.

- **CAP-5 — Single- and multi-select rules**
  - **intent:** A group can allow at most one choice or multiple choices without exposing redundant cardinality controls.
  - **success:** For `Single`, cardinality is fixed to `min = 1, max = 1` internally and no cardinality or required control appears in the group editor. For `Multiple`, administrators configure the minimum used by required product assignments and the maximum count. A product-group assignment is the sole source of required/optional state: optional permits zero selections, while required enforces the group's minimum (at least one). The cashier cannot add the item until every assigned group's effective constraints are satisfied.

- **CAP-6 — Assign option groups to products**
  - **intent:** Administrators choose which reusable groups apply to each product and their order for that product.
  - **success:** One milk tea may require size, sugar, ice, and toppings while another product may only require size. Editing assignments does not alter unrelated products.

- **CAP-7 — Product configurator**
  - **intent:** Selecting a configurable product opens a shadcn dialog/sheet presenting its image, base price, generic option groups, per-item note, validation, quantity, and calculated unit/line total.
  - **success:** Controls render solely from stored category/product/group/value data. Required groups are clearly marked; invalid selections prevent submission and identify the unresolved group. Cancel adds nothing.

- **CAP-8 — Per-item notes**
  - **intent:** Every configured cart line can carry a free-form preparation note, for example `không dùng sữa đặc`.
  - **success:** The note is entered before adding or by editing the cart line, is visible in the cart, checkout, receipt preview, persisted order, and transaction detail, and is not copied to unrelated lines.

- **CAP-9 — Configured cart identity**
  - **intent:** Cart lines are distinguished by product, selected option values, and normalized note—not only by product ID.
  - **success:** Two identical configurations increment one cart line. Different size, toppings, sugar, ice choice, or note produce separate lines. Editing a line revalidates and recalculates it.

- **CAP-10 — Price calculation**
  - **intent:** A configured unit price equals product base price plus all selected option adjustments. Line total equals configured unit price multiplied by quantity.
  - **success:** Prices update immediately in the configurator and cart using decimal/integer-safe VND calculations. Checkout subtotal, VAT, total, tendered amount, and change use configured line totals.

- **CAP-11 — Availability and archival behavior**
  - **intent:** Administrators can temporarily disable or archive categories, products, groups, and values without damaging historical orders.
  - **success:** Inactive values cannot be selected for a new line. A cart line containing a value disabled after selection is revalidated before checkout. Historical orders continue to display the original configuration and prices.

- **CAP-12 — Immutable order snapshots**
  - **intent:** Completed orders store display and pricing snapshots for the product and every selected option.
  - **success:** Renaming, repricing, disabling, or archiving catalog records never changes old receipts, history, tax totals, or reports.

- **CAP-13 — Search and category navigation**
  - **intent:** The sales menu is generated from configured categories and products while retaining fast search for cashiers.
  - **success:** Category tabs/chips are sorted alphabetically by category display name, omit inactive categories, and search matches product names. Search results still open the same configurator and do not bypass required selections.

- **CAP-14 — Catalog authorization**
  - **intent:** Only an account with `Catalog.Manage` can mutate categories, products, option groups, values, assignments, or combos.
  - **success:** Cashiers can read sellable configuration during a sale but cannot see management routes or invoke catalog mutations directly.

- **CAP-15 — Product combos**
  - **intent:** Administrators can define products sold as a combo containing multiple configurable selections. Combo delivery is isolated as its own user story because it adds bundle composition, selection, and pricing behavior beyond a single product configurator.
  - **success:** Acceptance is defined independently in `US-7` of `stories.md`; combo implementation does not block delivery of category and single-product configuration stories.

## Generic option model

An option group is data, not application logic:

- Stable ID and administrator-facing/display name.
- Selection mode: `Single` or `Multiple`.
- `Single` exposes no required/optional or cardinality setting in the group editor. The domain stores its intrinsic cardinality as `min = 1, max = 1`.
- `Multiple` exposes the minimum selection count used when required and the maximum selection count.
- Required/optional state belongs exclusively to each product-group assignment. An optional assignment has an effective minimum of `0`; a required assignment has an effective minimum of at least `1`.
- Display order and active/archived state.
- A list of stable option values, each with label, signed price adjustment, display order, and active/archived state.
- Optional reusable assignment to one or more products.

The domain must not contain special branches such as `if group == Sugar`, dedicated `SugarLevel`/`IceMode` enums, or fixed size/topping columns. Validation uses group constraints only.

## Combo contract

A combo is a sellable catalog item composed of administrator-defined slots. Each slot defines a label, eligible category/products, required quantity, and whether the selected product may run its normal option configurator. The administrator can configure combo base/fixed pricing and any allowed component/option surcharges. A completed order snapshots the combo name, selected component products, their options/notes, and final charged price. Detailed behavior is delivered as separate story `US-7`.

## Data contract

- Replace category text as the source of truth with a category entity and stable category ID on products.
- Category ordering is derived from display name and is not administrator-managed data. Category create/edit contracts and UI do not expose a sort-order field; any legacy category sort-order value is ignored and may be removed by migration.
- Alphabetical category ordering uses a case-insensitive Vietnamese (`vi-VN`) comparison of the trimmed display name, with stable ID as the deterministic tie-breaker.
- Persist option groups, option values, product-group assignments, and assignment ordering/constraints needed by the domain.
- Cart lines retain selected stable IDs plus current labels and price adjustments needed for display and validation.
- Persisted order items contain snapshots: product name, base price, selected group/value labels, each price adjustment, configured unit price, quantity, and per-item note.
- Combo entities and slot/component definitions remain separate from ordinary product-option assignments, while reusing the same configurable-product snapshot model.
- Existing products are migrated by creating one category record for each distinct normalized legacy category string and assigning the resulting ID.
- Existing orders require no destructive migration and remain valid snapshots.

## Constraints

- Preserve the offline MAUI Blazor and local SQLite architecture.
- Reuse asynchronous store patterns and place pricing/selection validation in `Pos.Core`, not only Razor code.
- Use `Unpoly.Blazor.Shadcn` components. Category selection uses the library combobox rather than native input/select. Product configuration uses library dialog/sheet, field, choice, textarea, badge, and validation components where available.
- Do not hard-code size, topping, sugar, ice, or future option labels/values in application code.
- Use VND-safe decimal or integer arithmetic; never binary floating point for prices.
- Administrative edits must fail validation when they would create impossible rules, including a multiple-select maximum below its required minimum or a required assignment with too few active values. A single-select group is always normalized to `1..1`; optionality is applied by its product assignment and administrators cannot enter cardinality values for this mode.
- UI must remain practical for touch operation at the till and keyboard-operable.
- All user-facing copy is Vietnamese.

## Non-goals

- Ingredient inventory deduction or recipe/BOM management.
- Stock forecasting, supplier purchasing, or automatic topping depletion.
- Kitchen display routing or printer routing per option.
- Time-based pricing, promotions, coupons, loyalty, or customer-specific pricing.
- Arbitrary formulas or conditional option dependencies in the first version (for example, showing one topping only when another value is selected).
- Importing category/options from an external service.

## Validation scenarios

1. Admin creates categories in any sequence; management lists, product comboboxes, combo category selectors, and sales navigation display them alphabetically by category name without a sort-order field or reorder action.
2. Renaming a category automatically moves it to its new alphabetical position everywhere while products retain the same category ID.
3. Product editing selects category `Trà sữa` from a combobox and does not accept arbitrary category text.
4. Admin creates reusable groups for size, topping, sugar, and ice handling without code changes.
5. Admin configures size and sugar as `Single`; the group UI contains no redundant required/minimum/maximum controls and persists intrinsic cardinality `min = 1, max = 1`. When assigning those groups to a product, the admin marks the assignments required or optional. For toppings, the admin configures the minimum used when required and the maximum allowed.
6. Cashier selects the category, selects a milk tea, and receives its data-driven configurator instead of an immediate cart addition.
7. Add is blocked until all required generic groups satisfy their configured constraints.
8. Selecting Size L and two toppings recalculates the displayed unit and line totals correctly.
9. `Đá riêng` behaves like any other configured value; no ice-specific application branch exists.
10. A preparation note appears on only that configured cart line and survives checkout, persistence, history, and receipt generation.
11. Identical configurations merge quantities; differing configurations or notes stay as separate lines.
12. Disabling an option removes it from future selection but does not rewrite completed orders.
13. Renaming or repricing a product/value leaves historical receipt totals and labels unchanged.
14. A cashier cannot invoke catalog mutation operations.
15. Legacy product category strings migrate into reusable category records without losing products.
16. Combo implementation is planned and accepted separately through `US-7`.

## Success signal

A cashier navigates administrator-defined categories, selects a product, completes only the option groups assigned to it, adds a per-item note, and sees accurate option-adjusted totals through cart, checkout, receipt, and history. Administrators manage categories through records and combobox assignment and can add entirely new choice types without code changes. Historical sales remain immutable. Combo products are represented by a separate, independently deliverable user story.
