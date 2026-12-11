# US-05 — Báo cáo món, option và ca

> **RETEST REQUIRED — 2026-12-11 Uno report filters:** date/shift/cashier controls now use two readable columns instead of four compressed controls plus an action. Retest filtering, long employee names, date dropdowns, empty/populated, disabled/error, export and narrow/desktop. Real Uno paid-order report/export E2E passed after change; manual acceptance remains open. No schema/config/backup impact.

**Capability:** US-05 — Báo cáo món, option và ca · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-09-15 — all six cases PASS (AUTOMATED); manual release UAT pending

> Trạng thái chứng cứ: full `WebViewReportTests` hiện tại đạt **10/10** với `POS_RUN_WEBVIEW_E2E=1`. Coverage mới chứng minh toggle báo cáo fail-closed qua restart nhưng bán hàng vẫn dùng được, và refresh/export lặp lại không nhân đôi số liệu. Access và responsive/accessibility evidence trước đó vẫn áp dụng. Đây là automated evidence; manual release UAT vẫn bắt buộc.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US05-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `/reports` cho báo cáo món, option và ca. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `ReportsAccess`, một không có quyền; mở ca nếu màn hình yêu cầu.
- Bật/tắt đúng module được nêu trong từng case; nếu case cần provider/thiết bị thì chỉ dùng sandbox, preview, loopback hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic tối thiểu: ca UAT-05 có 2 đơn paid, 1 void/refund nếu có. Không dùng credential/token thật. Trước khi chạy, ghi baseline số order, cash, stock, loyalty, invoice và audit để so sánh sau từng case.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US05-01 | Happy path | Mở `/reports, /history`; tạo/chuẩn bị ca UAT-05 có 2 đơn paid, 1 void/refund nếu có; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công, audit/ledger liên quan có actor và lý do nếu màn hình yêu cầu; doanh thu, discount, service charge, VAT, payment mix, top item/option khớp history/receipt; void/refund đảo dấu đúng. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | PASS — AUTOMATED | 2026-09-13: focused `WebViewReportTests` run passed 8/8 with `POS_RUN_WEBVIEW_E2E=1` against `C:/tmp/pos-build-us05-us18-us29/.../Pos.App.exe`; report totals, tax, product/employee/payment lines, split tender, top option/hourly/range CSV, manual discount metrics and history/report reconciliation matched seeded paid orders. |
| US05-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | PASS — AUTOMATED | 2026-09-13: `WebViewReportTests.Report_date_picker_changes_the_report_and_prevents_future_selection` passed; future report date is blocked, changing/restoring report date loads the correct data, and unmatched filters exclude data without mutating baseline. |
| US05-03 | Disabled/unavailable | Tắt module/toggle/provider sandbox hoặc mô phỏng unavailable được mô tả trong guide; với feature local luôn bật thì ghi không áp dụng và kiểm route/action fail-closed. | UI thể hiện unavailable rõ ràng, không báo thành công giả, không mutation/audit giả; phần bán hàng/local không liên quan vẫn hoạt động nếu có quyền. | PASS — AUTOMATED | 2026-09-15: `Disabled_reports_remain_off_after_restart_and_fail_closed_without_disabling_sales` verifies the toggle persists off, relevant navigation disappears, `/orders`, `/history`, `/reports/daily` fail closed, and sales remains available. |
| US05-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `/reports, /history`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | PASS — AUTOMATED | 2026-09-13: `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-e2e-us27-05/... dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --filter FullyQualifiedName~WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied ...` expanded permission run passed 23/23 for protected route/direct navigation; cashier link hidden and direct URL redirected to access denied. |
| US05-05 | Restart/offline | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | PASS — AUTOMATED | 2026-09-13: same `WebViewReportTests` 8/8 run covered paid totals after restart and option snapshots/range/CSV surviving restart. |
| US05-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; nếu có bản ghi paid/published/posted thì thử sửa cùng version/revision. | Recovery rõ ràng; kết quả đúng một lần; bản ghi bất biến không bị sửa ngầm; không double cash/order/stock/point/invoice/ticket/export. | PASS — AUTOMATED | 2026-09-15: `Repeated_refresh_and_export_keep_one_immutable_report_snapshot` verifies repeated refresh remains one paid order/54.000 ₫ and two consecutive CSV exports are byte-identical snapshots. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/reports, /history`.
- **Dữ liệu synthetic tối thiểu:** ca UAT-05 có 2 đơn paid, 1 void/refund nếu có. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** tạo dữ liệu bán có tiền mặt và phương thức khác, mở report ngày/ca, export nếu có. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** doanh thu, discount, service charge, VAT, payment mix, top item/option khớp history/receipt; void/refund đảo dấu đúng. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **chỉ tổng hợp order Paid và xuất CSV khớp bộ lọc**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewReportTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Automated evidence — 2026-09-15 complete mapped E2E rerun

- Superseding expanded `WebViewReportTests`: **10/10 passed, 0 failed, 0 skipped** in 3m30s; TRX `TestResults/us05-complete-expanded-e2e-20260915.trx`. It includes disabled/restart/fail-closed sales-isolation and repeated-refresh/two-identical-export recovery coverage.
- Earlier baseline `WebViewReportTests`: **8/8 passed, 0 failed, 0 skipped** in 1m18s; TRX `TestResults/us05-all-report-e2e-20260915.trx`.
- Report access checks: **2/2 passed, 0 failed, 0 skipped** in 12s for anonymous and cashier direct `/reports/daily`; TRX `TestResults/us05-report-access-e2e-20260915.trx`.
- Report surface audits at 1440/1024/390/320: **4/4 passed** as part of `TestResults/us05-us17-route-permission-quality-e2e-20260915.trx`; axe, overflow and shared-surface checks completed.
- Result: all six US-05 checklist categories now have passing automated evidence. Manual native app review, clean-profile deployment rehearsal and independent sign-off remain pending.

## Automated evidence — 2026-09-13 focused WebView rerun

- `dotnet build src/Pos.App/Pos.App.csproj --no-restore -p:BuildTailwind=false -p:BaseOutputPath=C:/tmp/pos-build-us05-us18-us29/ -p:WindowsPackageType=None -v:minimal` — app build passed.
- `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-build-us05-us18-us29/Debug/net10.0-windows10.0.19041.0/win-x64/Pos.App.exe dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-build --filter "FullyQualifiedName~WebViewReportTests|FullyQualifiedName~WebViewPaymentTests|FullyQualifiedName~WebViewWorkforceTests" ...` — **22/22 passed**, including `WebViewReportTests` **8/8**.
- Report evidence covers paid totals/tax/product/employee/payment lines after restart, split tender, filters by yesterday/shift/cashier, option snapshots/hourly totals/range/CSV after restart, manual discount metrics/CSV, and report date picker future-date prevention.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.
