# US-23 — Đặt bàn, waitlist và tiền cọc

> **RETEST REQUIRED — 2026-12-11 Uno booking editor layout:** contact/party/date now use a two-column grid and start/end time share a readable row; shared dropdowns reserve arrow space. Retest create/edit, long names, invalid boundary, disabled/permission, conflict override, save/search/restart and narrow/desktop. Real Uno create/search E2E passed after change; manual acceptance remains open. No schema/config/backup impact.

> **2026-09-25 E2E rerun:** Reservation 2/2 (`us-retest-19-20-23-24-25-20260925.trx`); [chi tiết](RETEST-E2E-20260925.md). Manual US23 RETEST REQUIRED với lễ tân/tiền cọc trên build mới.

**Capability:** US-23 — Đặt bàn, waitlist và tiền cọc · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: hướng dẫn đã được làm rõ bằng checklist thao tác cụ thể; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
>
> **RETEST REQUIRED — 2026-09-11:** tìm booking dùng debounce thực sự và tự tải kết quả không cần Enter/blur. Test lại tìm theo tên, ít nhất 3 số điện thoại, bàn, không khớp và xóa query.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US23-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `/reservations` cho đặt bàn, waitlist và tiền cọc. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `Reservations.View/Manage/Deposits`, một không có quyền; mở ca nếu màn hình yêu cầu.
- Bật/tắt đúng module được nêu trong từng case; nếu case cần provider/thiết bị thì chỉ dùng sandbox, preview, loopback hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic tối thiểu: khách UAT-23, bàn UAT-23, cọc tiền mặt nhỏ. Không dùng credential/token thật. Trước khi chạy, ghi baseline số order, cash, stock, loyalty, invoice và audit để so sánh sau từng case.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US23-01 | Happy path | Mở `/reservations, /, /history`; tạo/chuẩn bị khách UAT-23, bàn UAT-23, cọc tiền mặt nhỏ; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công, audit/ledger liên quan có actor và lý do nếu màn hình yêu cầu; trùng giờ/bàn bị cảnh báo; cọc vào ledger đúng; chuyển bill giữ customer/table/deposit snapshot. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | PASS (AUTOMATED) | 2026-09-13: slow observation WebView run passed 2/2 with `POS_RUN_WEBVIEW_E2E=1 POS_E2E_STEP_DELAY_MS=1500`, covering booking create/edit, masked search, conflict override/audit, waitlist, deposit lifecycle, check-in, deposit application, checkout and return to reservations. |
| US23-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Lỗi có field xác định phải hiển thị ngay dưới input sai: tên khách, số điện thoại, giờ bắt đầu, giờ kết thúc, số khách; input giờ dùng cùng mẫu `Input Type="time" step="60"` compact như các dialog khác; không ghi một phần; baseline tài chính/tồn kho không đổi. | RETEST REQUIRED | 2026-09-13: user confirmed OK after `/reservations` editor field-local validation and compact shared time-input fix. 2026-09-23: shared PosDatePicker/Calendar day callback and cross-month navigation changed; manually retest date selection, save, restart and downstream on the current build. |
| US23-03 | Disabled/unavailable | Reservation/waitlist/deposit là tính năng local luôn bật trong current build; không có module toggle/provider sandbox riêng để bật/tắt. Ghi "không áp dụng" cho toggle, và dùng US23-04 để kiểm fail-closed theo quyền. | Không có chỗ bật/tắt riêng; UI không có toggle giả. Khi thiếu quyền, route/action fail-closed theo US23-04 và không mutation/audit giả. | PASS (AUTOMATED) | 2026-09-13: full applicable WebView E2E passed 7/7 with `POS_RUN_WEBVIEW_E2E=1 POS_E2E_STEP_DELAY_MS=3000 POS_E2E_APP_PATH=C:/tmp/pos-build-datepicker-focus/.../Pos.App.exe --filter "FullyQualifiedName~WebViewReservationTests|Name~reservations"`. Evidence covers authorized reservation/waitlist/deposit flows staying available in the local build and `/reservations` fail-closed for a cashier without reservation permission. No module toggle exists to test separately. |
| US23-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `/reservations, /, /history`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | PASS (AUTOMATED) | 2026-09-13: focused WebView permission run passed for `/reservations` direct route/navigation as part of `WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied`; cashier link hidden and direct URL denied. |
| US23-05 | Restart/offline | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | PASS (AUTOMATED) | 2026-09-13: focused WebViewReservationTests passed 2/2 with `POS_RUN_WEBVIEW_E2E=1`; both booking/search/audit and waitlist/deposit/check-in flows restart the app and verify persisted local state after restart. |
| US23-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; nếu có bản ghi paid/published/posted thì thử sửa cùng version/revision. | Recovery rõ ràng; kết quả đúng một lần; bản ghi bất biến không bị sửa ngầm; không double cash/order/stock/point/invoice/ticket/export. | PASS (AUTOMATED) | 2026-09-13: `ReservationTests` passed 6/6, covering idempotent deposit replay, unauthorized writes rejected before mutation, atomic deposit application rollback on injected fault, over/foreign deposit application rejected, conflict override audit, legal transitions and table seating. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/reservations, /, /history`.
- **Dữ liệu synthetic tối thiểu:** khách UAT-23, bàn UAT-23, cọc tiền mặt nhỏ. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** tạo đặt bàn, waitlist, nhận cọc, check-in mở bill, no-show/cancel/refund cọc. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: tên khách trống/quá dài, số điện thoại thiếu số, giờ bắt đầu/giờ kết thúc sai định dạng hoặc đảo ngược theo rule, số khách ngoài `1..100`, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi có field xác định nằm ngay dưới đúng input sai; chỉ dùng alert form-level cho xung đột bàn/giờ hoặc lỗi không thuộc một field.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** trùng giờ/bàn bị cảnh báo; cọc vào ledger đúng; chuyển bill giữ customer/table/deposit snapshot. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **lưu lifecycle/audit và liability cọc; áp dụng atomically, không tính doanh thu trước**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewReservationTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Automated evidence — 2026-09-13 requested WebView/Core runs

- `POS_RUN_WEBVIEW_E2E=1 POS_E2E_STEP_DELAY_MS=1500 POS_E2E_APP_PATH=C:/tmp/pos-build-datepicker-focus/Debug/net10.0-windows10.0.19041.0/win-x64/Pos.App.exe dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-restore --filter FullyQualifiedName~WebViewReservationTests -p:BuildTailwind=false -v:minimal` — **2/2 passed**. Evidence covers booking create/edit/conflict override/masked search/restart persistence and waitlist check-in/deposit receive-refund-forfeit/apply checkout flow. `POS_E2E_STEP_DELAY_MS` was used only for human observation, not performance evidence.
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore --filter FullyQualifiedName~ReservationTests -v:minimal` — **6/6 passed**. Evidence covers legal transitions, unauthorized rejection before mutation, idempotent deposit ledger replay, cash reconciliation, electronic reference validation, atomic deposit application rollback and over/foreign deposit rejection.
- Manual user evidence: US23-02 invalid/boundary UI confirmed OK on 2026-09-13. Independent full UAT on a clean profile is still not recorded.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.
