# US-26 — Import dữ liệu và onboarding

**Capability:** US-26 — Import dữ liệu và onboarding · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-09-22 — all six cases PASS (AUTOMATED); independent onboarding rehearsal pending

> Trạng thái chứng cứ hiện tại: focused Core đạt **10/10**; WebView onboarding đạt **5/5**, và first-run/wizard selection đạt **2/2**. Coverage gồm wizard tám bước có tiến độ SQLite qua restart, lối thoát không khóa bán hàng, cả 7 module CSV, preview/commit/restart/rollback, whole-file invalid blocking, Reject/Skip/Update duplicate policies, dependency-safe rollback, feature-off persistence/fail-closed route và unaffected sales. Phần ký xác nhận thủ công bên dưới còn trống.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US26-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `/store-setup` cho wizard thiết lập có thể tiếp tục và `/data-onboarding` cho import dữ liệu/checklist. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `SettingsManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
- Bật/tắt đúng module được nêu trong từng case; nếu case cần provider/thiết bị thì chỉ dùng sandbox, preview, loopback hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic tối thiểu: CSV synthetic theo template được version hóa: danh mục, món, option, khách hàng, nguyên liệu, tồn đầu kỳ và nhà cung cấp. Không dùng credential/token thật. Trước khi chạy, ghi baseline số order, cash, stock, loyalty, invoice và audit để so sánh sau từng case.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US26-01 | Happy path | Tạo quản trị viên trên profile sạch, đăng nhập/mở ca, tiếp tục `/store-setup`; tạo/chuẩn bị CSV synthetic theo 7 template; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Lần đầu vào wizard tám bước; tiến độ và dữ liệu persisted, UI báo thành công, audit/ledger liên quan có actor và lý do nếu màn hình yêu cầu; mapping/validation line-level; không ghi một phần ngoài transaction; restart giữ bước và dữ liệu đã commit. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | PASS — AUTOMATED | 2026-09-22: first-admin flow opens `/store-setup`; wizard resumes at step 5/8 after process restart and can enter sales without blocking. WebView also commits category/product/option/customer/ingredient/opening-stock/supplier batches, restarts, and verifies seven persisted history rows. |
| US26-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: thiếu cột/giá trị, duplicate key, số âm/sai định dạng, stale preview fingerprint và dependency không hợp lệ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | PASS — AUTOMATED | 2026-09-15: invalid row blocks the entire import; Reject blocks duplicate commit, while explicit Skip/Update behave deterministically. Core covers stale fingerprint and injected row failure atomically. |
| US26-03 | Disabled/unavailable | Tắt **Bật nhập dữ liệu**; restart; kiểm navigation, direct `/data-onboarding` và quay lại bán hàng. | UI thể hiện unavailable rõ ràng, direct route fail closed, không mutation/audit giả; bán hàng vẫn hoạt động nếu có quyền. | PASS — AUTOMATED | 2026-09-15: feature remains disabled after restart, link disappears, direct route is denied, and `/` sales remains available. |
| US26-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `import/onboarding screens`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | PASS (AUTOMATED) | 2026-09-13: `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-e2e-us27-05/... dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --filter FullyQualifiedName~WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied ...` expanded permission run passed 23/23 for `/data-onboarding` protected route/direct navigation; cashier link hidden and direct URL redirected to access denied. |
| US26-05 | Restart/offline | Chuyển wizard tới một bước giữa, có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại wizard và batch đã ghi. | Wizard trở lại đúng bước; dữ liệu local phục hồi; retry sau restart không nhân đôi batch/entity; có thể vào bán hàng dù checklist chưa hoàn tất. | PASS — AUTOMATED | 2026-09-22: wizard persisted step 5/8 through native restart and **Vào bán hàng** remained available; committed batches/entities and feature-off state also persist. Import is local and does not depend on network. |
| US26-06 | Failure/retry/recovery | Retry cùng file/duplicate policy sau lỗi; thử rollback khi có batch phụ thuộc mới hơn. | Recovery rõ ràng; kết quả đúng một lần; rollback bị chặn an toàn khi có phụ thuộc; không tạo dữ liệu một phần/trùng. | PASS — AUTOMATED | 2026-09-15: dependency-blocked rollback leaves all data intact, then the valid latest update rollback succeeds; Core injected row failure writes no partial batch/entities. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `import/onboarding screens`.
- **Dữ liệu synthetic tối thiểu:** CSV synthetic cho danh mục, món, option, khách hàng, nguyên liệu, tồn đầu kỳ và nhà cung cấp. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** import file đúng, file thiếu cột, duplicate key, dry-run/preview, commit, rollback nếu fail. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** mapping/validation line-level; không ghi một phần ngoài transaction; restart giữ dữ liệu đã commit. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **preview fingerprint; commit batch atomic và rollback phụ thuộc an toàn**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewDataOnboardingTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Automated evidence — 2026-09-22 resumable wizard

- Focused Core `DataOnboardingTests`: **10/10 passed**, 0 failed/skipped, including validated SQLite wizard progress across service recreation.
- Full current `WebViewDataOnboardingTests`: **5/5 passed**, 0 failed/skipped; TRX `TestResults/next-wave-m2-onboarding-final4-20260922.trx`.
- Fresh setup flow: **1/1 passed**, 0 failed/skipped; TRX `TestResults/next-wave-m2-first-run-final5-20260922.trx`. Together with the full onboarding class, it proves first-admin login/open-shift reaches `/store-setup`, progress resumes after native restart, reaches step 8/8 and does not lock sales.
- Manual clean-profile onboarding with customer files, operator training and independent sign-off remain pending.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. XLSX chưa được hỗ trợ; CSV v1 tiếp tục là contract canonical. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.
