# User Stories — VAT, Tax-Inclusive Pricing, and Menu Management

## US-1 — Configure VAT rate and price interpretation

**As an authorized administrator,** I want to choose the shop-wide VAT rate and whether entered prices include VAT, **so that** the POS calculates the amount customers actually expect to pay.

### Acceptance criteria

- Settings exposes one VAT percentage from 0 through 100 inclusive and one static enumeration control with `Giá chưa gồm VAT` (`TaxExclusive`) and `Giá đã gồm VAT` (`TaxInclusive`).
- Percentage accepts at most two decimal places, including 0.01%; it accepts the Vietnamese locale separator or `.` but rejects mixed separators and excess scale with field-local errors rather than silently rounding.
- The form uses shared shadcn fields/labels/select controls, field-local validation, and Vietnamese explanatory text with a 25,000 ₫ at 10% example for the selected mode.
- Saving requires the existing authorized Settings permission in both UI and service/store boundaries; a LAN Client cannot mutate Server settings.
- Rate, mode, and monotonic policy revision save atomically. Invalid input, storage failure, or permission denial leaves the complete previous policy unchanged and shows a recoverable error.
- Existing settings without a mode read as `TaxExclusive` without rewriting historical orders.
- Restart retains rate, mode, and policy revision.
- Changing mode requires explicit confirmation that catalog numbers are not converted and future customer totals can change.

## US-2 — Preserve tax-exclusive pricing

**As a shop that enters prices before VAT,** I want the existing calculation to remain unchanged, **so that** upgrading does not alter my prices or receipts.

### Acceptance criteria

- For 25,000 ₫ at 10%, the order shows net 25,000 ₫, VAT 2,500 ₫, and total 27,500 ₫.
- Tax is `round(net × rate)` using decimal arithmetic and midpoint-away-from-zero to whole VND.
- Product, price-book, option, combo, discount, taxable/non-taxable service-charge, receipt, report, and payment flows retain their previous totals when migrated mode is absent.
- No catalog values are rewritten during migration or restart.

## US-3 — Use entered prices as tax-inclusive selling prices

**As a shop owner,** I want 25,000 ₫ entered on a product to remain the customer's 25,000 ₫ total when VAT is 10%, **so that** staff enter the displayed menu price instead of calculating a net price first.

### Acceptance criteria

- For taxable gross `G` and rate `r`, VAT is `round(G × r ÷ (1 + r))`; net is `G − VAT`.
- For 25,000 ₫ at 10%, VAT is 2,273 ₫, net is 22,727 ₫, and total remains 25,000 ₫.
- The implementation explicitly rejects the incorrect extraction `25,000 × 10% = 2,500` for this mode.
- Product prices, price-book/scheduled prices, option surcharges, combo prices/surcharges, and taxable service charges follow the same global mode.
- Discounts reduce the taxable gross before extraction. Non-taxable service charges remain outside the VAT base and are added unchanged.
- Every total satisfies `taxable net + VAT + non-taxable charges = charged total` after VND rounding.
- VAT is rounded once on the aggregate order base, not independently by line. Two taxable 5 ₫ components at 10% produce aggregate VAT 1 ₫; persisted component allocation distributes that one dong deterministically and reconciles exactly.
- Invoice/refund component allocation truncates proportional unrounded shares, distributes remainder by fractional share plus stable persisted ID, and always sums to the order snapshot.
- Cart, checkout, payment allocation, receipt, order history, self-order, waiter, online order, report, and LAN flows consume the same captured total and never add VAT again.

## US-4 — Hide the VAT row when the captured rate is 0%

**As a cashier or customer,** I do not want to see a redundant VAT 0% row, **so that** transaction summaries show only meaningful amounts.

### Acceptance criteria

- When the order snapshot rate is exactly 0%, no transactional VAT row appears in the sales/cart summary, checkout, customer/waiter/self-order bill summary, receipt preview or printed receipt output (including reprint), or order/history detail.
- Conditional rendering removes the row and adjacent empty spacing/separator; CSS-only hiding is not accepted.
- When the rate is greater than 0% but the tax amount rounds to 0 ₫, the VAT row remains and displays the applicable rate.
- Settings always shows the configured rate and mode.
- Audit data, persisted snapshots, daily/branch reports, exports, LAN contracts, and provider payloads retain the zero tax data when required.
- A provider/legal invoice schema may include a zero-rate tax row even though POS transactional UI and receipt presentation omit it.
- Desktop and narrow viewports, empty/populated carts, and printed/reprint paths use the same condition.

## US-5 — Snapshot VAT policy on every authoritative order

**As an owner and auditor,** I want each bill/order to retain the VAT policy used at sale time, **so that** later setting changes cannot rewrite what the customer was charged.

### Acceptance criteria

- VAT rate, pricing mode, and policy revision are captured together on cart/open-bill/order/receipt/payment-preparation/recovery snapshots.
- Existing open bills, accepted intents, and pending/unknown payment sessions keep their captured policy after Settings changes and restart.
- Completed orders, history, reprints, refunds/corrections, reports, invoice requests, and audit exports never recalculate from current Settings.
- Legacy snapshots without a mode are interpreted as `TaxExclusive`; missing revisions receive a deterministic legacy revision without changing totals.
- Changing mode does not mutate stored product/option/combo/service-charge prices; only future carts/bills that have not captured a policy use the new interpretation.
- Concurrent settings changes and sale creation have a deterministic boundary: a new authoritative bill captures either the complete old policy or the complete new policy, never a mixed rate/mode/revision set.
- Partial corrections/refunds consume persisted original component net/tax allocations and cumulative remainder; they never use current Settings, never exceed the original allocation, and a full reversal exactly reverses the original net, tax, charges, and total.

## US-6 — Enforce one VAT policy across Local and LAN sales

**As a multi-device shop owner,** I want Server, Client, self-order, waiter, and online-order totals to agree, **so that** customers are not quoted or charged different amounts by device.

### Acceptance criteria

- The authoritative Server publishes and snapshots VAT rate, pricing mode, and monotonic policy revision; Clients may read but cannot override them.
- Server-issued quotes/catalog projections and remote intents carry the displayed policy revision.
- If Settings changes after a LAN Client/self-order/waiter/online quote is displayed but before its intent is accepted, Server rejects it as `VatPolicyChanged`, returns a refreshed authoritative quote/total, and requires review/resubmission instead of silently repricing.
- Draft repricing and checkout preparation recompute from authoritative catalog prices and the accepted captured Server policy.
- New protocol/DTO fields are bounded and validated; unknown mode/revision, malformed value, missing required field, or version mismatch fails closed.
- Lost-response retry/recovery of an accepted intent reuses the same intent, policy, allocations, and total; it cannot create a second charge or change the total.
- Server and Client binaries/contracts are deployed together for this policy change.
- Local, Server, Client, self-order, waiter, and online-order scenarios produce identical totals for identical inputs and policy.

## US-7 — Preserve menu administration

**As a shop owner,** I want to continue managing all existing product fields and availability, **so that** tax policy changes do not regress menu operations.

### Acceptance criteria

- Authorized owners can list, create, edit every product field defined by `_bmad-output/specs/spec-configurable-menu/SPEC.md`, activate/deactivate, and archive items using existing shared components and validation patterns.
- An empty first-run catalog seeds the built-in menu exactly once. Restart or a later intentionally empty/fully archived catalog does not reseed or duplicate products.
- Unavailable items remain visible in management but are omitted from active sales. Archive removes an item from future active sales but preserves historical order data.
- Catalog prices are shown with helper text explaining whether they are currently before or after VAT.
- Invalid/boundary price input, permission denial, unavailable state, persistence/restart, save failure/retry, and downstream sales/history effects remain covered.

## Required end-to-end evidence

- Real-app Windows WebView coverage for both pricing modes at VAT 0%, 0.01%, 8%, 10%, and 100%, including the 25,000 ₫ examples, comma/dot locale entry, excess precision rejection, and positive-rate/0 ₫ visibility.
- Aggregate and allocation vectors cover two 5 ₫ taxable components at 10%, multiple quantities, discounts, coupons, options, combos, taxable service charges (confirmed tax-inclusive in `TaxInclusive` mode), and non-taxable service charges in both modes.
- Zero-rate VAT row absence on sales, checkout, receipt/printed output/reprint, self-order/waiter summary, and order/history detail at desktop and narrow viewports; positive-rate rows remain visible. The current online-order page has no VAT-row surface, so it requires authoritative-total parity rather than a visibility assertion.
- Settings validation, permission denial, atomic rate/mode/revision save failure/retry, persistence/restart, explicit mode-change confirmation, and no automatic catalog conversion.
- Existing open bill, accepted intent, and pending/unknown payment persistence across a policy change and restart.
- Policy-change-between-quote-and-submit cases for LAN Client, self-order, waiter, and online order prove stale rejection/requote; accepted-intent retry/restart proves exact original policy, allocation, total, and idempotency reuse.
- Full and partial correction/refund after a policy change prove cumulative allocation bounds, exact full reversal, unchanged reprint, and reconciled report/invoice output.
- Menu regression covers one-time first-run seed, no reseed/duplicates after restart or intentional empty/archive state, list/create/edit of all canonical fields, availability, archive, sales omission, and historical readability.
- Local and focused Server/Client LAN parity, malformed/missing contract rejection, lost-response/idempotency, report/audit snapshot, and downstream receipt/invoice effects.
- Historical orders created before the migration remain readable and retain old totals.
- Skipped or startup-blocked E2E is not passing evidence; physical printer/e-invoice/hardware and manual UAT remain separate acceptance where applicable.
