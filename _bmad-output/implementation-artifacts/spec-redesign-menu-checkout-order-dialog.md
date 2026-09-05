---
title: 'Redesign menu management, checkout, and order details'
type: 'feature'
created: '2026-09-05'
status: 'done'
review_loop_iteration: 1
baseline_commit: 'f97b261e793e1fe9e0409c575278499afa50f883'
context: []
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** Menu management, checkout, and invoice details work but do not match the supplied warm Sahara POS designs, and the menu lacks the reference design’s discovery controls while invoice details duplicate markup across two pages.

**Approach:** Recompose all three surfaces with existing semantic theme tokens and Unpoly.Blazor.Shadcn components. Preserve domain behavior, add functional menu filtering/paging with add/edit actions in a focused dialog, and replace duplicated invoice dialogs with one reusable detail component that can reprint a persisted order.

## Boundaries & Constraints

**Always:** Preserve Vietnamese copy, permissions, responsive keyboard/touch usability, current cart/order/store contracts, VAT snapshots, save-before-print checkout behavior, product add/edit/archive semantics, and existing route/layout ownership. Use theme utilities rather than raw colors and show real persisted values rather than reference mock data.

**Ask First:** Any database/domain contract change, new remote synchronization behavior, destructive product deletion, or change to checkout persistence and receipt semantics.

**Never:** Duplicate the reference sidebar/top bar inside pages already hosted by the application shell, hand-edit generated `src/Pos.App/wwwroot/app.css`, load external fonts/scripts at runtime, fake sync/device state, recalculate historical totals, or turn archived products into deletions.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|---------------|----------------------------|----------------|
| Menu discovery | Search, category, or status changes | Matching products appear; paging resets and counts remain accurate | Empty result shows a clear reset action |
| Product mutation | Add or edit from the menu table, availability change, or archive | Add/edit opens a dialog; existing validation/persistence remains intact and filtered list reclamps | Validation remains visible in the dialog; archived products stay manageable |
| Cash checkout | Under, exact, or over tender | Remaining/change, CTA state, quick amounts, and keypad remain correct | Underpayment cannot confirm; duplicate input stays capped |
| Non-cash checkout | Card, transfer, or wallet selected | Method guidance appears and confirmation remains available | No cash tender is persisted accidentally |
| Invoice detail | Any stored order/status/payment type | Metadata, items, notes, VAT, totals, payment, tender/change render from snapshots | Long content scrolls without hiding actions |
| Receipt reprint | Printer succeeds or throws | Success avoids order mutation; failure stays in dialog and permits retry | Concurrent clicks disabled; exception shown non-destructively |

</frozen-after-approval>

## Code Map

- `src/Pos.App/Components/Pages/MenuManagement.razor:1-121` — current product list/editor and mutation handlers; add reference-style table, search/category/status filters, empty states, and paging without changing persistence.
- `src/Pos.Core/Catalog.cs` and `src/Pos.Data/SqliteCatalogStore.cs` — read-only product/archive contracts; management receives all products and archive also disables availability.
- `src/Pos.App/Components/Pages/Checkout.razor:1-287` — full payment surface and behavior: method selection, quick tender, keypad, customer/note, order summary, save-before-print, and navigation.
- `src/Pos.App/Components/Layout/CheckoutLayout.razor` — focused full-screen shell already owns checkout framing; retain it.
- `src/Pos.Core/Payment.cs`, `src/Pos.Core/Order.cs`, and `src/Pos.Core/Receipt.cs` — read-only sources for settlement, snapshots, payment labels, and receipt semantics.
- `src/Pos.App/Components/Pages/Orders.razor:105-157` and `src/Pos.App/Components/Pages/TransactionHistory.razor:162-198` — duplicated order-detail dialogs to replace with one shared component while preserving triggers.
- `src/Pos.Core/EscPos.cs` and `src/Pos.Data/FilePreviewReceiptPrinter.cs` — reprint contract and current implementation; failures may throw and must be surfaced.
- `src/Pos.App/wwwroot/brand.css` — read-only semantic Sahara tokens and flat-elevation policy.

## Tasks & Acceptance

**Execution:**
- [x] `src/Pos.App/Components/Pages/MenuManagement.razor` — implement the responsive reference-style toolbar/table, dynamic filters, status presentation, paging, empty states, and add/edit dialog flow.
- [x] `src/Pos.App/Components/Pages/Checkout.razor` — reshape the focused two-column payment desk and summary rail while preserving all interaction and persistence behavior.
- [x] `src/Pos.App/Components/OrderDetailDialog.razor` — add a shared compact invoice dialog with status/payment metadata, scrollable items, financial snapshots, guarded reprint, and close controls.
- [x] `src/Pos.App/Components/Pages/Orders.razor` and `src/Pos.App/Components/Pages/TransactionHistory.razor` — replace duplicated dialog bodies with the shared component.

**Acceptance Criteria:**
- Given real catalog/cart/order data, when each redesigned surface opens, then it follows the supplied hierarchy and Sahara styling without embedding mock values or duplicating application chrome.
- Given keyboard, touch, narrow, and standard POS desktop sizes, when users operate filters, editors, payment controls, dialogs, and scrolling regions, then focus, labels, primary actions, and totals remain visible and usable.
- Given an existing order on either Orders or Transaction History, when its details open or its receipt is reprinted, then both entry points render identical persisted information and never save or mutate that order.

## Spec Change Log

- 2026-09-05 — Human-requested refinement during implementation: menu add/edit must open in a dialog rather than an inline side editor. Updated the approach, product-mutation matrix row, and menu task; persistence and validation semantics remain unchanged.

## Design Notes

Treat the HTML files as visual direction, not standalone markup: translate raw colors and SVGs into existing semantic tokens and `Icon` components. Favor flat bordered surfaces per `brand.css`; preserve recognizable proportions and hierarchy rather than importing reference shadows or external assets. The shared invoice component is the single source of truth across both order-list entry points.

## Verification

**Commands:**
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore` — passed: 109/109.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore` — passed: 33/33.
- `dotnet build src/Pos.App/Pos.App.csproj -f net10.0-windows10.0.19041.0 --no-restore` — passed with NU1900 vulnerability-feed timeout warnings only.
- `git diff --check` — passed: no whitespace errors; generated `wwwroot/app.css` unchanged.

**Completion evidence:**
- Menu management now has a responsive toolbar, search/category/status filters, paged reference-style table, empty states, status badges, availability switch, and dialog-based add/edit/archive flows.
- Checkout now uses the focused payment desk plus summary rail while preserving multi-method payment sessions, VAT snapshots, save-before-print completion, cash drawer behavior, and recovery messages.
- `OrderDetailDialog` is the shared compact invoice/detail dialog used by both Orders and Transaction History, including persisted metadata, item/payment snapshots, totals, guarded reprint, and optional HĐĐT issue flow.

**Manual checks (if no CLI):**
- Exercise every matrix row on menu management, checkout, Orders, and Transaction History; inspect 1024×768 and 1440×900 layouts, keyboard focus/Escape, long names/notes/item lists, and print success/failure.
