# US-06 — Khách hàng

**Capability:** US-06 — Khách hàng · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-09-11 (manual US06-02; focused WebView E2E US06-04/05/06)

> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
>
> **RETEST REQUIRED — 2026-09-11:** quản lý khách hàng đã chuyển khỏi `/settings` sang route `/customers` và dùng quyền mới `CustomersManage`. `CustomersLookup` chỉ dành cho tra cứu/tạo nhanh trong luồng bán hàng; `SettingsManage` không còn ngầm cho phép sửa hồ sơ khách hàng.
>
> **Kết quả retest — 2026-09-11:** người dùng xác nhận US06-01 OK sau khi sửa Lịch sử/Lưu trữ và chuẩn hóa danh sách `/customers` với tìm kiếm, lọc, phân trang và khôi phục hồ sơ.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US06-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `/customers` cho quản lý hồ sơ và lịch sử mua hàng; kết hợp `/` để kiểm tra tra cứu/tạo nhanh và snapshot khách hàng trên đơn. Ngoài phạm vi: thay đổi quyền mặc định, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Ba tài khoản synthetic: một có `CustomersManage`, một chỉ có `CustomersLookup`, và một không có hai quyền này; mở ca nếu màn hình yêu cầu.
- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng mã `UAT-US06-A`, khách `Khách thử 06`, số `0900000006`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước ngắn gọn | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US06-01 | Happy path | Đăng nhập với `CustomersManage`, mở `/customers`; tạo khách, tìm/lọc/phân trang, sửa tên/SĐT/hạng/email/ngày sinh/ghi chú, xem lịch sử, lưu trữ và khôi phục; trên `/` tra cứu và gắn khách vào đơn. | Toast báo đúng; tìm kiếm cập nhật sau khi ngừng gõ; bộ lọc và phân trang đúng; hồ sơ lưu bền vững; lịch sử hiển thị tổng chi tiêu/số đơn/lần mua gần nhất; snapshot trên đơn che PII. Sau refresh, dữ liệu khớp. | PASS | Người dùng xác nhận OK ngày 2026-09-11 sau khi sửa Lịch sử/Lưu trữ và chuẩn hóa danh sách khách hàng. E2E tìm kiếm, phân trang, lưu trữ/khôi phục cũng passed. |
| US06-02 | Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. | PASS | Manual 2026-09-11: người yêu cầu xác nhận “US06-02 ok”. |
| US06-03 | Disabled/unavailable | Vào **Cài đặt → Tính năng tùy chọn**, tắt **Bật module khách hàng (US-6)** và lưu; kiểm tra sidebar ngay khi toast xuất hiện, màn bán hàng và nhập trực tiếp `/customers`; restart app rồi kiểm tra lại; cuối cùng bật lại module. | Link **Khách hàng** biến mất ngay sau khi lưu, không cần chuyển trang; nút **Thành viên** trên màn bán hàng bị ẩn; direct route `/customers` quay về màn bán hàng, không hiển thị hay thay đổi hồ sơ; trạng thái tắt còn hiệu lực sau restart; dữ liệu khách cũ được giữ nguyên và xuất hiện lại khi bật module. | PASS (AUTOMATED) | 2026-09-11: E2E `Disabled_customer_module_hides_navigation_sales_lookup_and_direct_route_across_restart` passed 1/1 sau bản sửa refresh sidebar; xác nhận cập nhật sidebar ngay lập tức, ẩn lookup, chặn direct route và lưu trạng thái qua restart. |
| US06-04 | Permission denial | Dùng tài khoản chỉ có `CustomersLookup` và tài khoản không quyền; thử navigation/direct route `/customers`, sửa hồ sơ và tra cứu/tạo nhanh trong sales. | Chỉ `CustomersManage` thấy/vào trang quản lý; `CustomersLookup` chỉ tra cứu và tạo nhanh, không sửa hồ sơ hiện hữu; tài khoản không quyền bị chặn; không mutation trái quyền. | PASS (AUTOMATED) | 2026-09-11: customer direct-route case trong `Cashier_has_no_privileged_navigation_and_direct_route_is_denied` passed; focused matrix 10/10 passed. |
| US06-05 | Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. | PASS (AUTOMATED) | 2026-09-11: `Customer_create_search_attach_checkout_and_history_snapshot_persist` passed; tạo/gắn khách, thanh toán, restart rồi xác nhận order snapshot và lịch sử local. Không có cloud dependency trong flow này. |
| US06-06 | Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. | PASS (AUTOMATED) | 2026-09-11: `Customer_history_archive_and_duplicate_failure_retry_are_actionable` passed; duplicate phone fail closed, giữ input để sửa/retry và cuối cùng chỉ có đúng một hồ sơ active. |

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **lưu hồ sơ, snapshot đã che PII và lịch sử mua**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; `Customer_create_search_attach_checkout_and_history_snapshot_persist`, `Customer_history_archive_and_duplicate_failure_retry_are_actionable`, và customer case của `Cashier_has_no_privileged_navigation_and_direct_route_is_denied`; chạy với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.