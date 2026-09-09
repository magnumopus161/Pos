---
status: done
feature: US-27 — Live loyalty, coupon, and promotion lifecycle
source:
  - _bmad-output/specs/spec-fnb-market-gap-roadmap/stories.md
  - _bmad-output/specs/spec-discounts-coupons-promotions/stories.md
updated: 2026-09-08
---

# US-27 — Live loyalty, coupon, and promotion lifecycle

## Outcome

Coupon, automatic promotion, and loyalty adjustments now run through the live cart and payment lifecycle instead of remaining persistence-only foundations.

## Delivered

- Cashiers can enter or scan a normalized coupon and receive specific Vietnamese feedback for missing, paused, future, expired, exhausted, minimum-spend, and stacking failures.
- Only one coupon can be attached to an order. A second code is rejected until the current coupon is explicitly removed.
- Checkout reserves the coupon against the immutable order/payment session, releases it when returning to sales or checkout initialization fails, and relies on the existing atomic paid-order transaction to consume it exactly once.
- Released reservations can be safely reserved again for the same payment intent; active reservation and audit retries remain idempotent.
- Automatic promotions recalculate on live-cart changes, choose highest benefit before priority and stable rule ID within non-combinable groups, and explain applied, conflicting, inactive, out-of-window, and minimum-spend rules.
- Non-combinable coupons suppress automatic promotions after cart changes; combinable coupons are recalculated after promotion benefit.
- Promotion and coupon administration is available on `/promotions`, including value, effective window, minimum spend, usage limit, active state, combinability, version, and derived non-reversed usage.
- Loyalty redemption shows available and estimated earn points, uses transactional balance reservation, and requires a different manager with `Discount.OverrideLimit` when the policy cap is exceeded.
- Loyalty reserve and approval attribution are audited without storing credentials or unmasked customer contact data.
- Refund/void corrections append immutable source-specific discount reversal audits. Loyalty earn and redemption reserve entries are reversed separately, including net-zero orders, while coupon use is released only after cumulative full correction.
- Daily reporting exposes aggregate coupon redemption count, loyalty redemption count, promotion cost, repeat-customer rate, and current points/value liability without customer PII.

## Operational rules

- Coupon usage limits are transactionally enforced on the local device database. No cross-device global usage guarantee is claimed without synchronization.
- A coupon is validated before payment, reserved while checkout is active, and consumed only by the paid-order transaction.
- Pending, Unknown, or successful payment state continues to lock pricing through the existing payment snapshot and crash-recovery contracts.
- Refund and void history is append-only; original loyalty, coupon, promotion, and audit entries are not edited or deleted.

## Validation

- Full Core suite: **265 passed / 0 failed / 0 skipped**, including normalized validation, stacking, reserve/release/re-reserve/consume, manager approval, concurrent SQLite balance reservation, aggregate reporting, and separate earn/redeem refund reversals.
- Full App suite: **78 passed / 0 failed / 0 skipped**, including promotion/coupon administration and repository design-system contracts.
- Combined `WebViewPromotionTests` and `WebViewReportTests`: **11 passed / 0 failed / 0 skipped** in `us27-promotion-report-groups.trx`.
- `WebViewPromotionTests.Live_cart_applies_promotion_and_coupon_reserves_releases_then_consumes_once`: non-skipped real WebView pass after the final checkout recalculation gate in `us27-checkout-gate-final2.trx`, including invalid coupon feedback, automatic promotion, combinable coupon, checkout release/re-reserve, paid consumption, and derived usage.
- `WebViewFnbRoadmapTests.Loyalty_item_count_policy_persists_and_earns_only_after_paid_order`: non-skipped real WebView pass in `us27-loyalty-earn-redeem-reverse-final.trx`, expanded to cover earn, explicit redemption, paid commit, and ledger reversal.
- `WebViewCommercialSafetyTests.Paid_order_can_be_partially_refunded_and_cash_ledger_explains_the_reversal`: non-skipped real WebView pass in `us27-refund-reversal-final.trx` for correction/reversal flow.
- Final combined acceptance run completed **2 passed / 1 failed / 0 skipped**: only the pre-existing cart-recovery banner timing in the expanded loyalty test failed. Its immediate isolated rerun passed **1/1** in `us27-loyalty-rerun-final.trx`. This is transparent diagnostic evidence, not a zero-failure release gate.
- Full WebView suite was not run because the change is scoped to promotions, checkout adjustments, loyalty, corrections, and reporting. Broader release validation remains governed by US-22.
