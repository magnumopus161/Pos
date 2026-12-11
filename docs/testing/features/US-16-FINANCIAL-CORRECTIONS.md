# US-16 — Hủy và hoàn tiền giao dịch

> **RETEST REQUIRED — 2026-12-11 Uno partial-refund input:** quantity column increased from 100px to 140px. Retest numeric values/boundaries, disabled rows, field errors, correction submission and narrow/desktop; no manual PASS restored. No schema/config/backup impact.

**Capability:** US-16 — Hủy và hoàn tiền giao dịch · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: hướng dẫn đã được làm rõ bằng checklist thao tác cụ thể; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
>
> **2026-09-25 — US16-01/02 RETEST REQUIRED:** bỏ icon X rời khỏi nhóm chọn loại điều chỉnh; kiểm đổi giữa Hủy/Hoàn toàn bộ/Hoàn một phần (enabled/disabled), validation và submit trên desktop/màn hẹp/bàn phím. Static App contract 20/20 và WebView partial refund 1/1; manual trên bản cài chưa xác nhận. Owner Product QA, dev/schema 1; không đổi ledger/config/backup; cập nhật desktop và restart.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US16-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `/financial-corrections` cho hủy và hoàn tiền giao dịch. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `FinancialCorrectionsManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
- Bật/tắt đúng module được nêu trong từng case; nếu case cần provider/thiết bị thì chỉ dùng sandbox, preview, loopback hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic tối thiểu: đơn paid UAT-16 gồm item, VAT, service charge, loyalty nếu có. Không dùng credential/token thật. Trước khi chạy, ghi baseline số order, cash, stock, loyalty, invoice và audit để so sánh sau từng case.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US16-01 | Happy path | Mở `/history`, màn hình hủy/hoàn tiền; tạo/chuẩn bị đơn paid UAT-16 gồm item, VAT, service charge, loyalty nếu có; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công, audit/ledger liên quan có actor và lý do nếu màn hình yêu cầu; ledger/cash/report/stock/loyalty/invoice reversal đúng một lần; receipt correction liên kết order gốc. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | RETEST REQUIRED | 2026-09-25 bỏ icon X đứng rời trong nhóm loại xử lý; kiểm hủy/hoàn toàn bộ/hoàn một phần, desktop/màn hẹp và bàn phím. Evidence lịch sử: 2026-09-13: `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-build-selforder-settings-auto/... dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-build --filter focused US-16 WebView correction tests ...` passed 2/2. Exact WebView evidence: field-local validation shows `Lý do hủy/hoàn tiền là bắt buộc.` directly under **Lý do bắt buộc** and `Số tiền hoàn phải lớn hơn 0 và không vượt số tiền còn có thể hoàn.` directly under **Số tiền hoàn**; partial refund cash ledger `−54.000 ₫`; full refund `−54.000 ₫`; hủy giao dịch paid `−54.000 ₫`; total adjustment today `108.000 ₫` and `2` operations for full-refund + hủy giao dịch run. 2026-09-13 rerun against `C:/tmp/pos-build-fix-current/.../Pos.App.exe` passed focused WebView coverage for cash full/partial/cancel plus QR-paid orders refunded via QR/chuyển khoản for full/partial/cancel; after successful confirm, the hủy/hoàn tiền dialog closes and the page-level success alert/history row remains visible. Core CommercialSafetyTests and CrashRecoveryTests also passed 13/13 for idempotency/downstream cash/report/stock/loyalty/coupon reversal contracts. |
| US16-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | RETEST REQUIRED | 2026-09-25 kiểm chuyển loại xử lý và validation trên bản đã bỏ icon X rời; evidence cũ không tính là hiện hành. 2026-09-13: focused WebView run against `C:/tmp/pos-build-us16-02-03/.../Pos.App.exe` passed 2/2 for `WebViewCommercialSafetyTests.Paid_order_can_be_partially_refunded_and_cash_ledger_explains_the_reversal` and `WebViewUserTests.Disabled_financial_corrections_module_is_hidden_and_direct_route_is_denied`. Invalid/boundary evidence: correction dialog body uses fixed header/footer with scrollable body (`ScrollArea` viewport); E2E forced a 360px dialog height, verified the body scrolls down, then verified empty reason is blocked by field-local `Lý do hủy/hoàn tiền là bắt buộc.` and amount `0` is blocked by field-local `Số tiền hoàn phải lớn hơn 0 và không vượt số tiền còn có thể hoàn.` before completing the valid `54.000 ₫` partial refund; the successful confirm closes the dialog. |
| US16-03 | Disabled/unavailable | Tắt module/toggle/provider sandbox hoặc mô phỏng unavailable được mô tả trong guide; với feature local luôn bật thì ghi không áp dụng và kiểm route/action fail-closed. | UI thể hiện unavailable rõ ràng, không báo thành công giả, không mutation/audit giả; phần bán hàng/local không liên quan vẫn hoạt động nếu có quyền. | PASS — AUTOMATED | 2026-09-13: same focused WebView run passed 2/2. `WebViewUserTests.Disabled_financial_corrections_module_is_hidden_and_direct_route_is_denied` turns off **Bật hủy / hoàn tiền giao dịch**, verifies the `Hủy / hoàn tiền` navigation link is hidden, direct `/financial-corrections` redirects to `/access-denied`, and sales remains available afterward. |
| US16-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `/history`, màn hình hủy/hoàn tiền, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | PASS — AUTOMATED | 2026-09-13: `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-e2e-us27-05/... dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --filter FullyQualifiedName~WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied ...` expanded permission run passed 23/23 for `/financial-corrections` protected route/direct navigation; cashier link hidden and direct URL redirected to access denied. |
| US16-05 | Restart/offline | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | PASS — AUTOMATED | 2026-09-13: `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore --filter focused CommercialSafetyTests and CrashRecoveryTests ...` passed 13/13, covering local persisted correction/recovery contracts and restart/crash idempotency around paid-order commits. |
| US16-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; nếu có bản ghi paid/published/posted thì thử sửa cùng version/revision. | Recovery rõ ràng; kết quả đúng một lần; bản ghi bất biến không bị sửa ngầm; không double cash/order/stock/point/invoice/ticket/export. | PASS — AUTOMATED | 2026-09-13: same focused Core run passed 13/13; `Partial_refund_is_idempotent_bounded_and_updates_cash_and_reports` verifies retry returns the same correction id, over-refund is rejected, cash refunds total exactly `100.000 ₫`, inventory net returns to `0`, loyalty net points return to `0`, exactly 4 reverse loyalty rows reverse both earn/reserve rows across two partial refunds, and one coupon reversal row is created. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/history`, màn hình hủy/hoàn tiền.
- **Dữ liệu synthetic tối thiểu:** đơn paid UAT-16 gồm item, VAT, service charge, loyalty nếu có. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** hủy giao dịch đã thanh toán, hoàn một phần và hoàn toàn bộ đơn đã thanh toán; nhập lý do; thử lặp request. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted. Lưu ý: build hiện tại chỉ cho **Hủy giao dịch** đối với giao dịch đã thanh toán; bill chưa thanh toán được hủy trong luồng bill/checkout, không qua `/financial-corrections`.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** ledger/cash/report/stock/loyalty/invoice reversal đúng một lần; receipt correction liên kết order gốc. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **correction bất biến đảo cash/stock/loyalty/coupon đúng một lần**. Cash refund must create cash-ledger reversal rows; QR/chuyển khoản paid/refund rows are recorded with method `Hoàn QR/chuyển khoản` in correction history and must not be mislabeled as cash. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewCommercialSafetyTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Automated evidence — 2026-09-13 requested WebView/Core run

- `POS_RUN_WEBVIEW_E2E=1` focused `WebViewCommercialSafetyTests.Paid_orders_can_be_voided_and_fully_refunded_with_exact_cash_reversals` + `Paid_order_can_be_partially_refunded_and_cash_ledger_explains_the_reversal` — **2/2 passed** on 2026-09-13. Exact UI/cash evidence: field-local reason/amount validation under the relevant controls, partial refund `−54.000 ₫`; full refund `−54.000 ₫`; hủy giao dịch paid `−54.000 ₫`; total adjustment `108.000 ₫` for the full-refund + hủy giao dịch run.
- 2026-09-13 focused US16-02/US16-03 rerun against `C:/tmp/pos-build-us16-02-03/.../Pos.App.exe` passed **2/2**: the hủy/hoàn tiền dialog body remains scrollable under constrained height with fixed footer, invalid reason/amount errors stay field-local, and disabling **Bật hủy / hoàn tiền giao dịch** hides navigation plus denies direct `/financial-corrections` while sales remains usable.
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore --filter focused CommercialSafetyTests and CrashRecoveryTests -v:minimal` — **13/13 passed** on 2026-09-13. Relevant core evidence includes bounded/idempotent partial refunds, cash/report updates, stock/loyalty/coupon reversal and crash/retry contracts.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.
