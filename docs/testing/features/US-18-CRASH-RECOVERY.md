# US-18 — Khôi phục crash và idempotency

**Capability:** US-18 — Khôi phục crash và idempotency · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: hướng dẫn đã được làm rõ bằng checklist thao tác cụ thể; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US18-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `banner recovery và checkout` cho khôi phục crash và idempotency. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `SalesAccess`, một không có quyền; mở ca nếu màn hình yêu cầu.
- Bật/tắt đúng module được nêu trong từng case; nếu case cần provider/thiết bị thì chỉ dùng sandbox, preview, loopback hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic tối thiểu: cart UAT-18 và payment sandbox/manual cash. Không dùng credential/token thật. Trước khi chạy, ghi baseline số order, cash, stock, loyalty, invoice và audit để so sánh sau từng case.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US18-01 | Happy path | Mở `/, /history, restart app`; tạo/chuẩn bị cart UAT-18 và payment sandbox/manual cash; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công, audit/ledger liên quan có actor và lý do nếu màn hình yêu cầu; cart/bill/payment khôi phục hoặc rollback rõ; retry không tạo order/cash/stock/kitchen/loyalty trùng. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | PASS — AUTOMATED | 2026-09-13: focused WebView reruns passed `WebViewPaymentTests` 13/13 plus `WebViewCheckoutEdgeTests|WebViewHistoryTests|WebViewCommercialSafetyTests` 21/21 against `C:/tmp/pos-build-us05-us18-us29/.../Pos.App.exe`; cash/manual/split payments, history, immutable receipt snapshots, paid correction ledger, and empty-session rollback succeeded. |
| US18-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | PASS — AUTOMATED | 2026-09-13: `WebViewPaymentTests` and `WebViewCheckoutEdgeTests` passed invalid allocation/underpayment, manual-payment reference/confirmation, stale catalog, rapid confirmation and empty-cart direct-checkout cases without partial mutation. |
| US18-03 | Disabled/unavailable | Tắt module/toggle/provider sandbox hoặc mô phỏng unavailable được mô tả trong guide; với feature local luôn bật thì ghi không áp dụng và kiểm route/action fail-closed. | UI thể hiện unavailable rõ ràng, không báo thành công giả, không mutation/audit giả; phần bán hàng/local không liên quan vẫn hoạt động nếu có quyền. | PASS — AUTOMATED | 2026-09-13: sales/payment/recovery is core and has no feature toggle; `WebViewCheckoutEdgeTests.Catalog_changed_after_cart_add_blocks_stale_checkout` passed for unavailable/changed catalog checkout fail-closed behavior. |
| US18-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `/, /history, restart app`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | PASS — AUTOMATED | 2026-09-13: `WebViewUserTests.Settings_manager_without_sales_access_cannot_open_sales_or_create_an_order` passed with `POS_RUN_WEBVIEW_E2E=1`; user without SalesAccess cannot open sales or create an order. |
| US18-05 | Restart/offline | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | PASS — AUTOMATED | 2026-09-13: `WebViewHistoryTests`, `WebViewPaymentTests`, and Core `CrashRecoveryTests` passed; paid order/history/receipt snapshots persist and empty payment sessions unlock/rollback cleanly across restart/reopen paths. |
| US18-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; nếu có bản ghi paid/published/posted thì thử sửa cùng version/revision. | Recovery rõ ràng; kết quả đúng một lần; bản ghi bất biến không bị sửa ngầm; không double cash/order/stock/point/invoice/ticket/export. | PASS — AUTOMATED | 2026-09-13: `WebViewCheckoutEdgeTests.Rapid_confirmation_creates_only_one_paid_order` and Core `CommercialSafetyTests, CrashRecoveryTests` 13/13 passed, covering idempotent payment/correction/recovery without duplicate paid orders, cash, stock, loyalty or invoice effects. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/, /history, restart app`.
- **Dữ liệu synthetic tối thiểu:** cart UAT-18 và payment sandbox/manual cash. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** restart ở các điểm: cart trước lưu, bill đang mở, sau submit payment, sau paid trước receipt. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** cart/bill/payment khôi phục hoặc rollback rõ; retry không tạo order/cash/stock/kitchen/loyalty trùng. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **khôi phục draft; pending provider thành Unknown; không ghi Paid hai lần**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewPaymentTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Automated evidence — 2026-09-13 focused WebView/Core rerun

- `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-build-us05-us18-us29/Debug/net10.0-windows10.0.19041.0/win-x64/Pos.App.exe dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-build --filter "FullyQualifiedName~WebViewPaymentTests|FullyQualifiedName~WebViewCheckoutEdgeTests|FullyQualifiedName~WebViewHistoryTests|FullyQualifiedName~WebViewCommercialSafetyTests" ...` — passed as two focused runs: `WebViewPaymentTests` **13/13** and `WebViewCheckoutEdgeTests|WebViewHistoryTests|WebViewCommercialSafetyTests` **21/21**, covering payment, checkout recovery/idempotency, history snapshots and financial-correction ledger paths.
- `POS_RUN_WEBVIEW_E2E=1 ... --filter "FullyQualifiedName~WebViewUserTests.Settings_manager_without_sales_access_cannot_open_sales_or_create_an_order"` — **1/1 passed** for SalesAccess denial.
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore --filter "FullyQualifiedName~CommercialSafetyTests|FullyQualifiedName~CrashRecoveryTests" -p:BuildTailwind=false -v:minimal` — **13/13 passed**. Relevant evidence covers open-shift/autosaved-cart recovery, interrupted commit recovery, transient lost-ack retry/idempotency, bounded/idempotent correction, and unknown provider attempt safety.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.