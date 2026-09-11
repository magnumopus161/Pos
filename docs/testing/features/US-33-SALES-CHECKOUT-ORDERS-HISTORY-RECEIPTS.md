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

| ID | Nhóm | Các bước ngắn gọn | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US33-01 | Happy path | Tìm/chọn product; cấu hình option/note; tăng/giảm/xóa line; checkout cash exact/over; checkout manual QR/card/wallet; mở orders/history/detail; reprint receipt. | Totals/VAT/discount/change đúng; paid order lưu một lần; receipt snapshot readable; history/search/filter/date picker đúng; reprint đánh dấu retryable nếu lỗi. | RETEST REQUIRED | ____ |
| US33-02 | Invalid/boundary | Empty cart direct checkout; underpayment; over/partial split allocation sai; thiếu manual reference; stale cart sau catalog edit; future date; search miss. | Block đúng chỗ, không tạo paid order giả; filter clear phục hồi; provider absent fail closed. | RETEST REQUIRED | ____ |
| US33-03 | Disabled/unavailable | Disable payment method; printer unavailable; product archived sau khi nằm trong cart. | Method bị ẩn/không chọn được; printer failure không mất paid order; stale checkout bị chặn an toàn. | NOT RUN | ____ |
| US33-04 | Permission denial | Cashier không có discount/reprint/manager approval; direct route history/report nếu thiếu quyền. | Cần manager approval hoặc access denied; không bypass bằng URL/action. | NOT RUN | ____ |
| US33-05 | Restart/offline | Restart với cart/payment pending/open session; bán khi cloud down. | Cart/payment recovery đúng scope; pending provider becomes Unknown nếu cần; local sale không phụ thuộc cloud. | NOT RUN | ____ |
| US33-06 | Failure/retry/recovery | Double-click confirm, refresh/retry after timeout, duplicate transaction reference. | Order/payment/receipt/cash movement không nhân đôi; duplicate reference bị chặn; unknown state có hướng reconcile. | NOT RUN | ____ |

## Ảnh hưởng liên quan

Đối chiếu orders, history, receipt, cash drawer event, cash ledger sale/change, reports, customer history, stock/loyalty/coupon nếu các module đang bật. Paid snapshot không đổi khi sửa catalog sau đó.

## Dọn dẹp

Không xóa paid orders. Mark evidence synthetic, close shift nếu cần và archive catalog data test sau khi đối chiếu.

## Automated test mapping

- Core: `PaymentTests`, `SqliteOrderStoreTests`, `ReceiptTests`, `ReceiptCompletionTests`, `CashDrawerEventStoreTests`, `DailyRevenueReportTests`.
- App: `CheckoutTests`, `TransactionHistoryTests`, `OrderDetailDialogTests`, `OrderScreenConfiguratorTests`.
- WebView: `WebViewCartTests`, `WebViewPaymentTests`, `WebViewCheckoutEdgeTests`, `WebViewDynamicQrTests`, `WebViewHistoryTests`, `WebViewSalesTests.Cash_checkout_rejects_underpayment_and_records_order_in_history`, `WebViewReportTests`.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Manual/offline QR/card/wallet không chứng minh provider settlement thật. Production payment reconciliation thuộc US-25; HĐĐT legal issuance thuộc US-19; physical receipt hardware thuộc US-21.