---
id: SPEC-discounts-coupons-promotions
companions:
  - stories.md
sources:
  - src/Pos.Core/Cart.cs
  - src/Pos.Core/Order.cs
  - src/Pos.Core/Authentication.cs
  - src/Pos.App/Components/Pages/OrderScreen.razor
  - src/Pos.App/Components/Pages/Checkout.razor
  - src/Pos.Data/SqliteOrderStore.cs
---

> **Canonical contract.** SPEC này và các tệp trong `companions:` là hợp đồng đầy đủ để triển khai, kiểm thử và xác nhận tính năng giảm giá, coupon, khuyến mãi và thành viên/tích điểm.

# Áp dụng giảm giá, coupon và chương trình khuyến mãi

## Why

Cửa hàng cần áp dụng giảm giá theo phần trăm hoặc số tiền, xác thực coupon, tự động tính chương trình khuyến mãi phù hợp và nhận diện khách hàng thành viên ngay trên đơn hàng. Mọi điều chỉnh phải tính đúng số nguyên VND, không làm tổng âm, không bị áp dụng lặp, tuân thủ quyền hạn, lưu được lý do/người duyệt và trở thành snapshot bất biến khi đơn được thanh toán.

## Current-state gap

`Cart` hiện chỉ cộng giá món/tùy chọn/combo rồi tính VAT; `Order` chỉ snapshot subtotal, VAT và total. Chưa có discount adjustment, promotion rule, coupon lifecycle, customer/member store, loyalty ledger, giới hạn giảm giá, phê duyệt quản lý, quy tắc cộng dồn, phân bổ giảm giá xuống dòng hàng, hoặc audit. `Cart.PaymentSnapshotKey()` cũng chưa bao gồm khách hàng và điều chỉnh giá. Vì vậy không thể thêm giảm giá an toàn chỉ bằng một trường số tiền trên UI.

## Terminology

- **Manual discount:** giảm giá do nhân viên chủ động nhập theo phần trăm hoặc số tiền.
- **Coupon:** mã có điều kiện, thời hạn và giới hạn sử dụng; chỉ có hiệu lực sau khi được engine xác thực.
- **Promotion:** quy tắc khuyến mãi được cấu hình trước và engine tự đánh giá từ nội dung đơn, thời gian và khách hàng.
- **Loyalty earning:** điểm được ghi có sau khi đơn đã thanh toán.
- **Loyalty redemption:** khách chủ động dùng điểm để giảm số tiền phải trả; không phải phương thức thanh toán và không được tự tiêu điểm chỉ vì đã tìm thấy khách hàng.
- **Price adjustment:** snapshot dương biểu thị số tiền giảm, gắn với order hoặc line và có nguồn `Manual`, `Coupon`, `Promotion`, hoặc `Loyalty`.

## Capabilities

### CAP-1 — Mở công cụ giảm giá ngay trên đơn hàng

- **intent:** Thu ngân tìm được nút `Giảm giá & khuyến mãi` trên màn hình đơn hàng trước khi thanh toán.
- **success:** Màn hình hiển thị giảm theo phần trăm, giảm số tiền, nhập coupon, khách hàng thành viên, khuyến mãi tự động đang áp dụng và tổng tạm tính sau điều chỉnh. Các hành động không được phép bị ẩn hoặc vô hiệu, nhưng service vẫn phải kiểm tra quyền.

### CAP-2 — Giảm giá thủ công theo phần trăm

- **intent:** Người có quyền chọn tỷ lệ có sẵn như 10%, 20% hoặc nhập tỷ lệ được phép.
- **success:** Tỷ lệ lớn hơn 0, không vượt 100% và không vượt giới hạn của role/store. Engine tính trên tập dòng đủ điều kiện, làm tròn số nguyên VND một lần theo quy tắc tài chính, hiển thị preview trước khi áp dụng và lưu tỷ lệ, số tiền thực tế, lý do cùng người áp dụng/phê duyệt.

### CAP-3 — Giảm giá thủ công theo số tiền

- **intent:** Người có quyền nhập số tiền VND cần giảm.
- **success:** Chỉ nhận số nguyên VND dương; không vượt giá trị đủ điều kiện hoặc giới hạn quyền. Giảm giá được phân bổ xác định xuống các dòng đủ điều kiện và tổng đơn không âm. Thay đổi hoặc xóa giảm giá đều ghi audit.

### CAP-4 — Xác thực và áp dụng coupon

- **intent:** Thu ngân nhập mã khách cung cấp và hệ thống tự tính lại giá khi mã hợp lệ.
- **success:** Coupon được chuẩn hóa, tra cứu không phân biệt hoa/thường, kiểm tra trạng thái, thời gian, cửa hàng, minimum spend, sản phẩm/danh mục, khách hàng/tier, usage limit, per-customer limit và khả năng cộng dồn. Mã không hợp lệ không thay đổi tổng. Việc consume coupon diễn ra atomically khi đơn được lưu `Paid`, chống dùng lặp khi nhấn lại hoặc retry.

### CAP-5 — Tự động áp dụng chương trình khuyến mãi

- **intent:** Khi giỏ hàng, thời gian hoặc khách hàng thay đổi, POS tự đánh giá chương trình phù hợp.
- **success:** Phiên bản đầu hỗ trợ promotion theo % hoặc số tiền cho order/item/category, mua X tặng Y/giảm Y và ưu đãi theo hạng thành viên. Engine chọn kết quả có lợi nhất trong mỗi stacking group theo quy tắc xác định; không phụ thuộc thứ tự tải dữ liệu. UI giải thích chương trình nào được áp dụng và điều kiện nào còn thiếu.

### CAP-6 — Tra cứu khách hàng thành viên

- **intent:** Thu ngân chọn `Khách hàng`, tìm theo số điện thoại và gắn đúng khách vào đơn.
- **success:** Số điện thoại được chuẩn hóa; kết quả chỉ hiển thị dữ liệu cần thiết như tên, số điện thoại che bớt, hạng và số điểm khả dụng. Gắn/bỏ khách khiến promotion và điểm được tính lại. Không được lộ toàn bộ danh sách khách qua tìm kiếm trống hoặc truy cập service trái phép.

### CAP-7 — Tích và dùng điểm

- **intent:** Thành viên được ghi nhận điểm từ giao dịch và có thể dùng điểm khi đồng ý.
- **success:** POS tự hiển thị điểm có thể tích/dùng sau khi gắn khách, nhưng không tự tiêu điểm. Thu ngân nhập/chọn số điểm dùng trong giới hạn cấu hình, số dư khả dụng và giá trị đơn. Ledger reserve/commit/release bảo đảm retry không trừ hai lần. Điểm tích chỉ được ghi có sau khi order/payment đã lưu thành công; hủy/hoàn tiền tạo bút toán đảo, không sửa/xóa lịch sử.

### CAP-8 — Phân quyền và phê duyệt quản lý

- **intent:** Thu ngân thường không tự ý giảm giá ngoài quyền được cấp.
- **success:** `Discount.Apply` cho phép giảm trong giới hạn role; `Discount.OverrideLimit` cho phép phê duyệt vượt giới hạn; `Promotions.Manage` quản lý campaign/coupon; `Customers.Lookup` tra cứu thành viên; `Loyalty.Redeem` dùng điểm. Nếu người hiện tại thiếu quyền, luồng phê duyệt yêu cầu quản lý xác thực cục bộ, nhập lý do và chỉ cấp phép cho đúng adjustment đang chờ, không thay đổi phiên đăng nhập của thu ngân.

### CAP-9 — Snapshot, thanh toán, hóa đơn và lịch sử

- **intent:** Giá đã giảm được giữ nguyên và giải thích được sau khi thanh toán.
- **success:** Order snapshot từng adjustment, allocation, coupon/promotion version, customer-safe snapshot và approval. Payment session dùng grand total sau giảm; thay đổi khách hàng hoặc adjustment làm thay đổi payment snapshot. Không cho thay đổi giá sau khi có payment attempt `Pending`, `Unknown`, hoặc `Succeeded`. Hóa đơn/lịch sử hiển thị subtotal trước giảm, từng nhóm giảm phù hợp, VAT và số phải trả cuối.

### CAP-10 — Quản trị chương trình

- **intent:** Quản trị viên cấu hình promotion/coupon/loyalty mà không sửa mã nguồn.
- **success:** Có thể tạo draft, preview, activate, pause và archive; cấu hình thời gian theo timezone cửa hàng, phạm vi áp dụng, benefit, priority, stacking group, budget/usage limits và giới hạn role. Rule đang được order lịch sử tham chiếu không bị hard-delete. Publish từ draft tạo version bất biến mới.

## Pricing pipeline and arithmetic

### Required calculation order

1. Snapshot catalog price, options, combo components and quantity into cart quote inputs.
2. Compute `gross subtotal` from line totals before discounts.
3. Evaluate item/category promotions and allocate their benefits.
4. Evaluate order-level automatic promotions.
5. Validate and apply coupon according to stacking rules.
6. Apply authorized manual discount.
7. Apply explicitly requested loyalty redemption.
8. Compute `discount total = sum(adjustment allocations)`.
9. Compute taxable base from net line amounts, then VAT.
10. Compute `grand total = net subtotal + VAT`; payment uses this exact total.

For the current single-VAT-rate model:

- `net line = max(gross line - allocated discounts, 0)`.
- `net subtotal = sum(net line)`.
- `VAT = Vat.On(net subtotal, snapshotted rate)`.
- `grand total = net subtotal + VAT`.

Future mixed VAT rates must allocate each adjustment to eligible lines first and calculate tax per tax class. No implementation may subtract an order discount only after VAT because that makes tax and receipt allocation ambiguous.

### Money and rounding

- All persisted values are integer VND represented by a decimal/integer-safe type; reject fractional VND, `NaN`, infinity and negative amounts.
- Percentage math uses decimal arithmetic and rounds once with the existing application/VAT rounding convention.
- Order-level fixed discounts are allocated proportionally by eligible gross line value using deterministic largest-remainder allocation; ties resolve by stable line ID.
- Sum of allocations must exactly equal adjustment amount.
- A line's cumulative discounts cannot exceed its gross value; grand total cannot be negative.
- Recalculation must be deterministic for identical cart, customer, clock, rule versions and coupon state.

## Eligibility and stacking rules

- Every adjustment declares eligible products/categories, excluded products/categories and whether option/combo surcharges are eligible.
- Archived/unavailable rules cannot be newly applied; an already-paid order retains its snapshot.
- Each promotion/coupon has `stacking group`, `combinable` flag, priority and optional maximum benefit.
- Within one non-combinable stacking group, choose the valid candidate with the highest customer benefit; ties resolve by higher priority, then stable rule ID.
- A coupon never silently replaces another entered coupon. Initial scope allows at most one coupon per order.
- Initial scope allows at most one manual order discount. Automatic promotions can coexist only when all selected rules permit it.
- Manual discount and coupon do not stack unless store policy explicitly permits that pair.
- Loyalty redemption is applied after promotional/manual benefits and cannot reduce eligible net subtotal below zero.
- The engine returns applied rules plus rejected candidates and machine-readable reasons so UI and tests can explain outcomes.

## Coupon lifecycle

`Draft -> Active -> Paused -> Archived`

Usage lifecycle: `Validated -> Reserved -> Consumed | Released`

- Validation alone does not consume usage.
- A reservation is bound to coupon ID/version, normalized code hash, order/payment session, customer when required, cashier/work session and expiry.
- Saving paid order, consuming the coupon reservation and committing loyalty entries occur in one local SQLite transaction.
- Save retry uses stable idempotency keys and returns the existing consumption rather than incrementing usage again.
- Cart change, coupon removal, payment cancellation or reservation expiry releases an unconsumed reservation.
- Failed payment does not consume coupon.
- Refund/cancel after payment does not automatically make a single-use coupon reusable; restoration follows explicit campaign policy and creates audit history.
- Coupon codes must not be written to broad diagnostic logs; UI/receipt may show a masked code.

## Promotion rule contract

A versioned promotion contains concepts equivalent to:

- identity, display name, internal description, status and version;
- store timezone, start/end instant, days/time windows;
- customer/tier eligibility and optional minimum spend/quantity;
- included/excluded product and category IDs;
- action type: order/item/category percentage, order/item fixed amount, quantity/buy-X-get-Y, or member-tier benefit;
- value, cap, priority, stacking group and combinability;
- overall and per-customer usage/budget limits;
- created/published/archived actor and timestamps.

Rules are data, not executable scripts. No arbitrary expressions or code are accepted. Evaluation uses an injected clock and explicit store timezone for deterministic boundary tests.

## Customer and loyalty contract

Introduce concepts equivalent to:

- `Customer`: ID, normalized unique phone, display name, status, tier ID, created/updated timestamps.
- `CustomerSnapshot`: ID, display name, masked phone and tier at sale time; do not duplicate unnecessary personal data into order history.
- `LoyaltyAccount`: customer ID, program/version and derived available balance.
- `LoyaltyLedgerEntry`: ID, customer ID, order ID, type (`Earn`, `Reserve`, `Redeem`, `Release`, `Reverse`, `Adjust`), signed points, monetary value when applicable, idempotency key, actor, work session, reason and timestamp.
- `LoyaltyPolicy`: earn ratio, redemption ratio, minimum/step/maximum redemption, eligible net spend, expiry policy and tier rules.

Rules:

- Balance is derived from immutable ledger entries, not a freely editable counter.
- Phone normalization follows configured country/store rules and uniqueness is enforced on normalized form.
- Redemption requires explicit customer consent/action and `Loyalty.Redeem`; automatic lookup only previews available points and eligible benefit.
- Points cannot be negative, overspent, transferred or redeemed twice.
- Earn is based on configured eligible net spend after discounts and excludes VAT unless policy explicitly states otherwise.
- Manual point adjustment requires `Promotions.Manage`, a reason and audit entry.
- Personal data access is least-privilege; exports/logs must mask phone data unless specifically authorized.

## Domain and persistence contract

Introduce concepts equivalent to:

- `PricingQuote`: cart snapshot key, rule-set version, customer ID, gross subtotal, adjustments, discount total, net subtotal, tax and grand total.
- `PriceAdjustment`: ID, source/type, rule/coupon/version, label, requested percentage/amount, realized amount, eligibility snapshot, actor/approver/reason and line allocations.
- `AdjustmentAllocation`: adjustment ID, stable cart/order line ID, amount and taxable-base effect.
- `Coupon`, `CouponVersion`, `CouponReservation`, `CouponConsumption`.
- `Promotion`, immutable `PromotionVersion` and usage counters derived from reservations/consumptions.
- `Customer`, `CustomerTier`, `LoyaltyPolicy`, `LoyaltyLedgerEntry`.
- `DiscountAuditEvent`: actor, approver, role, work session, action, before/after quote hash, reason and timestamp.

Persistence requirements:

- Quote evaluation is pure; stores own concurrency, reservations and commits.
- Paid-order save atomically stores immutable adjustment/customer snapshots, consumes coupon reservation and commits loyalty redeem/earn entries.
- Unique constraints cover normalized active coupon code, consumption `(coupon, order)`, ledger idempotency key and one active reservation per coupon/order intent as applicable.
- Use optimistic concurrency/version checks for coupon limits, loyalty balance and campaign budgets.
- No network call, manager credential prompt or external integration may hold an SQLite transaction open.
- Historical order totals are never recalculated from current promotion, coupon, customer tier or loyalty policy.
- Legacy orders migrate with `DiscountTotal = 0`, no adjustments and unchanged subtotal/tax/total.

## Authorization and approval

- Viewing/applying automatic eligible promotions during sale requires `Sales.Access`; completing the adjusted order still requires `Sales.Checkout`.
- Creating/removing a manual discount requires `Discount.Apply` and server/service-side limit checks.
- Exceeding amount/percentage/category constraints requires a one-operation approval by a different active user with `Discount.OverrideLimit`; self-approval is rejected unless store policy explicitly allows it.
- Coupon entry requires `Sales.Access`; campaign policy, not UI visibility, decides eligibility. Manual bypass of coupon conditions requires `Discount.OverrideLimit` and must create a distinct override snapshot.
- Customer search requires `Customers.Lookup`; point redemption requires `Loyalty.Redeem`.
- Promotion/coupon/loyalty configuration and manual point adjustment require `Promotions.Manage`.
- Supervisor approval verifies credentials through the authentication service, is throttled like login, records only user ID/role snapshot, and never stores password/PIN or swaps the cashier's active session.
- UI gating is not authorization; all mutation/query stores fail closed.

## UI contract

- Continue using `Unpoly.Blazor.Shadcn`; do not use native HTML controls when a library component exists.
- Preserve compact density, responsive behavior and flat/no-shadow visual style.
- `OrderScreen` exposes one clear `Giảm giá & khuyến mãi` action near totals, with active adjustment count/amount.
- Use component-based dialog/sheet and tabs or sections for `Giảm theo %`, `Giảm tiền`, `Mã coupon`, and `Khách hàng thành viên`.
- Provide presets such as 10% and 20% only when they are within the current user's configured limit; custom Input remains validated.
- Always show preview: gross subtotal, each adjustment, discount total, VAT and final amount.
- Coupon state shows validating, valid, invalid, expired, exhausted, customer-required and conflict messages in Vietnamese.
- Customer search requires a meaningful phone fragment; result rows show masked phone, tier and point balance.
- Loyalty UI distinguishes `Điểm sẽ tích` from `Dùng điểm`; redemption is explicit and reversible before payment.
- Unauthorized manual discount opens the supervisor approval flow rather than silently applying or only hiding the action.
- Checkout and payment summary use the immutable quoted grand total; any stale quote requires return to order and recalculation.

## Audit and reporting

Record at minimum:

- add/change/remove manual discount;
- coupon validate/reserve/release/consume and override;
- automatic promotion selection with rule/version;
- attach/detach customer;
- loyalty reserve/redeem/earn/release/reverse/manual adjustment;
- approval success/failure without credential content;
- affected order/cart quote, actor, approver, role, work session, timestamp, reason and before/after amount.

Reports must distinguish gross sales, promotion discounts, manual discounts, coupon discounts, loyalty redemption, net sales, VAT and collected payment. Discount must never be inferred by subtracting payment from gross because split/over-tendered payments and change are separate concepts.

## Failure and recovery rules

- **Invalid/expired/exhausted coupon:** keep cart unchanged and explain the reason without leaking campaign internals.
- **Coupon race at checkout:** fail paid-order commit, preserve payment safety, refresh coupon/quote and require cashier action; never silently remove the discount after money collection begins.
- **Stale quote:** if cart, price, VAT, customer, rule version or adjustments change, invalidate payment session before any external attempt; pending/unknown/succeeded attempts block repricing.
- **Approval failure/timeout:** do not apply adjustment and do not change active cashier identity.
- **Loyalty insufficient balance:** do not partially redeem unless policy/UI explicitly asks for a lower amount.
- **Save failure:** no coupon consumption, point movement, payment, print or cart clear.
- **Print failure after paid save:** financial/discount/loyalty snapshots remain committed; reprint does not rerun rules or ledger entries.
- **App restart:** restore cart quote/reservations where valid; expired reservation requires revalidation.
- **Clock/timezone boundary:** server/store clock and configured timezone decide eligibility; UI device formatting cannot extend validity.

## Privacy and security

- Store only customer data needed for POS operations; protect database using the application's local data security model.
- Never log manager credentials, full coupon batches, full phone lists or sensitive customer notes.
- Coupon generation uses cryptographically strong randomness and stores a hash for high-value/single-use codes when plaintext lookup is not operationally required.
- Rate-limit coupon guessing, customer phone lookup and manager approval attempts.
- Audit records are append-only to normal application flows.

## Constraints

- Must support Windows MAUI/WebView2 and local SQLite operation.
- Core calculation, local coupon validation, customer lookup and loyalty ledger must work offline.
- Cross-device/global usage limits cannot be guaranteed offline without a configured synchronization authority; UI/configuration must not claim global enforcement when running local-only.
- All customer-facing and cashier-facing text is Vietnamese.
- Existing multi-method payment, receipt/e-invoice and configurable-menu contracts remain authoritative where they intersect this SPEC.

## Non-goals

- Cloud CRM, omnichannel customer identity or cross-store real-time loyalty synchronization in the initial local release.
- Gift cards, prepaid balance, cashback wallet, employee pricing, tips or referral marketing.
- Arbitrary campaign scripting, AI-selected pricing, dynamic surge pricing or individualized secret prices.
- Full refund allocation/refund-to-points UX; this SPEC only requires immutable reversal primitives so a later refund feature is safe.
- Marketing SMS/email campaigns or customer consent management beyond operational POS lookup.
- Jurisdiction-specific tax certification; discount/VAT treatment must receive final review from accounting/tax experts before production deployment.

## Acceptance scenarios

1. An authorized cashier applies 10% to an eligible 100.000đ net-before-VAT basket; UI previews the exact discount, recomputed VAT and final total before payment.
2. A fixed 30.000đ discount against only 20.000đ eligible value is rejected or capped only when policy explicitly allows capping; it never makes a line/order negative.
3. A normal cashier without `Discount.Apply` cannot mutate discount through UI or direct store calls; a manager can approve one exact adjustment with a reason without replacing the cashier session.
4. Entering a valid case-insensitive coupon applies its snapshotted rule once; an invalid, expired, exhausted or ineligible code leaves totals unchanged and explains the failure.
5. Two concurrent attempts to consume the final coupon usage result in at most one successful consumption.
6. A failed payment does not consume the coupon or redeem points; retrying the paid-order save cannot consume/redeem twice.
7. Adding/removing/changing a cart item, customer or discount invalidates the old quote and payment snapshot.
8. If a payment attempt is pending, unknown or succeeded, the app blocks adding/removing discounts and instructs the cashier to resolve payment first.
9. Two conflicting automatic promotions select the highest valid benefit deterministically; the UI explains the selected and rejected promotion.
10. Customer lookup by normalized phone returns a masked matching member and recalculates tier promotions without exposing a full customer directory.
11. Attaching a member previews available points and points-to-earn but does not spend points until the cashier/customer explicitly chooses redemption.
12. Loyalty redemption reserves and commits once with the paid order; cancellation before payment releases it; refund reversal creates ledger entries instead of editing history.
13. Receipt and order detail show gross subtotal, discount breakdown, VAT and grand total from the paid snapshot; reprint remains identical after campaigns change.
14. Legacy orders remain readable with zero discount and unchanged historical totals.
15. Reports can separately aggregate manual, coupon, promotion and loyalty discounts without deriving them from payment amounts.

## Success signal

An authorized employee can apply percentage/fixed discounts, validate coupons, receive deterministic automatic promotions and serve members with safe point earning/redemption; unauthorized discounts fail closed; payment always uses the snapshotted post-discount total; and every financial adjustment remains explainable, immutable and auditable after checkout.

## Assumptions

- “Điểm tích lũy tự động áp dụng” means member eligibility and points-to-earn are calculated automatically after customer lookup; spending existing points requires explicit consent/action and must never happen silently.
- Initial deployment is one local SQLite store. Multi-device/global coupon or loyalty limits require a later synchronization service.
- Store management supplies discount limits, promotion stacking policy, coupon inventory, loyalty conversion policy and final VAT/accounting treatment.
- Percentage presets such as 10% and 20% are configuration/UI conveniences, not hard-coded authorization limits.
