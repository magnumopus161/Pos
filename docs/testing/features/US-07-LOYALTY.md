# US-07 — Loyalty points and membership tiers

**Capability:** US-07 loyalty and membership tiers · **Applies to:** current development build (`src/Pos.Uno`) ·
**Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12 (not yet verified by an independent tester)

> Automated passes prove only the mapped slice; they do not replace a dry-run on a clean machine/profile/database. Use a
> dedicated UAT database and never real phone numbers or e-mail addresses.

## How to use this checklist

1. Use a dedicated UAT database/profile.
2. Run in this order: loyalty settings → create/attach customer → unpaid sale → paid sale → redeem points → history/ledger
   → restart/permission.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.
4. Points can be read in two places:
   - sales screen → **Thành viên** → search the phone → the dialog shows `… điểm`;
   - **Khách hàng** (`/customers`) → customer row → **Lịch sử** → **Sổ điểm thành viên**.

| App version/commit | Database/profile | Tester | Date/time |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Scope

- **Happy path:** configure earning, attach a customer, award points only after the order is paid, redeem points as a
  discount, read the ledger history.
- **Invalid/boundary:** wrong configuration, redemption below the minimum / off-step / above the balance, missing customer,
  missing reason for an adjustment or reversal.
- **Disabled/unavailable:** turning the customer module (US-06) off hides the member button and the customer sidebar entry
  and blocks writes on `/customers`.
- **Permission denial:** an account without customer or redemption rights cannot open, edit or redeem.
- **Restart/offline:** policy, customers, draft cart and the local points ledger survive a restart with no internet.
- **Failure/retry/recovery:** a double click or retry never awards or deducts twice, and reversing the same order does not
  duplicate the ledger.

Out of scope: real payment providers, real customer data, promotions beyond loyalty points, production/GA certification.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); open a shift if the sales
  screen requires one.
- At least one sellable product; otherwise create `Trà loyalty UAT-US07` as a cheap, active product.
- **Cài đặt → Tính năng tùy chọn**: enable **Bật module khách hàng (US-6)**, then **Lưu tính năng**. US-07 uses US-06
  customer profiles; without that module no member can be attached and no points can be redeemed.
- Full-rights test account: `CustomersManage`, `CustomersLookup`, `LoyaltyRedeem`, `PromotionsManage`, sales access and
  shift rights.
- Restricted test account: missing at least `CustomersManage` or `LoyaltyRedeem`.

## Test data

| Item | Value |
|---|---|
| Customer | `Khách loyalty UAT-US07` |
| Phone | `0900000707` |
| Initial tier | `Thành viên` |
| Product | `Trà loyalty UAT-US07` (or an equivalent synthetic item) |
| Earning configuration | `Cách tích điểm = Theo số ly/món`, `Điểm / ly, món = 7`, `Kỳ xét hạng = 90` |
| Redemption configuration | `VND / điểm = 1000`, `Đổi tối thiểu = 1`, `Bước đổi = 1`, `Đổi tối đa = 0` |
| Standard paid order | one item attached to phone `0900000707` |
| Expected after that order | `7 điểm` |
| Standard redemption | redeem `7 điểm` in the **Giảm giá & khuyến mãi** dialog |
| Manual adjustment | `+3 điểm`, reason `Bù điểm chăm sóc` |
| Reversal | reverse the first paid order, reason `Hoàn tiền đơn` |

## Screen flow

1. **Loyalty settings:** **Cài đặt** → card **Loyalty & tích điểm** → edit fields → **Lưu loyalty**.
2. **Quick customer attach:** sales screen → **Thành viên** → name/phone → **Tạo và gắn khách hàng** → **Đóng**.
3. **Full customer management:** **Khách hàng** → **Thêm khách hàng**, the list, and **Lịch sử**.
4. **Redeem:** sales screen → attach customer → add item → **Giảm giá & khuyến mãi** → **Đổi điểm thành viên** →
   **Đổi điểm**.
5. **Read the points ledger:** **Khách hàng** → search → **Lịch sử** → **Sổ điểm thành viên**.

## Cases

| ID | Purpose | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US07-01 | Configure earning | Save `Theo số ly/món`, `7` points per item, `90`-day tier period; reopen settings. | Values persisted, success notice, no other setting changed. | RETEST REQUIRED | Automated `LoyaltyPricingPromotionRegression` 7/7 on 2026-09-25; later store changes make a retest necessary. |
| US07-02 | Attach an existing customer | Sales screen → **Thành viên** → search `0900000707` → attach. | Member panel shows the customer and current points; cart totals unchanged. | RETEST REQUIRED | Historical automated coverage only. |
| US07-03 | No points before payment | Attach customer, add item, leave the cart unpaid. | Points balance unchanged; no ledger row. | RETEST REQUIRED | — |
| US07-04 | Points after payment | Complete a cash sale for the standard order, then read the points in both places. | `7 điểm` exactly once; ledger row with the order reference. | RETEST REQUIRED | — |
| US07-05 | Redeem points | Add item, attach customer, **Giảm giá & khuyến mãi** → redeem `7` points. | Discount equals `7 × 1000`; balance drops by 7 after payment; ledger shows the redemption. | RETEST REQUIRED | — |
| US07-06 | Redemption boundaries | Try below the minimum, off-step, above the balance, and with no customer attached. | Field-local error; nothing applied; cart totals unchanged. | RETEST REQUIRED | — |
| US07-07 | Manual adjustment | Adjust `+3` with reason `Bù điểm chăm sóc`. | Balance `+3`, reason stored, ledger row with the operator. | RETEST REQUIRED | — |
| US07-08 | Reversal | Reverse the first paid order with reason `Hoàn tiền đơn`. | Points removed once, ledger shows the reversal, no duplicate. | RETEST REQUIRED | — |
| US07-09 | Customer module off | Disable US-06, save, check the member button, the sidebar entry and `/customers`. | Member button and customer navigation hidden; `/customers` refuses writes; existing data kept. | RETEST REQUIRED | — |
| US07-10 | Permission denial | Sign in with the restricted account. | No customer navigation, direct route denied, no redemption action available. | RETEST REQUIRED | — |
| US07-11 | Restart/offline | Restart with no network. | Settings, customers, draft cart and points ledger restored; no double award. | RETEST REQUIRED | — |
| US07-12 | Double submit | Double-click the payment confirm and the redemption button. | One order, one award/redemption row. | RETEST REQUIRED | — |

## Related impact

- The customer profile shows the new points balance and the tier; the history panel must list every earn, redemption,
  adjustment and reversal with its reason and operator.
- Promotion/coupon and checkout discounts read the redeemed amount, so a paid order's total must match the receipt.
- Turning US-06 off hides loyalty screens but keeps the points ledger intact.

## Cleanup

Delete or archive the synthetic customer and product on the disposable profile, revert the loyalty settings to their
previous values and close the test shift. Never delete points-ledger rows; they are immutable.

## Automated test mapping

- Real app: `tests/Pos.E2E.Tests/Uno/UnoDiscountsPromotionsLoyaltyTests.cs` plus the customer tests, run with
  `POS_RUN_UNO_E2E=1`. Unset skips them; a skipped test is **NOT RUN**.
- Core: loyalty earning, redemption and reversal contracts in `tests/Pos.Core.Tests`.
- LAN drafts create the redemption reservation atomically on the Server with the saved bill and use current Server
  policy/balance; a Client with a stale snapshot is refused rather than trusting local numbers.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No independent clean-machine dry-run has been recorded. Points are local to the shop database; there is no cross-shop or
cloud loyalty, and the LAN loyalty path is automated-only (no physical two-device run).
