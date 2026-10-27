---
id: SPEC-service-mode-unassigned-dinein
companions:
  - stories.md
sources:
  - _bmad-output/specs/spec-fnb-market-gap-roadmap/stories.md
  - src/Pos.Core/Cart.cs
  - src/Pos.Core/Pricing.cs
  - src/Pos.Core/Order.cs
  - src/Pos.Core/DiningTables.cs
  - src/Pos.Core/Authentication.cs
  - src/Pos.Core/Distribution.cs
  - src/Pos.Core/AuthorizedStores.cs
  - src/Pos.Core/LanDraftBill.cs
  - src/Pos.Core/LanSalesBillSnapshot.cs
  - src/Pos.Core/LanSalesBillWorkspace.cs
  - src/Pos.Core/LanCheckoutPreparation.cs
  - src/Pos.Core/CrashRecovery.cs
  - src/Pos.Core/KitchenTickets.cs
  - src/Pos.Core/CupLabels.cs
  - src/Pos.Data/SqliteOpenBillStore.LanDraft.cs
  - src/Pos.Data/SqliteOpenBillStore.LanCheckoutPreparation.cs
  - src/Pos.Data/SqliteKitchenTicketStore.cs
  - src/Pos.Data/KitchenBillRouting.cs
  - src/Pos.App/LanServerHost.cs
  - src/Pos.App/LanCheckoutGateway.cs
  - src/Pos.App/LocalCheckoutGateway.cs
  - src/Pos.App/Components/Pages/OrderScreen.razor
  - src/Pos.App/Components/Pages/Checkout.razor
  - src/Pos.App/Components/Pages/OpenBills.razor
  - src/Pos.App/Components/Pages/Kitchen.razor
  - src/Pos.App/Components/Pages/PricingManagement.razor
---

> **Canonical contract.** This SPEC and the files in `companions:` are the complete, preservation-validated contract for what to build, test, and validate.

# Hình thức phục vụ và bán tại chỗ không gán bàn

## Why

A shop can legitimately serve guests at the counter, on stools, or on its own furniture without ever wanting a table/area map. Today the sales screen offers exactly two states: `Mang đi`, or a specific configured table. When no area or table exists, the only available choice is `Mang đi`, so the cashier is forced to invent a fake area and table — or record a dine-in guest as takeaway — before the shop can sell normally. The same happens in a busy shop when every table is occupied.

Dine-in without a table assignment is a real service mode, not a missing table: it must be selectable, priced as dine-in, printed as dine-in, and must never create or mutate table state.

## Current-state gap

Verified against current source:

- `SalesChannel { Takeaway, DineIn, Delivery }` is the order-level money authority, and `Cart.SalesChannel` is independent of `Cart.DiningTable`. Restoring already tolerates dine-in with no table: `Cart.RestoreOpenBill` uses `snapshot.SalesChannel ?? (snapshot.Table is null ? Takeaway : DineIn)`, and `LanSalesBillSnapshot` explicitly permits `DiningTable is null` with `SalesChannel.DineIn`. `orders.SalesChannel` already exists with default `0` (`Takeaway`).
- The sales UI cannot produce that state. `OrderScreen.ServiceLocationChoices` starts from one `takeaway` entry and appends tables only when `HasModule(LicenseModules.Tables)`; `ServiceLocationValue` collapses “no table” to `takeaway`; `SelectServiceLocationAsync` understands only `takeaway` and `table:{id}`; a `Delivery` cart has no case at all and renders as `Mang đi`.
- `Cart.DetachDiningTable()` forces `SalesChannel.Takeaway`, so leaving a table cannot land on dine-in-without-table; `SetSalesChannel` also clears `_adjustments` unconditionally and silently.
- The LAN draft contract cannot express it: `LanSaveDraftBillCommand` carries only `TableId`/`ExpectedTableRevision`/`ReservationId`, and `SqliteOpenBillStore.LanDraft.cs` sets `cart.SetSalesChannel(table is null ? Takeaway : DineIn)`.
- **LAN authorization blocks it further.** `LanServerHost` passes `requireTables: true` unconditionally to workspace snapshot/events, `/bills/{line-note,line-options,add-line,remove-line,void-final-line}` and their `/receipt` pairs, `/bills/{split,merge,transfer}`, cash payment + receipt, and checkout + receipt. Three routes show the shape the rest need: `quantity` and `lock` already authorize without `tables`, `release-payment` already re-authorizes with `tables` only when `command.ExpectedTableId is not null`, and draft/preparation already gate on `command?.TableId is not null`. A Mini licence (`Distribution.cs`: Sales + Backup + Reports, no `tables`) is exactly the table-less shop, so a table-less dine-in bill can be created (draft), edited by quantity, and locked, but cannot receive line edits, and cannot be paid over LAN today.
- **The plain-bill contract is table-bound by type.** `LanCreatePlainBillCommand.TableId` is a non-nullable `string`, so a table-less bill can only be created through the draft contract; that route stays gated and table-less creation must not be routed through it.
- Every display surface renders `… ?? "Mang đi"` (sales header, checkout header, open-bill list and detail, kitchen ticket, cup label, kitchen transfer message), so even a correct DineIn-without-table order would be printed and shown as takeaway. `KitchenTicket.TableName` is a persisted column with no channel, `CupLabel.DiningTable` is a positional string rendered as `Bàn: …`, and `LocalHardwareSupportService` constructs one with the literal `"Mang đi"`.
- Replay equality is exact: the draft receiver compares `receipt.CommandJson == json` and the preparation receiver likewise, so any new field on the wire invalidates receipts stored before an upgrade.
- Pricing depends on the channel (`PricingEngine.Evaluate` filters rules by `Channels.Contains(channel)`), so the forced `Mang đi` also applies the wrong price book and service charge to a dine-in guest.

## Definitions

- **Service mode** — the customer-facing way an order is served. Selectable shapes: `Mang đi` (`SalesChannel.Takeaway`), `Tại chỗ` (`SalesChannel.DineIn`, no table), and a specific table (`SalesChannel.DineIn` with a `DiningTableSnapshot`). `Delivery` is a read-only fourth state owned by online orders.
- **Unassigned dine-in** — `SalesChannel.DineIn` with `DiningTable == null`: occupies no table, creates no reservation, has no table revision, and never mutates table status or table audit.
- **Wire token** — the bounded ASCII value on LAN contracts: `takeaway` | `dinein`. No Vietnamese text, no enum integers.
- **Channel authority** — `SalesChannel` is the single money/pricing authority. Service mode is a projection of `(SalesChannel, DiningTable)`; no second persisted field may contradict it.

## Capabilities

### CAP-1 — Select dine-in without configuring any table

- **intent:** A shop with no areas or tables can sell to guests who consume on site by choosing `Tại chỗ`, without creating fake table data.
- **success:** The sales-screen `Hình thức phục vụ` control always contains `Mang đi` and `Tại chỗ`, plus table entries when tables exist. `Tại chỗ` is selectable with zero areas and zero tables, requires neither the `tables` licence module nor the `DiningManage` permission, and requires no table selection. Choosing it sets `SalesChannel.DineIn` with `DiningTable == null`, and checkout completes normally on a Mini licence (Sales + Backup + Reports) in Local **and** over LAN once the gates in CAP-6 are relaxed.

### CAP-2 — Keep table-based workflows authoritative and unchanged

- **intent:** Existing table service must keep working exactly as today, and table state must never be corrupted by a table-less mode.
- **success:** Selecting a table still reserves it through the existing LAN reservation flow and sets `DineIn` with that table. An unassigned dine-in order never occupies, releases, relocates, cleans or audits any table and never creates or consumes a table reservation. Transfer/merge/split remain table-bound: a `Tại chỗ` bill is refused with an explicit bounded reason carried on the response — `LanBillEditResult` gains a reason code plus the offending order codes, response-only so replay is unaffected — instead of an incidental conflict. On a Mini licence those three routes answer 403 before the reason is reachable, which is the accepted behaviour; the bounded reason covers shops that do have `tables`.

### CAP-3 — Move between modes atomically

- **intent:** Staff can correct the mode at the counter without losing the cart, double-booking a table, silently repricing, or triggering two repricing passes.
- **success:** One logical transition, executed as an async prepare phase in the page/gateway (release the held reservation or reserve the target table, under the actor/shift/expected-revision guard) followed by one synchronous `Cart.ApplyServiceMode` that attaches or detaches the snapshot, sets the channel, and re-evaluates prices/charges/discounts exactly once. `Mang đi` ↔ `Tại chỗ` and `Tại chỗ` ↔ table are allowed on an unsaved cart and keep every line. Leaving a held table lands on the selected mode (never implicitly `Mang đi`); if the reservation release cannot be proven, the cart and the previous mode are kept unchanged with a recoverable error. Changing mode on a tracked open bill, a payment-locked cart, during payment preparation, or on a `Delivery` cart is rejected by the domain call, not merely diverted by the page.

### CAP-4 — Resolve and expose the mode deterministically

- **intent:** The cashier always knows how the order will be served, and a table-less shop does not start every sale in the wrong mode.
- **success:** A brand-new empty cart is defaulted by one named entry point (`DefaultForNewCart(bool? hasTables)`) invoked by the sales page after cart recovery has run, and on order clear — never inside `Cart.Clear()` and never inside `RestoreOpenBill`. The default is `Tại chỗ` when the table catalog was read successfully and contains no non-archived table; it stays `Mang đi` when tables exist **or** when the catalog read failed, so a transient read error cannot silently price a tabled shop as dine-in. A restored snapshot, a tracked open bill, a pending payment, or a cart with lines never receives the default. The selected mode is visible at all times in the sales header, the mode control, checkout header, open-bill list and detail, kitchen ticket, and cup label using exactly `Mang đi`, `Tại chỗ`, `Giao hàng`, or the table name. A `Delivery` cart shows `Giao hàng` as a read-only state and cannot be converted to another mode by this control.

### CAP-5 — Price, print, and report the selected mode consistently

- **intent:** A dine-in guest pays dine-in prices and receives an honest document, and reports attribute the sale correctly.
- **success:** Price books, service charges, discounts, VAT and totals evaluate with the selected `SalesChannel` in Local and LAN alike, and a table-less dine-in order totals exactly as the same order on a table. The transition returns the list of adjustments it dropped (`source` + `label`), so the page names them instead of letting them vanish; adjustments re-derived later by automatic-promotion refresh are not part of that list. If a dropped loyalty adjustment may still hold points on the Server, the release follows the same “keep the cart, surface a recoverable error” rule as a failed table release. Receipts and cup labels print `Tại chỗ` with no table number. Channel labels are consistent across surfaces: the pricing/service-charge configuration currently writes `Tại bàn` for `SalesChannel.DineIn` and must read `Tại chỗ`, so an operator sees the same word in Settings as at the counter.

### CAP-6 — Carry the mode across LAN, restart, and recovery

- **intent:** The mode chosen on one device, or before a crash, is the mode that is charged and recorded — including on a table-less shop's LAN deployment.
- **success:** The LAN draft and checkout-preparation contracts carry an explicit bounded token; the authoritative Server validates it, prices from it, snapshots it, and echoes it. Unknown tokens, or a table id combined with `takeaway`, fail closed with no bill created; a missing token means legacy `takeaway`. Authorization relaxes from “always requires `tables`” to “requires `tables` only where a table is inherent”: workspace snapshot/events, the line-editing routes, cash payment + receipt and checkout + receipt serve a table-less dine-in bill on a Mini licence (quantity, lock, and release-payment already need no change, and release-payment is the pattern to copy), while `/tables*`, mark-clean, `/qr/*`, plain-bill creation, split, merge and transfer stay gated because they are table features. A preparation mode mismatch is `ChangedIntent` (re-quote), not `Invalid`. The new wire field must not break replay of receipts stored before the upgrade. A crash-recovery snapshot persists the true mode, so restore never collapses unassigned dine-in into `Mang đi`.

## Business rules

1. Mode is derived, never duplicated: `Takeaway` ⇒ `Mang đi`; `DineIn` + no table ⇒ `Tại chỗ`; `DineIn` + table ⇒ that table's name; `Delivery` ⇒ `Giao hàng`. Today every surface uses a `?? "Mang đi"` fallback, so a delivery order is also printed as takeaway; the derived label must be correct for all four cases.
2. `Tại chỗ` never requires the `tables` licence module, the `DiningManage` permission, a configured area, or a configured table. Table management is gated by `DiningManage` + `tables`; there is no separate `Tables` permission and none may be invented.
3. `Tại chỗ` performs zero table writes: no status change, no `CurrentOrderCode`, no reservation, no table audit event, no revision bump.
4. Leaving a held table releases that reservation inside the existing ownership guard (`actor` + shift + expected revision) in the async prepare phase, before `ApplyServiceMode` runs. If release cannot be proven, keep the cart, keep the previous mode, apply nothing, and surface a recoverable error — never silently continue in another mode, and never call `DetachDiningTable()` (which forces `Takeaway`) on this path.
5. The new-cart default belongs to `DefaultForNewCart(bool? hasTables)`, called once after recovery and on clear; `null` (catalog read failed) and `true` both keep `Mang đi`, and only a successful read with zero non-archived tables yields `Tại chỗ`. `Cart.Clear()` keeps its hard `Takeaway` because open-bill and crash restore depend on it. Because `Tại chỗ` selects dine-in price books and service charges, the sales screen must state the active mode plainly and documentation must tell takeaway-only shops to keep `Mang đi`.
6. Exactly one repricing pass per transition, owned by the synchronous `ApplyServiceMode` call; the async prepare phase must not reprice. A channel-changing transition (`Mang đi` ↔ `Tại chỗ`, `Mang đi` ↔ table) re-evaluates prices, service charges and discounts and reports dropped adjustments by source and label. A same-channel transition (`Tại chỗ` ↔ table) changes no money and must not clear discounts or reprice lines.
7. Tracked open bills, payment-locked carts, payment-preparation states, and `Delivery` carts keep their captured mode. The domain call enforces this; the page may additionally route to `/bills`. Snapshot restore re-derives the mode from persisted `SalesChannel` + `DiningTable` and never re-infers it from the current catalog.
8. Historic orders are not reclassified. Orders persisted as `Takeaway` stay takeaway; legacy snapshots without a channel keep the current `Takeaway` fallback.
9. `Delivery` bills are owned by online orders: the control displays `Giao hàng` read-only and must not convert them.
10. A kitchen ticket or cup label must carry the mode chosen at creation time; a ticket printed for a never-saved cart cannot derive it later from a bill.

## Contract changes

- **Cart — two-phase transition:** the reservation work is asynchronous and lives outside `Pos.Core`. The page (or gateway) first performs the prepare phase — release the held reservation, or reserve the target table, using the actor/shift/expected-revision token it already holds — and aborts keeping the cart and previous mode if that fails. Then one synchronous `Cart.ApplyServiceMode(ServiceMode target, DiningTableSnapshot? table)` sets the snapshot and channel, reprices exactly once **when the channel changes** (a same-channel attach/detach notifies without repricing), and returns a result with `Applied`, the resolved mode, and the dropped adjustments. It must refuse a tracked open bill (`OpenBillId != null`), a payment-locked cart, a payment-preparation state, and any current or target `Delivery` cart. `Cart` gains no I/O dependency.
- **Cart — legacy detach:** keep `AttachDiningTable`/`DetachDiningTable` for existing callers, but the sales control must not use them; `DetachDiningTable` retains its forced-`Takeaway` meaning only for the takeaway path.
- **Cart — defaulting:** add `DefaultForNewCart(bool? hasTables)`; `null` means the catalog read failed, and in that case the default is `Mang đi` (never `Tại chỗ`), so a transient read error cannot silently price a tabled shop as dine-in. Do not change `Clear()` or `RestoreOpenBill` semantics. The sales page calls the default after `Recovery.RecoverAsync()` and again on clear, and must read the recovery flag (`HasRecoveredDraft`) before calling `AcknowledgeRecovery()`, or track a per-cart "default already applied" latch, so a restored snapshot never receives the default.
- **LAN wire (draft):** add a bounded token (`takeaway`/`dinein`) to `LanSaveDraftBillCommand`. Every new Client sets it, but it is serialized only when non-default. `dinein` with `TableId == null` must send no table revision and no reservation; `dinein` with a `TableId` keeps today's reservation/revision requirements. Unknown token ⇒ `Invalid`; `TableId` + `takeaway` ⇒ `Invalid`; a missing token always means legacy ⇒ `takeaway`, because the serialized form cannot distinguish a deliberate default from an old payload.
- **LAN wire (preparation):** add the expected mode; a mismatch returns `ChangedIntent` and a refreshed re-quotation, not `Invalid`. The guard must not double-fail with the existing `PaymentSnapshotKey` / `ServerPricingMatchesStored` checks.
- **Upgrade-safe replay:** the new token must be omitted from the serialized command when it carries the default/legacy value (for example a nullable field with `JsonIgnore(WhenWritingDefault)`), so `CommandJson` equality still matches receipts written before the upgrade; a regression test must replay a stored pre-upgrade payload.
- **LAN gates:** in `LanServerHost`, remove the `tables` requirement from the bill-scoped routes that already take a table-less bill or carry no table id at all — `workspace/snapshot`, `workspace/events`, `/bills/{line-note,line-options,add-line,remove-line,void-final-line}` and their `/receipt` pairs, `/payments/cash` + `/cash/receipt`, `/payments/checkout` + `/checkout/receipt` — following the precedent of `/bills/quantity` and `/bills/quantity/receipt`, which already authorize without `tables`. These routes are bill-id-scoped, so a request-bound token does not apply; the requirement is simply dropped. Keep `tables` required on `/tables*`, mark-clean, `/qr/*`, `/bills/plain*` (its command carries a non-nullable `TableId`), and `/bills/{split,merge,transfer}` so table-less bills are created only through the draft contract. Add a Mini-licence transport-probe case, because the current probe requires Sales + Tables, and correct or assert `Capabilities().HasTablesModule`, which is hardcoded `true` today.
- **LAN echo:** draft and preparation results echo the authoritative token so a Client detects divergence instead of assuming agreement.
- **Kitchen tickets:** add one additive nullable `ServiceMode` column (or equivalent token) to the persisted ticket, defaulting to `takeaway` for existing rows, because a ticket can exist for a cart that was never saved as a bill. Update the `KitchenBillRouting` message fallback so it no longer prints `Mang đi` for dine-in.
- **Cup labels:** derive the label at creation (`Tại chỗ` / table name / `Mang đi` / `Giao hàng`) instead of the hard-coded `"Mang đi"` fallback, including the `LocalHardwareSupportService` construction.
- **Labels and naming:** replace every `?? "Mang đi"` display fallback with the derived mode from rule 1, and align the pricing/service-charge channel label `Tại bàn` to `Tại chỗ`.
- **Order clear/cancel:** when a cart is cleared for a cancellation ticket, carry the mode (today `ClearOrderAsync` builds a new cart copying only the table) so the cancellation ticket is not blank or takeaway.
- **Schema:** one additive kitchen-ticket column only; `orders.SalesChannel` and `orders.DiningTableSnapshotJson` already exist, and open-bill state already travels in `OpenBillRow.CartJson` plus `DiningTableRow.TableId`, so there is no order or bill column change and no backup-format change. The additive column must use the same migration approach the other SQLite stores use (`EnsureColumnAsync`-style, idempotent, default for existing rows).
- **Reports:** no new work is required — `orders.SalesChannel` already defaults to `Takeaway` and there is no `unknown` bucket; this stays a regression assertion rather than a code change.

## Non-goals

- Table-less merge, split, or transfer; table-less kitchen routing beyond the existing ticket flow.
- Waiter and QR self-order without a table. Those flows stay table-bound by design (`WaiterOrdering`, `SelfOrdering` require a table); the roadmap's US-13/US-28 table requirements are unchanged, and `/qr/*` keeps requiring `tables`.
- Per-table or per-seat pricing, area-based pricing, and automatic table suggestions.
- Reclassifying historical takeaway orders as dine-in.
- Replacing table management, reservations, or the `tables` entitlement model.
- Persisting an operator “preferred mode” per session; the default is recomputed per new cart from the catalog.

## Current limitations to state honestly

- Waiter (mobile) and QR self-order keep requiring a table; a table-less dine-in bill cannot be picked up there.
- Table transfer/merge/split require a table; an unassigned dine-in bill must first be assigned a table. On a Mini licence those routes answer 403 before the bounded reason is reachable, so a table-less bill cannot be split over LAN at all — state this in operator documentation.
- LAN has no history, report, or receipt-reprint route (the route inventory ends at mark-clean and `Capabilities()` reports receipt printing as unsupported), so none of those may be used as Mini-licence LAN evidence.
- Delivery remains driven by online orders and is read-only in this control.

## Acceptance invariants

1. With zero areas and zero tables configured, the control offers `Mang đi` and `Tại chỗ`; choosing `Tại chỗ` lets a cashier add items, discount, apply VAT, and complete checkout without any table existing.
2. `Tại chỗ` works with the `tables` module unlicensed and without `DiningManage`, in Local and, after the gate relaxation, over LAN on a Mini licence; it produces no table row change and no table audit event. No `Tables` permission is introduced.
3. A table-less dine-in order and the same order on a table produce identical totals for the same configuration; takeaway and dine-in totals differ only where price books/service charges are channel-specific.
4. A channel-changing switch keeps every line, reprices exactly once, and shows the new total plus dropped adjustments by source and label; a `Tại chỗ` ↔ table switch keeps discounts and applied prices unchanged.
5. Assigning a table to an unassigned dine-in cart reserves through the existing path; releasing that table returns the cart to `Tại chỗ`, never to `Mang đi`, with one `ApplyServiceMode` call and one repricing pass.
6. Header, mode control, checkout, open-bill list/detail, kitchen ticket, cup label, and receipt text read `Tại chỗ` for unassigned dine-in and never `Mang đi`; `Delivery` reads `Giao hàng` and cannot be converted; the pricing/service-charge configuration shows `Tại chỗ` for the dine-in channel.
7. A brand-new empty cart defaults to `Tại chỗ` only after a successful catalog read that finds no non-archived table; it defaults to `Mang đi` when tables exist or when the catalog read failed, and a restored snapshot, tracked open bill, pending payment, or cart with lines never changes mode; the default never runs inside `Clear()` or `RestoreOpenBill`.
8. The domain call refuses a tracked open bill, a payment-locked cart, a payment-preparation state, and a `Delivery` cart — not only the page.
9. LAN draft with `dinein` and no table reserves nothing, prices as dine-in, stores/replays the same mode, and can be edited (quantity, note, options, add/remove line, void final line), locked, released, paid by cash, and checked out with receipts on a Mini licence; unknown token, `TableId` + `takeaway`, or a preparation mode mismatch (`ChangedIntent` + re-quote) fails closed with no bill created or double-charged. A missing token is always legacy `takeaway`.
10. A command stored before the upgrade still replays after it, and no upgrade step turns a retry into `Invalid`/`Conflict`.
11. Retry/replay after a lost response, restart, and crash recovery all restore `Tại chỗ` rather than collapsing to `Mang đi`; a cancellation ticket for a cleared table-less cart still shows `Tại chỗ`.
12. Historic orders and existing open bills keep their recorded mode; nothing is reclassified.
13. Kitchen tickets persist the mode, and legacy tickets without it read as `Mang đi`.
14. Channel-based reports and exports attribute unassigned dine-in to dine-in with no unknown bucket (regression only).

## Success signal

A cafe owner who has never configured an area or table opens the sales screen, sees `Tại chỗ` already selected, serves a guest at the counter, sees dine-in pricing, completes payment locally or from a LAN Client on a Mini licence, and gets a receipt reading `Tại chỗ`. Nothing in Settings had to be created, no table was occupied, and the same shop can still sell `Mang đi` or assign a real table later without re-entering the order.

## Assumptions

- One control with three selectable shapes plus a read-only `Giao hàng` state is enough; shops do not need separate “eat in” and “drink in” wording, hence the neutral `Tại chỗ`.
- `SalesChannel` remains the only pricing authority, so no new persisted service-mode field is required on orders, carts, or bills.
- A table-less shop may still sell takeaway; both modes stay available permanently.
- Relaxing `requireTables` on bill-serving LAN routes is safe because those handlers already tolerate `DiningTable == null`; `quantity`, `lock` and `release-payment` already prove it today, and a table-bound request still requires `tables`. Merge, transfer, plain-bill creation, and QR stay table-bound by contract, so a table-less bill is created through draft and can be paid without ever passing through them.

## Implementation status (2026-10-27)

Implemented in source: `ServiceModes`/`ServiceMode`, `Cart.ApplyServiceMode` (synchronous; reservation release/reserve stays in the page's async prepare phase; one reprice on a channel change, notify-only for `Tại chỗ` ↔ table, dropped adjustments returned and named in a toast, refusal for tracked/payment-locked/Delivery carts and takeaway+table), `Cart.DefaultForNewCart(bool?)` applied by the sales page after recovery and after clear (unknown catalog ⇒ `Mang đi`, explicit choice never overridden), the always-present `Tại chỗ` option, read-only `Giao hàng`, derived labels on header/checkout/open bills/kitchen/cup label/receipt (`Phục vụ: …` for non-takeaway), pricing configuration wording `Tại chỗ`, additive `kitchen_tickets.ServiceMode`, LAN `ServiceMode` token (`dinein` without a table ⇒ DineIn bill with zero table writes; unknown token / takeaway+table / revision <1 invalid; omitted when absent so old receipts replay), echoed in results and stored on the receipt row, split of an unassigned dine-in bill staying dine-in, and the cancellation ticket keeping the mode. Because **licence enforcement was removed (owner decision 2026-10-27)** no LAN route is gated by the `tables` licence any more, so the planned `requireTables` relaxation and the Mini-licence probe are moot. Known gaps/deviations: (1) transferring a `Tại chỗ` bill to a table is allowed (it assigns the table) instead of being refused, and no `LanBillEditResult` reason code was added; (2) no separate expected-mode field was added to checkout preparation — the payment snapshot key already differs between takeaway and dine-in and the server prices from the stored bill; (3) a dropped loyalty adjustment is released through the existing order-changed handler (failure shows a promotion note) rather than blocking the switch; (4) `Capabilities().HasTablesModule` remains a hard-coded `true`. Evidence: Core `ServiceModeTests` and `LanDraftVatServiceModeTests`, full Core/App suites green; native E2E per the feature matrix. Manual UAT RETEST REQUIRED.