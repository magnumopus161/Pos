# Manual feature test — Báo cáo chi nhánh offline (file-based multi-branch)

**Capability:** US-L11 — offline branch report export and HQ aggregation · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-09-23 — automated; chưa được người độc lập xác minh

> Trạng thái chứng cứ: 2026-09-23 Core 8/8 (`br09-core-current.trx`) và real Windows MAUI WebView 6/6 (`br09-complete-e2e-final.trx`), gồm BR-09 import → restore → native restart và đối chiếu history/report/cash. BR-09 **PASS — AUTOMATED** cho một chi nhánh synthetic. Các lần crash `-1073741189` trước đây do test process giữ SQLite connection vào database của app khi restore thay file; cấu hình identity qua UI loại bỏ lock, không thay đổi production code. Independent two-branch clean-profile dry-run vẫn `NOT RUN` và không được coi là PASS thủ công.
>
> Không dùng cloud hoặc đồng bộ realtime. Chi nhánh xuất file, quản lý chuỗi tự chuyển và nhập file.

## Cách dùng checklist

1. Ghi app/commit, môi trường và ngày giờ.
2. Chạy từng case theo thứ tự; ghi `PASS`, `FAIL`, `BLOCKED` hoặc `NOT RUN`.
3. Khi `FAIL/BLOCKED`, ghi issue và evidence đã che dữ liệu ngay trên dòng đó.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Điều kiện tiên quyết

- Database UAT với ít nhất hai định danh chi nhánh khác nhau (hai profile/máy hoặc hai database test), mỗi chi nhánh có vài đơn đã thanh toán trong cùng kỳ.
- Tài khoản có `Reports.Orders` để xuất, và một tài khoản có thêm `Data.ImportManage` để tổng hợp.
- Trang **Cài đặt → Định danh cửa hàng local** đã nhập tổ chức/chi nhánh/thiết bị.
- Không dùng dữ liệu khách hàng thật; không đính file báo cáo thật lên kênh công khai.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước ngắn gọn | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| BR-01 | Happy path — export | Chi nhánh A: mở `/branch-reports`, chọn kỳ có đơn, chọn thư mục lưu, bấm **Xuất báo cáo kỳ**. | Tạo file `.posreport` trong thư mục đã chọn; tên file chứa store key và kỳ; UI báo đường dẫn; mở file thấy đủ định danh tổ chức/chi nhánh/thiết bị, doanh thu gộp/thuần, số đơn, VAT, thanh toán, sổ quỹ, top món. | PASS — AUTOMATED | 2026-09-22: `WebViewBranchReportTests` exported a real `.posreport` through the UI, verified organization/store identity, checksum parsing and no `.partial` residue. Manual populated-period comparison remains pending. |
| BR-02 | Happy path — aggregate | Quản lý: mở `/branch-reports`, chọn file chi nhánh A và B, bấm **Tổng hợp**. | Hiện tổng chi nhánh, doanh thu gộp/thuần, số đơn, VAT; bảng theo chi nhánh đúng số liệu từng file; top món toàn chuỗi cộng đúng. | PASS — AUTOMATED | 2026-09-22: Core aggregation verified two stores, revenue/orders/VAT/payment/top-product totals; real WebView verified visible aggregate identity/table. Independent two-branch operator dry-run remains pending. |
| BR-03 | Boundary — kỳ và số lượng file | Chọn kỳ 1 ngày, kỳ dài, kỳ đảo ngược ngày, và chọn nhiều file cùng lúc. | Kỳ không hợp lệ bị chặn với thông báo rõ; kỳ hợp lệ xuất đúng; chọn nhiều file hoạt động và hiển thị danh sách đã chọn. | PASS — AUTOMATED | 2026-09-23: Core rejects reversed period before writing; WebView uses Calendar callback to export day and 31-day cross-month range, parses both snapshot dates, verifies multi-file selection count and aggregate. Calendar previous-month rerender bug corrected in `PosDatePicker`. |
| BR-04 | Invalid — checksum | Sửa một số tiền trong file `.posreport` bằng trình soạn thảo rồi nhập lại cùng các file hợp lệ. | File bị sửa bị từ chối với lý do checksum không khớp; không ảnh hưởng số liệu của các file hợp lệ còn lại. | PASS — AUTOMATED | 2026-09-22: Core and real WebView changed `grossRevenue` without recomputing SHA-256; the file was rejected while the valid file remained visible. |
| BR-05 | Invalid — file/schema | Nhập file JSON sai định dạng, file thiếu trường, file rỗng, file > 8 MB và file không tồn tại. | Mỗi trường hợp bị từ chối với thông báo tiếng Việt tương ứng; UI liệt kê file lỗi và vẫn hiển thị tổng hợp từ các file hợp lệ. | PASS — AUTOMATED | 2026-09-23: Core validates malformed JSON, missing checksum/schema, empty, >8 MB and nonexistent paths alongside valid 1,000,000 ₫ aggregate. WebView uploads four invalid files with a valid one, shows original filenames and keeps the valid branch; nonexistent path cannot be selected in a browser file picker and is covered at service boundary. Oversize upload no longer discards valid files. |
| BR-06 | Duplicate handling | Nhập cùng một file hai lần trong một lần tổng hợp và nhập lại ở lần sau. | Export ID trùng hoặc bản xuất lại cùng chi nhánh/kỳ bị bỏ qua; kỳ chồng lấn cùng chi nhánh bị từ chối; doanh thu không bị cộng hai lần và UI báo rõ. | PASS — AUTOMATED | 2026-09-22: Core verifies duplicate export ID, same-store/same-period re-export, overlapping-period rejection and cross-organization rejection; WebView visibly reports duplicate suppression. Each import selection is stateless, so operators must select the complete intended pack each time. |
| BR-07 | Permission denial | Đăng nhập tài khoản chỉ có `Reports.Orders`: mở `/branch-reports` và thử tổng hợp. | Trang mở được cho export; khu vực tổng hợp hiển thị yêu cầu quyền nhập liệu; gọi tổng hợp bị chặn. Tài khoản thiếu `Reports.Orders` không vào được `/branch-reports`. | PASS — AUTOMATED | 2026-09-23: WebView creates report-only role (`Sales.Access` additionally required to open shift), exports successfully without import button; cashier direct route denies export. Core authorized wrapper denies both actions without claims; no unauthorized import call. |
| BR-08 | Restart/offline | Xuất file khi không có mạng, restart app, rồi nhập lại file. | Export/import vẫn hoạt động hoàn toàn offline; file còn nguyên sau restart; không có request cloud nào phát sinh. | PASS — AUTOMATED | 2026-09-22: real Windows MAUI WebView exported, restarted the native process, logged in/opened shift and re-imported the retained file. The implementation has no network/provider dependency; physical file-transfer rehearsal remains pending. |
| BR-09 | Downstream | Sau khi xuất/nhập, kiểm tra báo cáo doanh thu hôm nay, sổ quỹ và lịch sử giao dịch của từng chi nhánh. | Không có thay đổi ngoài dự kiến; không tạo order/ledger mới; backup/restore vẫn hoạt động. | PASS — AUTOMATED | 2026-09-23: real WebView pays one synthetic order, exports/imports, checks 50.000 ₫ snapshot/one order, unchanged visible history, daily report and cash rows, then queues the existing backup, restarts native POS, and rechecks the same history/report/cash. `br09-complete-e2e-final.trx` 6/6, `POS_RUN_WEBVIEW_E2E=1`; backup round-trip control included. The old crash was a test-owned SQLite connection locking the database during File.Replace, resolved by configuring identity through UI for this case. Independent two-branch backup/restore rehearsal remains pending. |

## Ảnh hưởng liên quan

Báo cáo chi nhánh chỉ đọc dữ liệu đã thanh toán và sổ quỹ; không được sửa order, không tạo ledger. Nếu thấy tổng hợp lệch với báo cáo tại chi nhánh, dừng test, giữ file gốc kèm app/schema/commit và escalation.

## Dọn dẹp

Xóa file `.posreport` test khỏi thư mục dùng chung, xóa thư mục tạm import, đóng ca test và xác minh database integrity.

## Automated test mapping

- `tests/Pos.Core.Tests/BranchReportTests.cs`: **8/8 passed**, `tests/Pos.Core.Tests/TestResults/br-expanded-core-current.trx`; round-trip/tamper/atomic export, aggregation/dedup/overlap/foreign organization, period inversion, malformed/empty/missing/oversize files beside valid file, cash summary and authorization.
- `tests/Pos.E2E.Tests/WebViewBranchReportTests.cs` + `WebViewBranchReportExtendedTests.cs` and focused `WebViewCommercialSafetyTests.Backup_change_restore_roundtrip_recovers_database_and_assets`: **6/6 passed**, `tests/Pos.E2E.Tests/TestResults/br09-complete-e2e-final.trx`, `POS_RUN_WEBVIEW_E2E=1` on real Windows MAUI WebView. Includes UI-driven identity (no test-process SQLite lock), date picker/month boundary, mixed invalid file aggregate, permissions, paid downstream history/report/cash before/after import and restore/native restart, checksum/dedup, and backup control. `br-datepicker-stable-final.trx` previously passed 7/7 with history/promotion Calendar regressions; `br-date-aggregate-final.trx` passed 8/8 with report-date variants. Earlier failed `br-downstream-restore-first/retry/third.trx` reflect the test-process SQLite lock, not PASS evidence; the corrected combined case is in the new 6/6 run.
- `tests/Pos.App.Tests/DesignSystemContractTests.cs`: trang dùng `PosPageHeader`/page shell, `PosDatePicker`, `FileInput`, quyền và không có native date/select.
- `tests/Pos.App.Tests/AccessibilityAuditTests.cs`: static accessibility audit cho surface `branch reports`.

## Bằng chứng thủ công

| Test case fail/blocked | Screenshot/log đã redaction | Issue | Retest result |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

Người phê duyệt: ____ · Chữ ký: ____

## Giới hạn đã biết

- Báo cáo hiện tổng hợp một dòng VAT theo tỷ lệ suy ra từ tổng doanh thu; nếu quán dùng nhiều mức VAT trong cùng kỳ, cần bổ sung breakdown trước khi dùng cho kê khai.
- SHA-256 phát hiện file thay đổi vô ý nhưng không phải chữ ký số/chứng minh người phát hành; chỉ nhận file qua kênh nội bộ đã duyệt.
- Không có đồng bộ realtime, không phát hiện chi nhánh thiếu file và không lưu lịch sử import. Mỗi lần tổng hợp phải chọn trọn bộ kỳ dự kiến; app chặn tổ chức khác, bản xuất lại cùng chi nhánh/kỳ và kỳ chồng lấn trong chính selection đó.
- Chưa có dry-run độc lập trên máy/profile/database sạch cho flow báo cáo chi nhánh.
