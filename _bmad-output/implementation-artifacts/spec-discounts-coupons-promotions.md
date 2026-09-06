---
status: in-progress
feature: Discounts, coupons, promotions, and loyalty
source:
  - _bmad-output/specs/spec-discounts-coupons-promotions/SPEC.md
  - _bmad-output/specs/spec-discounts-coupons-promotions/stories.md
updated: 2026-09-06
baseline_commit: 039f81b68741beb47864922c947284940f455722
---

# Discounts, coupons, promotions, and loyalty

## Outcome

Implemented the first local pricing-adjustment foundation for discounts/promotions/loyalty and continued it with customer lookup/privacy, loyalty ledger primitives, durable local SQLite stores for customer/coupon/loyalty/promotion data, a cashier-facing member lookup dialog, and deterministic automatic promotion evaluation, append-only discount audit persistence, and atomic paid-order discount side-effect finalization, and manager-facing promotion configuration UI, and source-specific discount reporting. Manual percentage/fixed discounts now affect cart totals before VAT, payment snapshot keys, paid-order snapshots, SQLite persistence, receipts, checkout summaries, and order details.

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
- Coupon lifecycle foundation: normalized lookup, validate-without-consume service, reservation records bound to order/payment/cashier/work-session/customer, TTL expiry, release, idempotent consumption, and local usage-limit checks that count active reservations plus consumptions.
- Customer/member lookup foundation: phone normalization, masked phone snapshots, non-enumerable minimum search length, permission-gated `CustomerLookupService`, and an in-memory store useful for offline/test wiring.
- Loyalty ledger foundation: balance derived from immutable entries, idempotent earn, redemption reserve/commit/release primitives, policy minimum/step/cap checks, permission guard, overspend rejection, and monetary value snapshot.
- Focused tests for percentage discounts, fixed-discount rejection, permission failure, deterministic allocation, paid-order snapshots, coupon validation/reserve/release/consume/expiry behavior, customer lookup masking/authorization, and loyalty reserve/commit/release behavior.
- Durable SQLite discount stores: customer search with normalized-phone uniqueness, coupon lookup/reservation/release/consume with idempotency and usage-limit checks, and loyalty ledger entry persistence with derived balances and idempotent earn/reserve/redeem/release operations.
- MAUI DI registrations for `SqliteCustomerStore`, `SqliteCouponStore`, `SqliteLoyaltyLedger`, `ICustomerStore`, `ICouponStore`, `ILoyaltyBalanceReader`, `CustomerLookupService`, and `CouponService`.
- Cashier-facing member lookup dialog on the sales screen: phone-fragment search, permission-aware service guard, masked phone display, loyalty points display, attach/detach customer actions, and cart snapshot updates for payment-session invalidation.
- Promotion evaluation foundation: active-window rule store, Sales.Access authorization, priority ordering, non-combinable stacking-group suppression, fixed/percentage benefits, and immutable promotion adjustment snapshots with rule/version references.
- Durable SQLite promotion rule store for active versioned rules.
- Discount audit event contract plus append-only SQLite audit store queryable by quote key or order code for manual/coupon/promotion/customer/loyalty/approval events.
- Paid-order SQLite transaction finalizes discount side effects atomically: matching coupon reservations are consumed, loyalty redemption reservations are committed, member earn points are inserted, and stale/missing reservation failures roll back both order and payment-session writes.
- Promotion management UI at `/promotions`, protected by `Promotions.Manage`, with compact Shadcn editor dialog for fixed/percentage rules, active window, minimum spend, priority, stacking group, combinable flag, active toggle, and durable `IPromotionStore.SaveAsync`/`AllAsync` support.
- Daily revenue reporting now distinguishes manual, coupon, promotion, and loyalty redemption discounts from immutable adjustment snapshots in both dashboard cards/tables and CSV export.

## Validation

- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --filter FullyQualifiedName~DiscountsTests`: 20 passed.
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --filter "FullyQualifiedName~SqliteOrderStoreTests|FullyQualifiedName~DiscountsTests"`: 30 passed.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --filter FullyQualifiedName~PromotionManagementTests`: 1 passed.
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --filter FullyQualifiedName~DailyRevenueReportTests`: 5 passed.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --filter FullyQualifiedName~DailyRevenueReportPageTests`: 1 passed.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --filter FullyQualifiedName~OrderScreenConfiguratorTests`: 5 passed.
- Latest full-suite verification: 152 core tests and 47 app tests passed; 3 E2E tests skipped (not evidence of browser acceptance). `dotnet build --no-restore` passed with zero warnings and errors.
- Manager credential approval now validates active account/role, password and override permission without changing the cashier session. Core rejection tests and a cashier/approver attribution UI test pass. The UI test explicitly seeds a cart because selecting a product alone only opens its configurator.
- Preset discount actions now await approval rather than starting a fire-and-forget operation.

## Remaining scope

Local review completed in the main session (not independent subagents). Credential approval and source-specific daily reporting are implemented. SQLite loyalty terminal rows now uniquely identify reservations, making release/commit mutually exclusive and same-outcome retries idempotent across different request keys; paid-save rejects released or mismatched reservations. Coupon audit fallback no longer writes an unmasked code.

The broader feature remains in progress: promotion evaluation is registered but not invoked by the live cart; coupon/redemption services still need cashier checkout integration; lifecycle and approval audit emission is incomplete. Non-skipped E2E acceptance remains pending. Do not interpret passing unit/component tests or this slice's commit as full feature completion.
