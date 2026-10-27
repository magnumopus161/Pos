---
id: SPEC-vat-menu-management
companions:
  - stories.md
sources:
  - _bmad-output/specs/spec-configurable-menu/SPEC.md
  - _bmad-output/implementation-artifacts/spec-vat-menu-management.md
  - src/Pos.Core/Vat.cs
  - src/Pos.Core/Cart.cs
  - src/Pos.Core/Order.cs
  - src/Pos.Core/Receipt.cs
  - src/Pos.Core/Catalog.cs
  - src/Pos.Data/SqliteCatalogStore.cs
  - src/Pos.App/Components/Pages/Settings.razor
  - src/Pos.App/Components/Pages/OrderScreen.razor
  - src/Pos.App/Components/Pages/Checkout.razor
  - src/Pos.App/Components/OrderDetailDialog.razor
---

> **Canonical contract.** This SPEC and the files in `companions:` are the complete, preservation-validated contract for what to build, test, and validate.

# Configurable VAT, Tax-Inclusive Pricing, and Menu Management

## Why

The shop owner needs direct control over tax settings and the food menu so daily operations can adapt without code changes or developer intervention. Some shops enter catalog prices before VAT and add tax at checkout; others enter the exact customer-facing price with VAT already included. The POS must support both interpretations without changing historical sales, must extract included VAT using the mathematically correct formula, and must avoid showing a meaningless VAT row on transactional surfaces when the configured VAT rate is 0%.

## Definitions

- **Tax-exclusive (`TaxExclusive`)** — a taxable catalog/price amount is the amount before VAT. VAT is added to obtain the customer total.
- **Tax-inclusive (`TaxInclusive`)** — a taxable catalog/price amount is already the customer-facing amount after VAT. VAT is extracted from that amount and is never added again.
- **Transactional VAT row** — the VAT line in sales/cart summaries, checkout, receipt/print preview, customer/waiter/self-order bill summaries, and order/history detail. Hiding this row is presentation only; it does not erase the tax snapshot or audit/reporting data.
- **VND rounding** — aggregate the order's taxable amounts, round order tax once to the nearest Vietnamese dong using midpoint-away-from-zero, then derive the complementary amount by subtraction so the displayed parts always add back to the charged total.
- **VAT policy revision** — a monotonically increasing identifier saved atomically with VAT rate and pricing mode. It identifies the complete policy used for a quote, intent, open bill, order, receipt, retry, and recovery; a rate and mode from different revisions must never be combined.

## Capabilities

### CAP-1 — Configure one shop-wide VAT policy

- **intent:** An authorized administrative user can configure one global VAT percentage and choose whether taxable prices are entered before or after VAT.
- **success:** Settings accepts and atomically persists a percentage from 0 through 100 inclusive, exactly one pricing mode (`TaxExclusive` or `TaxInclusive`), and a new policy revision. Percentage input supports at most two decimal places (minimum increment 0.01 percentage point), accepts the current Vietnamese locale decimal separator or `.` but rejects mixed/ambiguous separators and excess scale instead of silently rounding. The UI explains the effect with an example before save. Existing installations and records without a mode default to `TaxExclusive`, preserving current totals. A saved policy is used by subsequent new carts/bills across Local, LAN Server, self-order, waiter, and online-order entry points after restart.

### CAP-2 — Manage food and menu items

- **intent:** The shop owner can manage food and menu items from a dedicated administration page.
- **success:** Existing items are listed and the owner can create items, edit every product field defined by the canonical configurable-menu schema, make items available or unavailable, and archive items while retaining their historical order data; all changes persist across application restarts. An empty first-run catalog seeds the built-in menu exactly once. Restart, an intentionally emptied/fully archived catalog, or a later migration must not reseed or duplicate products. Unavailable items remain visible in management but are omitted from active sales.

### CAP-3 — Calculate tax-exclusive prices without regression

- **intent:** Shops that enter prices before VAT retain the current calculation and totals.
- **success:** For taxable net amount `N` and rate `r`, `Tax = round(N × r)` and the charged taxable gross is `N + Tax`. With entered price 25,000 ₫ and VAT 10%, net is 25,000 ₫, VAT is 2,500 ₫, and charged total is 27,500 ₫. Existing data migrated without a pricing-mode value produces the same result as before this feature.

### CAP-4 — Extract VAT from tax-inclusive prices

- **intent:** A shop can enter the exact customer-facing selling price and avoid adding VAT a second time.
- **success:** For taxable gross amount `G` and rate `r`, `Tax = round(G × r ÷ (1 + r))`, `Net = G − Tax`, and charged taxable gross remains `G`. With entered price 25,000 ₫ and VAT 10%, VAT is 2,273 ₫, net is 22,727 ₫, and the customer still pays 25,000 ₫. The system must not calculate included VAT as `G × r` (2,500 ₫ in this example), because that amount is not 10% of the resulting net price.

Tax-inclusive semantics apply consistently to every taxable customer-facing sale amount: product prices, price-book/scheduled prices, option surcharges, combo prices/surcharges, and taxable service charges. Discounts reduce the taxable amount before VAT is extracted. Non-taxable service charges remain outside the VAT base and are added unchanged. The invariant is always:

`taxable net + VAT + non-taxable charges = charged total`.

### CAP-5 — Hide VAT at an effective rate of 0% on transactional surfaces

- **intent:** Cashiers and customers do not see a redundant `VAT 0% / 0 ₫` row.
- **success:** When the order snapshot's effective VAT rate is exactly 0%, the transactional VAT row is absent from sales/cart summaries, checkout, customer/waiter/self-order bill summaries, receipt preview and printed receipt output (including reprint), and order/history detail. Separators and spacing collapse cleanly without leaving a blank gap. If the rate is greater than 0% but a very small tax amount rounds to 0 ₫, the VAT row remains visible because the applicable rate is not zero.

VAT configuration remains visible in Settings. Tax fields/snapshots remain persisted and available to audit, reconciliation, daily/branch reports, exports, LAN contracts, and invoice-provider payloads when required by their schema or tax law; this capability does not remove accounting data.

### CAP-6 — Preserve immutable tax snapshots across policy changes

- **intent:** Changing the global VAT rate or price mode affects future sales without rewriting a current bill or historical receipt.
- **success:** VAT rate, pricing mode, and policy revision are captured together on the cart/open bill/order/receipt/payment preparation snapshot used for calculation. Existing open bills, pending/unknown payment sessions, completed orders, reprints, corrections/refunds, history, reports, recovery records, and audit data use their captured values and allocations and are never recomputed from current Settings. Legacy snapshots without a pricing mode are interpreted as `TaxExclusive`; legacy snapshots without a revision receive a deterministic legacy revision during read/migration without changing totals.

Changing mode does not rewrite catalog prices. After explicit administrative confirmation, the stored catalog numbers keep their value and are interpreted under the new mode only for future carts/bills that have not already captured a VAT policy. This makes switching from 25,000 ₫ exclusive to 25,000 ₫ inclusive intentionally change a future customer's total from 27,500 ₫ to 25,000 ₫ at 10% VAT, without silently mutating the catalog record.

### CAP-7 — Keep every sales authority consistent

- **intent:** Local, LAN, self-order, waiter, online-order, receipt, and reporting paths must not disagree about whether prices include VAT.
- **success:** The authoritative Server supplies and snapshots VAT rate, pricing mode, and policy revision. LAN Clients may read the policy but cannot override it. Every Server-issued quote/catalog projection and remote draft intent carries the revision it displayed. If Settings changes before an unaccepted LAN/self-order/waiter/online intent reaches the Server, the Server rejects it as `VatPolicyChanged`, returns a refreshed authoritative quote/total, and requires the operator/customer to review and submit a new intent; it never silently reprices the submitted intent. Once an intent is accepted or a bill is created, retry/replay/restart uses that exact captured policy and idempotency identity. Draft repricing, checkout preparation, receipt completion, recovery/replay, reports, and exports consume the same captured policy. Unknown/missing/malformed mode or revision fails closed rather than choosing another formula. Server and Client binaries/contracts are deployed together when the policy contract changes.

## Calculation order

1. Resolve the authoritative product, price-book, option, and combo amounts.
2. Apply automatic/manual discounts and coupons to obtain the discounted taxable sale amount.
3. Apply service charges and separate taxable from non-taxable charges.
4. For `TaxExclusive`, calculate VAT on the taxable net amount and add it.
5. For `TaxInclusive`, treat the discounted lines plus taxable service charges as taxable gross, extract VAT using `r ÷ (1 + r)`, and do not add it again.
6. Add non-taxable charges unchanged.
7. Snapshot policy revision, rate, mode, net, tax, allocations, charges, and final total before payment.

## Rounding and allocation

- Quantity-expanded product/option/combo amounts, allocated discounts, and taxable service charges are aggregated into one order-level VAT base before the single VAT rounding operation. VAT must not be rounded independently per line or component.
- Boundary vector: two taxable 5 ₫ components at 10% produce aggregate VAT 1 ₫ in either mode's applicable base calculation; independently rounding each component is forbidden because it would produce a different result.
- When invoices, reports, or corrections require component-level net/tax, allocate the already-rounded order tax proportionally from the unrounded component shares: truncate nonnegative shares to whole VND, then distribute remaining dong by descending fractional remainder with a stable persisted component-ID tie-break. Component allocations must sum exactly to the order snapshot tax/net/total.
- A partial correction/refund consumes the original persisted component allocation and cumulative remainder; it never recalculates from current Settings. Repeated partial corrections cannot return more tax than the original component allocation, and a full reversal exactly reverses the original net, tax, charges, and total.

## Constraints

- VAT and menu management are owner/admin capabilities protected by the existing Settings/Catalog permissions and must not become editable in the cashier sales flow.
- VAT and menu changes must work offline and persist locally.
- VAT uses one global percentage and one global pricing mode for the entire shop, not per-item or per-category rates/modes.
- VAT values are limited to 0–100% inclusive with at most two percentage decimal places. At 0%, both modes produce zero tax and the same total, but the selected mode is still persisted for a later non-zero rate.
- VND calculations must use decimal arithmetic; no floating-point tax calculation is allowed.
- Product/option/combo/service-charge values are not auto-converted when the global mode changes.
- A policy change must not mutate an existing open bill, pending payment, completed order, receipt, invoice request, report snapshot, or recovery intent.
- Zero-VAT hiding is conditional rendering, not CSS-only hiding and not deletion of tax data.
- Invoice integrations remain subject to provider/legal requirements. If an external invoice schema requires a zero-rate tax row, the provider payload may retain it even when POS UI/receipt presentation omits it.
- Removing a menu item archives it and hides it from active sales without deleting data referenced by historical orders.

## Non-goals

- Per-product, per-category, or mixed tax-inclusive/tax-exclusive pricing.
- Multiple tax rates within one order, tax exemptions by customer/item, compound taxes, excise tax, or jurisdiction-specific fiscal logic.
- Automatically converting every stored catalog price when the global mode changes.
- Recalculating historical orders or invoices under a new VAT policy.
- Inventory quantities, supplier management, recipe costing, and remote multi-branch synchronization.

## Acceptance invariants

1. `TaxExclusive`, 25,000 ₫, 10% → net 25,000 ₫, VAT 2,500 ₫, total 27,500 ₫.
2. `TaxInclusive`, 25,000 ₫, 10% → net 22,727 ₫, VAT 2,273 ₫, total 25,000 ₫.
3. Either mode at 0% → tax 0 ₫ and total unchanged; transactional VAT rows are absent while Settings and audit/report data retain the rate.
4. A rate greater than 0% whose monetary tax rounds to 0 ₫ still shows the VAT row and rate.
5. Two taxable 5 ₫ components at 10% produce one aggregate VAT amount of 1 ₫; component allocation reconciles exactly instead of independently rounding to 0 ₫ or 2 ₫.
6. Discounts and taxable service charges use the captured mode and satisfy the net-plus-tax invariant; non-taxable charges never enter the VAT base. The user confirmed taxable service charges are also tax-inclusive in `TaxInclusive` mode.
7. Restart preserves the configured rate, mode, and revision.
8. Changing policy does not change an open bill, accepted intent, pending payment, historical detail, correction/refund, reprint, report, or invoice request.
9. A remote intent submitted against a stale displayed revision is rejected with `VatPolicyChanged` and a refreshed quote; retry/restart of an already accepted intent uses the original policy and total.
10. Partial corrections consume persisted original allocations; cumulative partial reversals never exceed, and a full reversal exactly equals, the original net/tax/total.
11. Local, Server, Client, self-order, waiter, and online-order calculations produce the same authoritative total for the same captured policy and inputs.
12. Unauthorized users cannot change either VAT setting; LAN Client mutation is denied.
13. Invalid rates/precision, unknown pricing modes, malformed/missing new-protocol fields, storage failures, and contract-version mismatch fail safely without saving a partial policy or charging with an assumed mode.
14. A truly new empty database seeds the built-in menu once; restart or a later intentionally empty/archived catalog does not reseed or duplicate it.

## Success signal

An owner can choose whether catalog prices are before or after VAT, enter 25,000 ₫ as an already-taxed selling price without the POS charging 27,500 ₫, restart and retain that policy, and complete the same sale through every supported sales channel. When the captured VAT rate is 0%, cashiers and customers see no redundant VAT row, while accounting, audit, and historical data remain complete.

## Assumptions

- Menu management continues to expose every existing product field plus availability state rather than introducing inventory or recipe entities.
- Existing installations expect current tax-exclusive behavior unless an administrator explicitly selects `TaxInclusive`.
- One rounding operation for tax followed by subtraction is the canonical VND allocation rule; implementations must not independently round both net and tax.

## Implementation status (2026-10-27)

Implemented in source: `VatPricingMode`/`VatPolicy`, atomic rate+mode+revision persistence (`settings` row `vat-policy`, revision increments on every save, malformed row fails closed), inclusive extraction `round(G×r÷(1+r))`, one aggregate rounding in `Cart`/`PricingEngine`, snapshots carrying mode+revision on carts, open bills, recovery, orders (new `orders` columns), receipts, LAN bill snapshots and the LAN catalog, split/merge keeping the source policy (merge refuses a different mode), waiter edits keeping the bill's captured policy, Settings UI with example, confirmation and field-local validation (vi-VN comma or `.`, ≤2 decimals), zero-rate row hiding on sales/checkout/order detail/receipt/self-order request, inclusive label "Đã gồm VAT x%", and the LAN draft `VatPolicyRevision` check (`VatPolicyChanged`, nothing persisted, Client discards the intent and re-quotes). `Vat.Allocate` (largest remainder) is implemented and unit-tested but is **not yet wired** into an invoice/correction component allocation because no component-level tax data exists in the current code. Known gaps/deviations: (1) a self-order request accepted after the owner changed VAT keeps the policy captured when the guest submitted (it is not re-quoted); (2) the guest/waiter web pages show totals only, so no VAT row exists there to hide; (3) licence enforcement was removed (owner decision 2026-10-27), so the wording about policy versus paid tiers is moot. Evidence: Core `VatPolicyTests` and `LanDraftVatServiceModeTests`, full Core/App suites green; native E2E per the feature matrix. Manual UAT RETEST REQUIRED.