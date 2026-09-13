# US-33 — Bán hàng, checkout, đơn hàng, lịch sử và in hóa đơn

**Capability:** US-33 — Counter sales/payment/order history/receipt foundation · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Bổ sung từ các test sales/cart/checkout/history/receipt hiện có. Các provider production, reconciliation và HĐĐT legal gate vẫn nằm ở US-19/US-25.
>
> **RETEST REQUIRED — 2026-09-11:** search sản phẩm, đơn hàng, lịch sử và thành viên đã chuyển sang debounce tự cập nhật; tra cứu thành viên không còn nút **Tìm**. Test lại khớp/không khớp/xóa query, pagination reset và gắn đúng khách hàng.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US33-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử `/`, `/checkout`, `/orders`, `/history`, receipt/reprint, cart line note, product search/category, cash/manual QR/card/wallet/split payment, payment-session recovery và immutable paid-order snapshots. Ngoài phạm vi: table bill operations US-02, financial corrections US-16, cash ledger full US-17.

## Điều kiện tiên quyết

- Hoàn tất [US-00](US-00-STARTUP-AUTH-SESSION-SHIFT.md) và [US-32](US-32-MENU-CATALOG-OPTIONS-COMBOS-VAT.md).
- Có cashier/manager/admin test account; mở ca với opening cash hợp lệ.
- Nếu test printer, dùng preview/loopback hoặc thiết bị đã được phê duyệt theo US-21.

## Dữ liệu kiểm thử

Tạo product `UAT Bạc xỉu`, option `Ít đá`, note tiếng Việt dài, customer synthetic nếu cần. Dùng số tiền VND nhỏ, transaction reference synthetic `UAT-REF-<timestamp>`.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US33-01 | Happy path | Mở `/, /history, receipt preview/printer`; tạo/chuẩn bị đơn UAT-33 takeaway/dine-in, cash/card sandbox; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công, audit/ledger liên quan có actor và lý do nếu màn hình yêu cầu; total/change/payment/order status đúng; receipt snapshot immutable; reprint không tạo ledger mới. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | RETEST REQUIRED | ____ |
| US33-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | RETEST REQUIRED | ____ |
| US33-03 | Disabled/unavailable | Tắt module/toggle/provider sandbox hoặc mô phỏng unavailable được mô tả trong guide; với feature local luôn bật thì ghi không áp dụng và kiểm route/action fail-closed. | UI thể hiện unavailable rõ ràng, không báo thành công giả, không mutation/audit giả; phần bán hàng/local không liên quan vẫn hoạt động nếu có quyền. | NOT RUN | ____ |
| US33-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `/, /history, receipt preview/printer`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | NOT RUN | ____ |
| US33-05 | Restart/offline | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | NOT RUN | ____ |
| US33-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; nếu có bản ghi paid/published/posted thì thử sửa cùng version/revision. | Recovery rõ ràng; kết quả đúng một lần; bản ghi bất biến không bị sửa ngầm; không double cash/order/stock/point/invoice/ticket/export. | NOT RUN | ____ |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/, /history, receipt preview/printer`.
- **Dữ liệu synthetic tối thiểu:** đơn UAT-33 takeaway/dine-in, cash/card sandbox. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** tạo cart, chỉnh line/discount/customer, thanh toán, in/reprint receipt, tìm order history. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** total/change/payment/order status đúng; receipt snapshot immutable; reprint không tạo ledger mới. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu orders, history, receipt, cash drawer event, cash ledger sale/change, reports, customer history, stock/loyalty/coupon nếu các module đang bật. Paid snapshot không đổi khi sửa catalog sau đó.

## Dọn dẹp

Không xóa paid orders. Mark evidence synthetic, close shift nếu cần và archive catalog data test sau khi đối chiếu.

## Automated test mapping

- Core: `PaymentTests`, `SqliteOrderStoreTests`, `ReceiptTests`, `ReceiptCompletionTests`, `CashDrawerEventStoreTests`, `DailyRevenueReportTests`.
- App: `CheckoutTests`, `TransactionHistoryTests`, `OrderDetailDialogTests`, `OrderScreenConfiguratorTests`.
- WebView: `WebViewCartTests`, `WebViewPaymentTests`, `WebViewCheckoutEdgeTests`, `WebViewDynamicQrTests`, `WebViewHistoryTests`, `WebViewSalesTests.Cash_checkout_rejects_underpayment_and_records_order_in_history`, `WebViewReportTests`.

## Automated evidence — 2026-09-13 requested WebView run

- Broad run over `WebViewSalesTests|WebViewPaymentTests|WebViewHistoryTests` was **not passing**: combined requested group with promotions/reservations ended at **20 failed / 9 passed**.
- Repeated blocker: checkout/payment flows landed on `Thanh toán` with empty order code instead of `ORD-...`, `Xác nhận thanh toán` disabled, and validation `Nhập đủ tiền khách đưa.`. Affected examples include `Cash_checkout_rejects_underpayment_and_records_order_in_history`, manual payment methods, split payment, and related history/receipt assertions.
- Keep US-33 sales/checkout/history UAT as **not fully verified** until the checkout order-code/session blocker is fixed and rerun.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Manual/offline QR/card/wallet không chứng minh provider settlement thật. Production payment reconciliation thuộc US-25; HĐĐT legal issuance thuộc US-19; physical receipt hardware thuộc US-21.