---
status: in-progress
feature: Discounts, coupons, promotions, and loyalty
source:
  - _bmad-output/specs/spec-discounts-coupons-promotions/SPEC.md
  - _bmad-output/specs/spec-discounts-coupons-promotions/stories.md
updated: 2026-09-05
---

# Discounts, coupons, promotions, and loyalty

## Outcome

Implemented the first local pricing-adjustment foundation for discounts/promotions/loyalty. Manual percentage/fixed discounts now affect cart totals before VAT, payment snapshot keys, paid-order snapshots, SQLite persistence, receipts, checkout summaries, and order details.

## Delivered

- Core price-adjustment model: `PriceAdjustment`, deterministic `AdjustmentAllocation`, `PricingQuote`, coupon/promotion/loyalty primitives, customer snapshot, and loyalty ledger entry contract.
- New permissions: `Discount.Apply`, `Discount.OverrideLimit`, `Promotions.Manage`, `Customers.Lookup`, and `Loyalty.Redeem` in the role claim catalog.
- Manual discount calculator for percentage and fixed VND amounts with integer-VND validation, authorization guard, non-negative order protection, and largest-remainder allocation.
- Cart pricing pipeline changed from subtotal → VAT to gross subtotal → discounts → net subtotal → VAT → grand total.
- Cart payment snapshot now includes customer/adjustment state so stale payment sessions are rejected when discounts or member state changes.
- Paid orders snapshot `DiscountTotal`, `NetSubtotal`, adjustment allocations, and customer-safe snapshots.
- SQLite order persistence for discount and customer snapshots while keeping legacy orders readable with zero discounts.
- Order screen dialog action `Giảm giá & khuyến mãi` with compact Shadcn controls, 10%/20% presets, custom percentage/fixed amount input, reason capture, preview totals, and remove-discount action.
- Checkout, receipt rendering, and order detail surfaces show gross subtotal, discount breakdown, post-discount subtotal, VAT, and final total.
- Focused tests for percentage discounts, fixed-discount rejection, permission failure, deterministic allocation, and paid-order snapshots.

## Validation

- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj`: 124 passed.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj`: 34 passed.
- `dotnet test`: 158 passed, 3 E2E skipped.
- The only warnings observed were `NU1900` from NuGet vulnerability-feed timeouts.

## Remaining scope

The broader SPEC remains in progress: durable coupon reservation/consumption stores, automatic promotion configuration/evaluation UI, customer phone lookup store, loyalty balance reserve/commit/release transactions, manager credential approval flow, audit event store, and reporting columns by discount source still need follow-up implementation before this feature can be marked done.
