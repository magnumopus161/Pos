---
id: SPEC-vat-menu-management
companions: []
sources: []
---

> **Canonical contract.** This SPEC and the files in `companions:` are the complete, preservation-validated contract for what to build, test, and validate.

# Configurable VAT and Menu Management

## Why

The shop owner needs direct control over tax settings and the food menu so daily operations can adapt without code changes or developer intervention.

## Capabilities

- **CAP-1**
  - **intent:** An authorized administrative user can configure one global VAT percentage from Settings for all sales in the shop.
  - **success:** Settings accepts and persists a percentage from 0 through 100 inclusive; subsequent order totals and receipts use it and round VAT amounts to the nearest Vietnamese dong.
- **CAP-2**
  - **intent:** The shop owner can manage food and menu items from a dedicated administration page.
  - **success:** Existing items are listed and the owner can create items, edit every existing item field, make items available or unavailable, and archive items while retaining their historical order data; all changes persist across application restarts.

## Constraints

- VAT and menu management are owner-only administrative capabilities and must not be exposed in the cashier sales flow.
- VAT and menu changes must work offline and persist locally.
- VAT uses one global percentage for the entire shop, not per-item or per-category rates.
- VAT values are limited to 0–100% inclusive, and calculated VAT amounts are rounded to the nearest Vietnamese dong.
- Removing a menu item archives it and hides it from active sales without deleting data referenced by historical orders.

## Non-goals

- Inventory quantities, supplier management, recipe costing, and remote multi-branch synchronization are out of scope.

## Success signal

- An owner changes VAT and updates the menu without developer assistance; a later sale uses the new VAT and shows only currently available menu items, including after restarting the application.

## Assumptions

- Menu management exposes every existing product field plus availability state rather than introducing inventory or recipe entities.
