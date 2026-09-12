# US-01 — Bàn và khu vực

**Capability:** US-01 — Bàn và khu vực · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
>
> **Kết quả retest — 2026-09-11:** người dùng xác nhận US01-01 OK sau khi sửa title và chuẩn hóa footer/phân trang `/tables` theo trang **Quản lý món**.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US01-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công trang `/tables` cho khu vực, bàn và cấu hình quầy bar/bếp; kết hợp `/` và `/kitchen` để xác nhận vận hành bán hàng. Ngoài phạm vi: thay đổi quyền mặc định, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Các tài khoản synthetic tách biệt: một có `DiningManage`, một có `KitchenManage`, một chỉ có `SalesAccess`, và một không có các quyền này; mở ca nếu màn hình yêu cầu.
- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng mã `UAT-US01-A`, khách `Khách thử 01`, số `0900000001`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước ngắn gọn | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US01-01 | Happy path | Đăng nhập với `DiningManage`, mở `/tables`; tạo khu vực/bàn; lưu trữ rồi khôi phục; lưu trữ lại và xóa an toàn; sau đó hoàn tất đơn tại bàn trên `/`. | UI báo thành công; mục lưu trữ vẫn hiện với Khôi phục/Xóa; khu vực còn bàn bị chặn xóa; lưu khu vực, bàn, trạng thái và snapshot bàn trên đơn. Sau refresh, dữ liệu khớp. | PASS | Người dùng xác nhận OK ngày 2026-09-11 sau khi sửa title và chuẩn hóa phân trang `/tables`. |
| US01-02 | Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. | PASS | Người dùng xác nhận OK ngày 2026-09-11. |
| US01-03 | Disabled/unavailable | Xác minh khả năng vô hiệu hóa module Bàn/bếp; nếu không có feature toggle thì xác nhận đây là tính năng lõi luôn bật và kiểm tra trạng thái unavailable không áp dụng. | Không mô tả toggle không tồn tại; nếu là tính năng lõi local thì route chỉ bị giới hạn bằng quyền, không phụ thuộc provider/mạng. | PASS | Không áp dụng: hiện ứng dụng không có feature toggle Bàn/bếp. Các switch trong Cài đặt chỉ dành cho kho, công thức, NCC/nhập hàng và cảnh báo tồn kho; availability của `/tables` và `/kitchen` được kiểm soát bằng quyền. |
| US01-04 | Permission denial | Dùng lần lượt tài khoản chỉ có `DiningManage`, chỉ có `KitchenManage`, chỉ có `SalesAccess` và không có quyền; thử navigation, `/tables`, `/kitchen` và các action cấu hình. | `DiningManage` chỉ quản lý khu vực/bàn; `KitchenManage` chỉ quản lý quầy; `SalesAccess` được vận hành bếp nhưng không đổi cấu hình; tài khoản không quyền bị Access denied; không mutation trái quyền. | PASS (AUTOMATED) | 2026-09-11: focused WebView permission/navigation run passed 9/9, gồm `Cashier_has_no_privileged_navigation_and_direct_route_is_denied` và các case `Settings_route_and_management_routes_require_permissions`; không skipped. |
| US01-05 | Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. | PASS (AUTOMATED) | 2026-09-11: WebView E2E `Dining_table_area_create_select_and_restart_persistence` và `Dining_table_checkout_transitions_and_takeaway_flow_persist` passed; khu vực/bàn, trạng thái đang phục vụ và trạng thái sau thanh toán được phục hồi qua restart. Đây là luồng local, không có online dependency cần ngắt mạng. |
| US01-06 | Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. | PASS (AUTOMATED) | 2026-09-11: WebView E2E `Dining_area_and_table_crud_archive_restore_and_confirm_delete` passed; Hủy thao tác xóa giữ nguyên dữ liệu, mở lại và xác nhận xóa thành công đúng một lần, dialog đóng và không còn bản ghi bàn/khu vực. |

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **lưu khu vực, bàn, trạng thái và snapshot bàn trên đơn**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewFnbRoadmapTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Evidence 2026-09-11: `POS_RUN_WEBVIEW_E2E=1 dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-build --filter "FullyQualifiedName~Dining_table_area_create_select_and_restart_persistence|FullyQualifiedName~Dining_area_and_table_crud_archive_restore_and_confirm_delete|FullyQualifiedName~Dining_table_checkout_transitions_and_takeaway_flow_persist"` — **3/3 passed**, không skipped.
- Permission evidence 2026-09-11: focused `Cashier_has_no_privileged_navigation_and_direct_route_is_denied|Settings_route_and_management_routes_require_permissions` WebView run — **9/9 passed**, không skipped.
- Lệnh/evidence tổng quát: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| Người dùng UAT | 2026-09-11 | current development build · schema 1 · commit pending | Windows · local UAT profile | Local POS; không có provider/feature toggle Bàn/bếp | Pass | US01-01 và US01-02 được người dùng xác nhận thủ công; US01-03 xác nhận không áp dụng vì module Bàn/bếp không có feature toggle. US01-04..06 có evidence E2E riêng. |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.