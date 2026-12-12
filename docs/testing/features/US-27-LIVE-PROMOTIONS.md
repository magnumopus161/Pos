# US-27 — Promotions, coupons and live loyalty

**Capability:** US-27 promotions, coupons and live loyalty · **Applies to:** current development build (`src/Pos.Uno`) ·
**Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12 (not yet verified by an independent tester)

> Manual UAT for configuring and applying promotions, coupons and loyalty redemption during a sale.

## How to use this checklist

1. Fill in the run header; use a dedicated UAT database/profile.
2. Run `US27-01` onwards in order; a failure stops the dependent cases.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.
4. Record evidence on the case row; an automated pass does not replace manual UAT.

| App version/commit | Database/profile | Tester | Date/time |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Scope

- **Khuyến mãi** (`/promotions`): create/edit and enable/disable promotions and coupons. The current build stores the active
  flag directly — there is no publish step and no reason field.
- **Khách hàng** (`/customers`): create a loyalty customer when a case needs one.
- Sales screen: cart, attach customer, enter a coupon, redeem points, cancel/retry/pay.
- **Lịch sử** (`/history`): paid/cancel/reversal rows, receipt and audit.

Out of scope: production marketing campaigns, real SMS/e-mail sending, external provider integrations, production
e-invoice and any GA claim.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); separate, backed-up test
  profile/database.
- A manager account with `PromotionsManage`, `SalesAccess`, `CustomersManage` (to create customers) and refund/cancel rights
  for the reversal case.
- A cashier account **without** `PromotionsManage` for the denial case.
- An open shift and at least two active products.
- Record app version, schema, commit and start time; never capture secrets, real contact details or internal endpoints.

## Test data

| Item | Value |
|---|---|
| Product A | `Trà promo UAT-US27`, `50.000 ₫` |
| Product B | `Bánh promo UAT-US27`, `30.000 ₫` |
| Loyalty customer | `Khách loyalty UAT-27`, synthetic phone `0900002727`, enough points to redeem `10` |
| Fixed coupon | code `UAT27-10K`, `10.000 ₫` off, limit 1 per order and 1 per customer where the UI supports it |
| Bill promotion | rule `UAT27-BILL10`, `10%` off the whole bill when subtotal ≥ `80.000 ₫` |
| Second bill promotion | rule `UAT27-BILL5`, `5%` off the bill when subtotal ≥ `80.000 ₫`, used for the priority/stacking case |
| Loyalty redemption | redeem `5` points (or the smallest allowed), recording the current policy rate |

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US27-01 | Happy path — fixed coupon | **Khuyến mãi** → **Thêm coupon** → `UAT27-10K`, display name, type **Số tiền cố định**, value `10.000`, limits as above, save. | Coupon saved and enabled; validation rejects an empty or duplicate code. | RETEST REQUIRED | — |
| US27-02 | Happy path — 10% bill promotion | **Thêm promotion** → `UAT27-BILL10`, type **Theo phần trăm**, value `10`, minimum `80.000 ₫`, save and enable. | Promotion listed as active with the minimum attached. | RETEST REQUIRED | — |
| US27-03 | Coupon and promotion apply live | Cart: 1 × product A + 1 × product B (`80.000 ₫`), enter `UAT27-10K`, attach the loyalty customer. | Percentage promotion applies to the bill, the coupon deducts `10.000 ₫`, totals update as each is applied, and the cart shows both lines separately. | RETEST REQUIRED | — |
| US27-04 | Loyalty redeem and calculation order | In the same cart redeem `5` points without paying, recording totals before/after. | Redemption reduces the total by the policy rate, is capped by the balance, and is shown as its own line. | RETEST REQUIRED | — |
| US27-05 | Consume on payment, receipt and history | Pay cash, note the order code, then open `/history` and the receipt. | Coupon and promotion are consumed, the paid order and receipt show each discount line and the final total, and history matches. | RETEST REQUIRED | — |
| US27-06 | Release when cancelled before payment | New cart with product A, apply a coupon and redeem points, then cancel the cart. | Coupon returns to available, points are refunded to the balance, nothing is marked consumed. | RETEST REQUIRED | — |
| US27-07 | Reversal after payment | From `/history` open the paid order and run void/refund/reversal with the right permission. | Discounts and points are reversed once, the customer ledger and coupon state reflect it, and the audit names the operator. | RETEST REQUIRED | — |
| US27-08 | Invalid/boundary | Try: coupon code empty or shorter than 3 characters; duplicate `UAT27-10K`; negative value; percentage above 100; minimum above the cart; expired window; exhausted usage limit. | Field-local or cart-level error per attempt; totals unchanged; nothing consumed. | RETEST REQUIRED | — |
| US27-09 | Stacking and exclusion | Create `UAT27-BILL5` (`5%`, minimum `80.000 ₫`) in the same group with stacking off, then enable stacking. | With stacking off only the higher-priority rule applies; with stacking on both apply in a defined order; the cart never double-counts. | RETEST REQUIRED | — |
| US27-10 | Permission denial | Sign in as the cashier without `PromotionsManage`; check navigation, the direct `/promotions` route and a submit action. | No promotions navigation, direct route denied, no mutation. | RETEST REQUIRED | — |
| US27-14 | Disabled/unavailable | Disable the promotions feature toggle (and the loyalty module for the redemption part), save, then reopen the sales screen and `/promotions`. | Coupon/redeem controls hidden, `/promotions` refuses writes, existing rules kept; the cart still sells at full price. | RETEST REQUIRED | — |
| US27-11 | Restart/offline | With active rules and one paid order, close the app completely, reopen with no network. | Rules, coupon state and totals restored; no duplicated revenue or discount. | RETEST REQUIRED | — |
| US27-12 | Failure/retry/recovery — idempotency | Double-click apply-coupon/redeem/pay, and retry payment after a safe failure. | One consumption per coupon and one points movement; no duplicate order or discount line. | RETEST REQUIRED | — |
| US27-13 | LAN Client draft uses Server discounts | From a LAN Client save a draft under a Server price book, apply promotion/coupon and attach a customer, then compare with the Server. | Discounts are Server-computed and consistent; a stale Client snapshot is refused instead of applying local rules. | RETEST REQUIRED | Automated two-process coverage only. |

## Related impact

- **Receipt/history:** separate bill promotion, coupon, loyalty redemption, VAT/service charge (when enabled) and the final
  total. Item-scoped promotions have no UI in this build.
- **Report/cash:** net/gross revenue, discount summary and cash received/change must match the paid orders; a retry never
  duplicates them.
- **Stock/recipes:** the paid order deducts stock once; a cancellation before payment deducts nothing.
- **Loyalty and coupons:** a reservation created during the sale must be consumed on payment and released on cancellation;
  the LAN path binds the release to the owning actor and shift.
- **Audit:** records actor, action, rule/coupon code and a safe summary.

## Cleanup

Disable or archive the UAT rules and coupons, restore the customer to its baseline points, restore the previous toggle
state, and close the test shift. Never edit points-ledger rows directly.

## Automated test mapping

- Real app: `tests/Pos.E2E.Tests/Uno/UnoDiscountsPromotionsLoyaltyTests.cs` (plus the checkout tests for totals), run with
  `POS_RUN_UNO_E2E=1`; a skipped test is **NOT RUN**.
- Core: `tests/Pos.Core.Tests` — promotion priority, stacking, coupon lifecycle, redemption caps and reversal.
- The LAN path creates promotions/coupons/loyalty reservations on the Server; automated only, no physical two-device run.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No independent clean-machine dry-run, no production marketing channel, and no item-scoped promotion UI. Over-maximum LAN
redemption is unsupported and fails closed.
