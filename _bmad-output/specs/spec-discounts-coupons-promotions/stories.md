# User Stories — Giảm giá, coupon, khuyến mãi và thành viên

## US-1 — Mở trung tâm giảm giá và xem trước tổng đơn

**Là thu ngân,** tôi muốn mở `Giảm giá & khuyến mãi` ngay trên đơn hàng, **để** xem và áp dụng các quyền lợi trước khi thanh toán.

### Acceptance criteria

- Action nằm gần phần tổng đơn và dùng component `Unpoly.Blazor.Shadcn`.
- Dialog/sheet hiển thị giảm theo %, giảm tiền, coupon, thành viên và khuyến mãi tự động.
- Preview luôn phân biệt gross subtotal, từng adjustment, discount total, net subtotal, VAT và grand total.
- Thay đổi cart/customer/adjustment tạo quote và payment snapshot key mới.
- Không được sửa adjustment khi có payment attempt `Pending`, `Unknown`, hoặc `Succeeded`.

## US-2 — Giảm giá thủ công theo phần trăm

**Là nhân viên có quyền,** tôi muốn chọn 10%, 20% hoặc nhập tỷ lệ, **để** giảm đúng tỷ lệ được phép.

### Acceptance criteria

- Chỉ nhận tỷ lệ lớn hơn 0 và không quá 100%.
- Preset chỉ hiện khi nằm trong giới hạn hiện tại của người dùng/store policy.
- Engine tính bằng decimal, làm tròn VND đúng một lần và phân bổ xác định xuống dòng đủ điều kiện.
- Không vượt discount limit; trường hợp vượt yêu cầu approval hợp lệ.
- Snapshot lưu requested rate, realized amount, actor/approver, role, reason và allocations.

## US-3 — Giảm giá thủ công theo số tiền

**Là nhân viên có quyền,** tôi muốn nhập số tiền giảm cố định, **để** xử lý ưu đãi theo quyết định của cửa hàng.

### Acceptance criteria

- Chỉ nhận số nguyên VND dương.
- Không vượt eligible amount hoặc làm line/order âm.
- Fixed discount được phân bổ proportional bằng largest remainder; tie dùng stable line ID.
- UI preview kết quả trước khi áp dụng.
- Add/change/remove đều kiểm tra quyền tại service và ghi audit before/after.

## US-4 — Phê duyệt giảm giá bởi quản lý

**Là thu ngân không đủ quyền hoặc vượt hạn mức,** tôi muốn nhờ quản lý duyệt đúng adjustment, **để** tiếp tục bán hàng mà không chia sẻ tài khoản.

### Acceptance criteria

- Approval yêu cầu quản lý xác thực cục bộ và nhập lý do.
- Người duyệt phải có `Discount.OverrideLimit`; self-approval bị chặn trừ khi policy cho phép.
- Approval chỉ áp dụng cho adjustment payload/hash đang chờ và hết hiệu lực nếu cart thay đổi.
- Không đổi active cashier session và không lưu password/PIN.
- Thành công/thất bại/throttle được audit mà không lộ credential.

## US-5 — Nhập và xác thực mã coupon

**Là thu ngân,** tôi muốn nhập mã coupon khách cung cấp, **để** hệ thống tự tính quyền lợi hợp lệ.

### Acceptance criteria

- Mã được trim/normalize và tra cứu không phân biệt hoa thường.
- Kiểm tra active window, store, minimum spend, sản phẩm/danh mục, customer/tier, total/per-customer usage và stacking.
- Invalid/expired/exhausted/ineligible không thay đổi tổng và có thông báo tiếng Việt.
- Initial scope chỉ cho một coupon/order; mã mới không âm thầm thay mã cũ.
- Receipt/order snapshot chỉ hiển thị masked code và rule/version cần kiểm toán.

## US-6 — Reserve và consume coupon an toàn

**Là chủ cửa hàng,** tôi muốn coupon không bị dùng hai lần khi retry hoặc cạnh tranh, **để** giới hạn chương trình luôn chính xác.

### Acceptance criteria

- Validation không consume; checkout tạo reservation có expiry và order/payment binding.
- Paid-order commit consume reservation atomically với order, payment và loyalty entries.
- Unique/idempotency constraints bảo đảm một order không consume cùng coupon hai lần.
- Failed/cancelled payment hoặc bỏ coupon release reservation chưa consume.
- Hai checkout tranh usage cuối chỉ có tối đa một lần consume thành công.
- Local-only mode không được tuyên bố đảm bảo global cross-device limit.

## US-7 — Tự động áp dụng chương trình khuyến mãi

**Là thu ngân,** tôi muốn hệ thống tự chọn promotion phù hợp, **để** không bỏ sót quyền lợi của khách.

### Acceptance criteria

- Hỗ trợ order/item/category % hoặc fixed, buy-X-get-Y/discount-Y và member-tier benefit.
- Dùng injected clock và store timezone cho start/end/day/time window.
- Trong stacking group không combinable, chọn highest benefit; tie theo priority rồi stable rule ID.
- Kết quả không phụ thuộc thứ tự rule từ store.
- UI hiển thị rule áp dụng và lý do rule xung đột/không đủ điều kiện.

## US-8 — Tra cứu và gắn khách hàng thành viên

**Là thu ngân,** tôi muốn tìm khách theo số điện thoại, **để** áp dụng hạng thành viên và xem điểm.

### Acceptance criteria

- Search yêu cầu phone fragment có ý nghĩa và quyền `Customers.Lookup`.
- Phone được normalize theo cấu hình quốc gia/cửa hàng và unique theo normalized form.
- Kết quả chỉ hiển thị name, masked phone, tier và available points cần thiết.
- Không cho enumerate customer directory qua tìm kiếm trống hoặc direct service trái phép.
- Attach/detach customer làm engine promotion/loyalty tính lại và ghi audit.

## US-9 — Dùng điểm thành viên

**Là khách hàng thành viên,** tôi muốn chủ động dùng một phần điểm khả dụng, **để** giảm số tiền của đơn hiện tại.

### Acceptance criteria

- Lookup tự preview available points và monetary benefit nhưng không tự spend.
- Redemption yêu cầu action rõ ràng, `Loyalty.Redeem`, minimum/step/cap và đủ balance.
- Redemption không làm eligible net subtotal âm và được phân bổ vào taxable lines.
- Reserve/commit/release dùng immutable ledger và idempotency key.
- Không cho overspend, double redeem hoặc sửa trực tiếp balance.

## US-10 — Tự động tích điểm sau thanh toán

**Là khách hàng thành viên,** tôi muốn điểm được tính và ghi có đúng sau mua hàng, **để** sử dụng ở lần sau.

### Acceptance criteria

- UI phân biệt rõ `Điểm sẽ tích` và `Dùng điểm`.
- Earn dựa trên eligible net spend sau discounts, loại trừ VAT trừ khi policy nói khác.
- Chỉ commit earn sau khi paid order/payment lưu thành công.
- Retry paid save không earn lần hai.
- Cancel/refund tạo reverse entry; không edit/delete ledger history.

## US-11 — Quản trị promotion, coupon và loyalty policy

**Là quản trị viên,** tôi muốn cấu hình chương trình mà không sửa mã nguồn, **để** vận hành chiến dịch có kiểm soát.

### Acceptance criteria

- Yêu cầu `Promotions.Manage` tại UI và service.
- Có draft, preview, activate/publish, pause và archive.
- Publish tạo immutable version; order lịch sử vẫn trỏ đúng version cũ.
- Cấu hình eligibility, benefit, cap, window/timezone, priority, stacking, usage/budget và loyalty conversion.
- Không hard-delete rule/version đã được lịch sử tham chiếu.
- Coupon batch có mã khó đoán; secret/high-value code không ghi plaintext vào log.

## US-12 — Snapshot hóa đơn, lịch sử và báo cáo giảm giá

**Là quản lý,** tôi muốn xem chính xác nguồn giảm giá của đơn, **để** kiểm toán doanh thu và ưu đãi.

### Acceptance criteria

- Paid order snapshot adjustments, allocations, customer-safe identity, coupon/promotion versions và approvals.
- Receipt/order detail hiển thị gross subtotal, discount breakdown phù hợp, VAT và grand total.
- Reprint không rerun promotion/coupon/loyalty engine.
- Reports tách manual, coupon, promotion, loyalty discount, net sales, VAT và payment collected.
- Legacy order migrate với discount 0 và không thay đổi historical totals.

## US-13 — Phục hồi lỗi và stale quote

**Là thu ngân,** tôi muốn hệ thống ngăn dùng giá cũ hoặc trừ quyền lợi sai khi có lỗi, **để** không thu nhầm tiền.

### Acceptance criteria

- Cart, VAT, customer, rule version hoặc adjustment thay đổi làm quote cũ stale.
- Trước external payment attempt, stale quote bị chặn và phải recalculate.
- Coupon race/expired reservation không được âm thầm bỏ discount sau khi bắt đầu thu tiền.
- Save failure không consume coupon, move points, mark paid, print hoặc clear cart.
- Restart restore reservation/quote còn hợp lệ; reservation hết hạn phải validate lại.
- Print failure sau paid save không chạy lại coupon hoặc loyalty entries.
