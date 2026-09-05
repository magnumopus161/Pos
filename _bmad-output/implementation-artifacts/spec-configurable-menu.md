---
title: 'Configurable menu, product options, and combos'
type: 'feature'
created: '2026-09-05'
status: 'done'
review_loop_iteration: 1
context:
  - '_bmad-output/specs/spec-configurable-menu/SPEC.md'
  - '_bmad-output/specs/spec-configurable-menu/stories.md'
---

## Intent

Implement the configurable menu contract: reusable categories, generic option groups/values, product option assignments, touch-friendly product configurator, per-line notes, immutable configured order snapshots, and configurable combo products.

## Implementation Evidence

- `src/Pos.Core/Catalog.cs` defines reusable `Category`, `MenuOptionGroup`, `MenuOptionValue`, `ProductOptionAssignment`, `ComboSlot`, `ComboProduct`, and catalog administration validation.
- `src/Pos.Data/SqliteCatalogStore.cs` persists option groups/values, product assignments, combos, combo slots, and catalog state.
- `src/Pos.Core/Cart.cs` supports configured product lines, option-driven unit prices, per-line notes, combo components, quantity merging by normalized configuration, catalog validation, and payment snapshot keys.
- `src/Pos.Core/Order.cs` snapshots selected options, combo components, notes, product IDs, base prices, configured unit prices, VAT and totals into immutable paid orders.
- `src/Pos.App/Components/Pages/MenuManagement.razor` provides compact Shadcn admin flows for categories, option groups, product assignments and combo setup.
- `src/Pos.App/Components/Pages/OrderScreen.razor` provides sales-time product configuration and combo selection flows with Vietnamese validation.
- `tests/Pos.App.Tests/RedesignedSurfacesTests.cs` covers option-group cardinality UI, assignment, product configurator, combo configurator, configured summaries and notes.
- `tests/Pos.Core.Tests/ConfigurableCartTests.cs`, `tests/Pos.Core.Tests/CatalogCategoryTests.cs`, and SQLite/catalog tests cover core validation and persistence behavior.

## Covered SPEC Stories

- **US-1 — Manage reusable categories:** implemented through category model/admin/store sorting, activate/deactivate/archive, and product category assignment by stable ID.
- **US-2 — Manage generic option groups and values:** implemented with single/multiple modes, cardinality normalization, reusable values, price adjustments, availability and archive semantics.
- **US-3 — Assign options to products:** implemented with per-product assignment store/admin UI, required/optional assignment rules, ordering and authorization through catalog management.
- **US-4 — Configure a product before adding it:** implemented in sales screen configurator; required constraints, selected option pricing and cancel/confirm behavior are represented.
- **US-5 — Add and edit a note per configured item:** implemented via cart line notes, merge identity and order/receipt/history snapshot propagation.
- **US-6 — Preserve configured sales as immutable snapshots:** implemented in `OrderItemOption` and `OrderItemComboComponent` snapshots and cart/order total calculation.
- **US-7 — Configure and sell combo products:** implemented with combo slots, eligible products/categories, surcharge controls, sales-time slot completion and combo line snapshots.

## Verification

**Commands run:**

- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore --logger "console;verbosity=minimal"` — passed: 109/109, with NU1900 vulnerability-feed timeout warnings only.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore --logger "console;verbosity=minimal"` — attempted, but normal output path was locked by running `Pos.App (20796)` during copy to app bin output.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore --no-build --logger "console;verbosity=minimal" -p:BaseOutputPath=bin/test-output/ -p:BaseIntermediateOutputPath=obj/test-output/` — completed with exit code 0 in isolated output mode.

## Residual Notes

- Ingredient inventory deduction, supplier purchasing, automatic topping depletion and forecasting remain non-goals of the configurable menu spec.
- Further payment/discount/report features must continue using the immutable configured order snapshots instead of current catalog prices.
