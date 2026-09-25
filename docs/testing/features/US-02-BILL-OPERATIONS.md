# US-02 — Chuyển bàn, gộp và tách bill

> **2026-09-25 E2E rerun:** Cart 5/5; nhóm FnB dùng chung đầu 26/29, rerun 28/29 (lỗi bootstrap label, isolated 1/1; các lỗi và rerun được liệt kê tại [đợt retest 20 US](RETEST-E2E-20260925.md)). Đây là evidence tự động có giới hạn; giữ manual US02 RETEST REQUIRED.


> **2026-09-25 — RETEST REQUIRED (US02):** Signed subscription gates now hide selected in-page actions and deny the table/customer write interfaces after expiry or on a missing module. Sales promo/coupon/loyalty controls and automatic kitchen dispatch change with the tier; verify Mini/Lite/Standard/Pro, invalid/expired licence, staff permissions, direct store/actions, retry/restart and no partial SQLite writes. Core 31/31 focused (including table/customer denial and kitchen skip), Windows MAUI synthetic signed tier/actions 1/1 (`subscription-actions-second.trx`); raw SQLite and other background writers are **not fully gated**. Historical PASS below is not current evidence. Owner Product QA, dev/schema 1, rebuild/restart desktop, backup before update; no config/secret/schema changes.

**Capability:** US-02 — Chuyển bàn, gộp và tách bill · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: hướng dẫn đã được làm rõ bằng checklist thao tác cụ thể; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US02-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `/open-bills` cho chuyển bàn, gộp và tách bill. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `SalesAccess`, một không có quyền; mở ca nếu màn hình yêu cầu.
- Bật/tắt đúng module được nêu trong từng case; nếu case cần provider/thiết bị thì chỉ dùng sandbox, preview, loopback hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic tối thiểu: Khu A/B, Bàn UAT-02A/B, món Trà UAT 02 giá nhỏ. Không dùng credential/token thật. Trước khi chạy, ghi baseline số order, cash, stock, loyalty, invoice và audit để so sánh sau từng case.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US02-01 | Happy path | Mở `/`; tạo/chuẩn bị Khu A/B, Bàn UAT-02A/B, món Trà UAT 02 giá nhỏ; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công, audit/ledger liên quan có actor và lý do nếu màn hình yêu cầu; bill id/table id/status/line quantity/receipt snapshot; không nhân đôi cash, stock hoặc kitchen ticket. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | RETEST REQUIRED | 2026-09-13: slow observation WebView run passed 3/3 with `POS_RUN_WEBVIEW_E2E=1 POS_E2E_STEP_DELAY_MS=5000 POS_E2E_APP_PATH=C:/tmp/pos-build-datepicker-focus/.../Pos.App.exe` for `Transfer_table_moves_open_cart_to_available_target_table`, `Split_and_merge_recalculate_discount_vat_and_totals`, and `Open_bills_save_split_merge_reopen_and_restart_persist`. Evidence covers table A→B transfer, split preview 48.600 ₫/48.600 ₫, merge back to 97.200 ₫, multiple open bills, split/merge persistence, restart and reopening a saved bill. 2026-09-25: subscription module/action/write change; retest on this build. |
| US02-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | RETEST REQUIRED | Manual 2026-09-13: user confirmed `US02-02 ok`. Automated 2026-09-19: `Bill_split_invalid_quantities_and_stale_preview_do_not_create_partial_bill` passed for zero, over-quantity, move-all and changed-after-preview boundaries while keeping exactly one bill. 2026-09-25: subscription module/action/write change; retest on this build. |
| US02-03 | Disabled/unavailable | Tắt module/toggle/provider sandbox hoặc mô phỏng unavailable được mô tả trong guide; với feature local luôn bật thì ghi không áp dụng và kiểm route/action fail-closed. | UI thể hiện unavailable rõ ràng, không báo thành công giả, không mutation/audit giả; phần bán hàng/local không liên quan vẫn hoạt động nếu có quyền. | RETEST REQUIRED | 2026-09-13: bill/open-bill operations are core selling/payment functionality and intentionally have no feature toggle. Focused WebView run passed 3/3 with `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-build-feature-toggles/.../Pos.App.exe` for `Transfer_table_moves_open_cart_to_available_target_table`, `Split_and_merge_recalculate_discount_vat_and_totals`, and `Open_bills_save_split_merge_reopen_and_restart_persist`, verifying the core flow remains available and persists correctly after the optional-module toggle framework was added. 2026-09-25: subscription module/action/write change; retest on this build. |
| US02-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `/`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | RETEST REQUIRED | 2026-09-13: `WebViewUserTests.Settings_manager_without_sales_access_cannot_open_sales_or_create_an_order` passed with `POS_RUN_WEBVIEW_E2E=1`; a synthetic settings-only user without `SalesAccess` cannot see **Bán hàng**, direct `/` redirects to an allowed page, and no sales cart/search UI is available. 2026-09-25: subscription module/action/write change; retest on this build. |
| US02-05 | Restart/offline | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | RETEST REQUIRED | 2026-09-13: `WebViewFnbRoadmapTests.Open_bills_save_split_merge_reopen_and_restart_persist` passed with `POS_RUN_WEBVIEW_E2E=1`; evidence creates multiple open bills, splits/merges, restarts the app, reopens `/bills`, sees exactly 2 bills, and opens a saved bill back into sales. 2026-09-25: subscription module/action/write change; retest on this build. |
| US02-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; nếu có bản ghi paid/published/posted thì thử sửa cùng version/revision. | Recovery rõ ràng; kết quả đúng một lần; bản ghi bất biến không bị sửa ngầm; không double cash/order/stock/point/invoice/ticket/export. | RETEST REQUIRED | 2026-09-13: `WebViewFnbRoadmapTests.Checkout_locks_open_bill_and_back_releases_empty_payment_session` passed with `POS_RUN_WEBVIEW_E2E=1`; evidence verifies checkout locks an open bill, Back returns to `/bills`, empty payment session can be cancelled safely, and the bill reopens for editing without duplicate payment/order mutation. 2026-09-25: subscription module/action/write change; retest on this build. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/`.
- **Dữ liệu synthetic tối thiểu:** Khu A/B, Bàn UAT-02A/B, món Trà UAT 02 giá nhỏ. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** mở bill tại bàn A, thêm 2 line, chuyển sang bàn B, tách 1 line sang bill mới, gộp lại, thanh toán một bill và giữ bill còn lại. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** bill id/table id/status/line quantity/receipt snapshot; không nhân đôi cash, stock hoặc kitchen ticket. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **lưu revision, bill nguồn/đích và audit; không sửa bill đã khóa thanh toán**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewFnbRoadmapTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Automated evidence — 2026-09-13 requested WebView run

- Historical focused F&B WebView run completed **9/9 passed**. Relevant US-02 coverage includes table transfer, split/merge recalculation, open bills save/split/merge/reopen/restart persistence, and checkout lock/back-release behavior.
- This is automated evidence only; manual UAT rows remain unchanged unless an independent tester signs off.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.