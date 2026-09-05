---
title: 'Configurable VAT and menu management'
type: 'feature'
created: '2026-09-04'
status: 'done'
review_loop_iteration: 1
context:
  - '_bmad-output/specs/spec-vat-menu-management/SPEC.md'
---

<frozen-after-approval reason="human-owned intent - do not modify unless human renegotiates">

## Intent

**Problem:** VAT is hardcoded at 8% and products are hardcoded in the sales page, so an owner cannot adapt tax or menu data without changing code.

**Approach:** Persist one global VAT percentage and the product catalog in the existing local SQLite database. Expose VAT in Settings and products in a dedicated management page, while sales only load active, non-archived products and completed orders retain their original item and tax snapshots.

## Boundaries & Constraints

**Always:** Accept VAT from 0 through 100 inclusive, round tax to the nearest VND away from zero, work offline, preserve historical order display, use existing Lumeo and brand-token UI patterns.

**Ask First:** Any new authentication model, destructive deletion, inventory fields, or remote synchronization.

**Never:** Permanently delete products, recalculate historical orders, expose management controls inside the cashier sales flow, or edit generated `wwwroot/app.css`.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|---------------|----------------------------|----------------|
| VAT save | 0-100 percent | Persist globally; new cart totals and receipts use it | Reject outside range and keep prior value |
| Product archive | Product referenced by old orders | Hide from sales; retain product row and order snapshot | No destructive delete |
| Product availability | Active but unavailable product | Keep in management; omit from sales | N/A |
| First run | Empty catalog database | Seed the existing built-in menu once | N/A |

</frozen-after-approval>

## Code Map

- `src/Pos.Core/Vat.cs` -- parameterized tax calculation and validation.
- `src/Pos.Core/Cart.cs` -- product contract and mutable global rate for the current cart.
- `src/Pos.Core/Order.cs` -- immutable completed-order VAT snapshot and store contracts.
- `src/Pos.Core/Receipt.cs` -- print the order's captured VAT rate.
- `src/Pos.Data/SqliteOrderStore.cs` -- persist the VAT snapshot with existing orders.
- `src/Pos.Data/SqliteCatalogStore.cs` -- local settings and product repositories with first-run seed.
- `src/Pos.App/Components/Pages/Settings.razor` -- edit global VAT.
- `src/Pos.App/Components/Pages/MenuManagement.razor` -- create/edit/availability/archive management UI.
- `src/Pos.App/Components/Pages/OrderScreen.razor` -- load sellable products and current VAT.
- `src/Pos.App/Components/Pages/Checkout.razor` -- display current rate; order creation snapshots it.
- `src/Pos.App/Components/Layout/NavMenu.razor` -- owner menu-management navigation.
- `src/Pos.App/MauiProgram.cs` -- repository registrations sharing `pos.db3`.
- `tests/Pos.Core.Tests` -- VAT, order receipt, settings, and catalog persistence regressions.

## Tasks & Acceptance

**Execution:**
- [x] Add failing VAT and catalog persistence tests.
- [x] Implement parameterized VAT and completed-order VAT snapshots.
- [x] Implement SQLite settings and product stores with archival semantics.
- [x] Connect DI, Settings, sales catalog, checkout, receipt, navigation, and management page.
- [x] Run targeted tests, full build, diagnostics, and UI checks.

**Acceptance Criteria:**
- Given an authorized user saves a valid VAT percentage, when a new sale is created, then totals and the receipt use that persisted rate after restart.
- Given a product is unavailable or archived, when the cashier opens the sales page, then it is absent while remaining visible for owner management and historical orders.
- Given a fresh database, when the catalog loads, then the existing built-in products appear exactly once.

## Verification

**Commands:**
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj` -- expected: all tests pass.
- `dotnet build src/Pos.App/Pos.App.csproj -f net10.0-windows10.0.19041.0` -- expected: exit code 0.

**Manual checks:**
- Change VAT in Settings, create a sale, and verify totals and receipt rate.
- Create/edit/unavailable/archive a product and verify sales/management visibility.

## Review Result

**Decision:** Approved / Done.

**Reviewed evidence:**
- Core VAT validation and rounding implemented in `src/Pos.Core/Vat.cs`.
- Cart/order surfaces snapshot and display configured VAT via `Cart.SetVatRate`, order creation, receipt rendering, checkout, and order screen.
- SQLite settings/catalog persistence implemented in `src/Pos.Data/SqliteCatalogStore.cs`, including non-destructive archive semantics and one-time seed behavior.
- Owner/admin menu management is isolated in `src/Pos.App/Components/Pages/MenuManagement.razor` and guarded by `PosPermission.CatalogManage`.
- Settings VAT editing is wired through `ISettingsStore`.

**Verification run:**
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore --logger "console;verbosity=minimal"` — passed: 109/109.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore --logger "console;verbosity=minimal"` — passed: 33/33.
- `dotnet build src/Pos.App/Pos.App.csproj -f net10.0-windows10.0.19041.0 --no-restore` — passed with NU1900 vulnerability-feed timeout warnings only.

## Dev Agent Record

### Implementation Plan

- Preserve VAT and catalog rules in `Pos.Core`, with SQLite repositories providing offline persistence.
- Keep completed orders immutable by snapshotting the VAT rate and product details at order creation.
- Wire the application surfaces to repository interfaces and cover menu-management interactions with bUnit.
- Use identical compact control dimensions for both product-dialog footer actions.

### Debug Log

- Confirmed persistence coverage for VAT restart behavior, one-time seed behavior, product availability, and archival semantics.
- Added a red test proving the product dialog footer actions lacked an explicit shared height.
- Applied the same explicit 2rem compact height to both actions and reran focused and full tests.
- Used an isolated app output path because the running MAUI application held the normal output binaries open.

### Completion Notes

- Configurable VAT, immutable order VAT snapshots, offline settings/catalog stores, first-run seeding, and non-destructive product archival are implemented.
- Settings, checkout, receipt, sales catalog, navigation, and menu management use the persisted configuration.
- The add/edit product dialog supports compact image upload controls and equal-height 2rem Cancel/Add-or-Save actions.
- Validation passed: isolated Windows app build with 0 warnings and 0 errors, 57 core/data tests, and 10 bUnit component tests.

## File List

- `Pos.slnx`
- `src/Pos.Core/Cart.cs`
- `src/Pos.Core/Catalog.cs`
- `src/Pos.Core/Order.cs`
- `src/Pos.Core/Receipt.cs`
- `src/Pos.Core/Vat.cs`
- `src/Pos.Data/SqliteCatalogStore.cs`
- `src/Pos.Data/SqliteOrderStore.cs`
- `src/Pos.App/Components/Layout/NavMenu.razor`
- `src/Pos.App/Components/Pages/Checkout.razor`
- `src/Pos.App/Components/Pages/MenuManagement.razor`
- `src/Pos.App/Components/Pages/OrderScreen.razor`
- `src/Pos.App/Components/Pages/Settings.razor`
- `src/Pos.App/MauiProgram.cs`
- `tests/Pos.Core.Tests/ReceiptTests.cs`
- `tests/Pos.Core.Tests/SqliteProductStoreTests.cs`
- `tests/Pos.Core.Tests/VatSettingsTests.cs`
- `tests/Pos.App.Tests/Pos.App.Tests.csproj`
- `tests/Pos.App.Tests/RedesignedSurfacesTests.cs`
- `_bmad-output/implementation-artifacts/spec-vat-menu-management.md`

## Change Log

- 2026-09-05: Implemented configurable VAT and offline menu catalog persistence with immutable order snapshots.
- 2026-09-05: Connected application management and sales surfaces and added component regression coverage.
- 2026-09-05: Matched compact product-dialog action heights and advanced the completed story to review.
- 2026-09-05: Reviewed VAT/menu acceptance evidence and advanced status to done.
