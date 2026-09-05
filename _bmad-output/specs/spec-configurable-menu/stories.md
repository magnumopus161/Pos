# User Stories — Configurable Menu

## US-1 — Manage reusable categories

**As an administrator,** I want to manage reusable categories and select one from a combobox when editing a product, **so that** the menu stays consistent and does not accumulate spelling variants from free text.

### Acceptance criteria

- Category management supports create, rename, activate/deactivate, and archive.
- Category create/edit has no sort-order field, and category management has no manual reorder actions.
- Categories are sorted by trimmed display name using case-insensitive Vietnamese (`vi-VN`) alphabetical comparison in management lists, product comboboxes, combo category selectors, and sales navigation.
- Renaming a category automatically changes its alphabetical position without changing its stable ID or product assignments.
- Product create/edit requires one active category selected by stable ID.
- Product form does not accept a new arbitrary category string.
- Existing category strings migrate into normalized category records without product loss; legacy category sort-order data is not authoritative.

## US-2 — Manage generic option groups and values

**As an administrator,** I want to define reusable choice groups and their values, **so that** size, toppings, sugar, ice handling, and future choices can be configured without code changes.

### Acceptance criteria

- A group supports label, single/multiple mode, order, and availability.
- For `Single`, the group form shows no required, minimum, or maximum controls and normalizes intrinsic cardinality to `min = 1, max = 1`.
- For `Multiple`, the group form shows the minimum used when a product assignment is required and the maximum allowed.
- Changing a group from `Multiple` to `Single` discards its editable cardinality and normalizes it to `min = 1, max = 1`.
- Required/optional state is not stored on the reusable group.
- A value supports label, signed price adjustment, order, and availability.
- Invalid selection rules cannot be saved.
- No size, topping, sugar, or ice-specific field/enum is required by the domain.

## US-3 — Assign options to products

**As an administrator,** I want to assign and order reusable option groups per product, **so that** each menu item asks only for relevant choices.

### Acceptance criteria

- Product management lists available groups and current assignments.
- Assignments can be added, removed, and reordered without affecting other products.
- Each assignment is explicitly required or optional; this assignment setting is the sole source of required/optional behavior.
- Optional assignments allow zero selections. Required assignments enforce one selection for `Single` or the configured required minimum for `Multiple`.
- A required assignment cannot become impossible due to insufficient active values.
- Only accounts with `Catalog.Manage` may modify assignments.

## US-4 — Configure a product before adding it

**As a cashier,** I want to configure a selected product before adding it to the cart, **so that** the customer's exact size, toppings, sugar, ice handling, and other choices are captured.

### Acceptance criteria

- Selecting a configurable product opens a touch-friendly shadcn configurator.
- Groups and values render from persisted data in configured order.
- Required single-select and minimum/maximum multi-select constraints are enforced and explained in Vietnamese.
- The displayed price updates from base price plus selected adjustments.
- Cancel adds nothing; confirm adds the validated configuration.

## US-5 — Add and edit a note per configured item

**As a cashier,** I want to attach a preparation note to each configured item, **so that** requests such as `không dùng sữa đặc` reach fulfillment and appear on the receipt.

### Acceptance criteria

- A note can be entered during configuration and edited from the cart.
- The note belongs to one cart line and is not propagated to other lines.
- Product, options, and normalized note determine whether quantities merge.
- The note survives checkout, order persistence, history, and receipt rendering.

## US-6 — Preserve configured sales as immutable snapshots

**As an administrator,** I want completed orders to preserve product choices and charged prices, **so that** later catalog edits never rewrite historical receipts or revenue.

### Acceptance criteria

- Order items snapshot product/base price, selected values/adjustments, configured unit price, quantity, and note.
- Cart, VAT, checkout, payment, and change calculations use configured line totals.
- Archived/renamed/repriced records remain readable in old orders.
- Legacy orders without option snapshots remain readable.

## US-7 — Configure and sell combo products

**As an administrator,** I want to define a combo with configurable component slots, **so that** the cashier can sell bundled meals/drinks while capturing the customer's choices and the correct combo price.

### Acceptance criteria

- Admin can create a combo and define ordered slots with label, eligible products/categories, and required quantity.
- Admin can define fixed/base combo price and permitted product or option surcharges.
- Selecting a combo opens a dedicated flow that requires every slot to be completed.
- A selected component may open its normal generic option configurator when enabled for that slot.
- Per-component notes and a combo-level note are retained separately.
- The cart presents the combo as one parent line with understandable component details.
- Quantity merging requires identical component products, options, and notes.
- Checkout and VAT use the final configured combo price without double-counting component base prices.
- Completed orders snapshot combo name, slot labels, selected products, options, notes, and final charged price.
- Disabling a component prevents new selection but does not alter historical combo orders.
- Combo delivery is independently testable and may be scheduled after US-1 through US-6.
