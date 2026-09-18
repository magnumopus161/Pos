# US-17 — Sổ quỹ và thu/chi

**Capability:** US-17 — Sổ quỹ và thu/chi · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-09-15 — all six cases PASS (AUTOMATED); manual release UAT pending

> Trạng thái chứng cứ: focused opening cash, closing cash và close-shift reconciliation đạt **14/14** với `POS_RUN_WEBVIEW_E2E=1`. E2E hiện kiểm tra chính xác lỗi field-local, `aria-invalid`, liên kết mô tả và nút kết ca bị khóa cho tiền thực tế không hợp lệ/lý do chênh lệch trống. Các test ledger, toggle, permission, restart và responsive/accessibility trước đó vẫn đạt.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US17-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `/cash-ledger` cho sổ quỹ và thu/chi. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `CashManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
- Bật/tắt đúng module được nêu trong từng case; nếu case cần provider/thiết bị thì chỉ dùng sandbox, preview, loopback hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic tối thiểu: ca UAT-17, opening cash 1. Không dùng credential/token thật. Trước khi chạy, ghi baseline số order, cash, stock, loyalty, invoice và audit để so sánh sau từng case.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US17-01 | Happy path | Mở `/cash-ledger` và `/close-shift`; tạo ca UAT-17, bán tiền mặt, ghi thu 100.000 ₫ có lý do, hoàn tiền, đối soát và kết ca; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted; opening + sales + paid-in/out - refunds = expected cash; thiếu/thừa cần lý do; ledger bất biến và có actor/reason. | PASS — AUTOMATED | 2026-09-14: focused WebView partial/full/cancel correction tests passed 2/2; cash ledger shows refund −54.000 ₫ and paid-in 100.000 ₫ “Bổ sung tiền lẻ”. Three exact close-shift reconciliation cases passed for thiếu, thừa and khớp tiền. |
| US17-02 | Invalid/boundary | Kiểm tra actual cash `-1`, trống, `1.5`, vượt `999999999999`; thiếu/thừa không có lý do; hoàn tiền vượt số còn lại. | Mỗi lỗi bị chặn bằng thông báo field-local hoặc alert rõ ràng; nút kết ca không enable sai; không ghi một phần và baseline tài chính không đổi. | PASS — AUTOMATED | 2026-09-15: expanded boundary E2E checks exact field-local actual-cash and discrepancy-reason messages, `aria-invalid`, disabled close action and successful recovery after correction; all 14 focused executions passed. |
| US17-03 | Disabled/unavailable | Tắt **Bật sổ quỹ** trong `/settings`, kiểm navigation, direct `/cash-ledger`, sau đó quay lại bán hàng. | Link Sổ quỹ bị ẩn, direct route fail-closed tại `/access-denied`; bán hàng không liên quan vẫn hoạt động. | PASS — AUTOMATED | 2026-09-14: new `Disabled_cash_ledger_module_is_hidden_and_direct_route_is_denied` WebView test passed 1/1. |
| US17-04 | Permission denial | Đăng nhập tài khoản thiếu `CashManage`; kiểm navigation và direct `/cash-ledger`. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | PASS — AUTOMATED | 2026-09-14: focused `/cash-ledger` parameter of `Cashier_has_no_privileged_navigation_and_direct_route_is_denied` passed 1/1. |
| US17-05 | Restart/offline | Mở ca với actual cash biên, đóng/mở lại app cùng database; kết ca rồi restart và kiểm trạng thái mở ca mới. | Dữ liệu local phục hồi; không tự tạo movement/order trùng. | PASS — AUTOMATED | 2026-09-14: opening-cash boundary `0` and `999999999999` each completed current passing execution including restart; all three close-shift reconciliation cases passed through post-close restart. Network loss remains manual because this flow is local-only. |
| US17-06 | Failure/retry/recovery | Retry cùng idempotency key và đảo movement đã ghi thay vì sửa/xóa ledger cũ. | Kết quả đúng một lần; ledger gốc bất biến; expected cash chính xác và không double movement/refund. | PASS — AUTOMATED | 2026-09-14: focused Core tests passed 2/2; repeated partial-refund request returns the same correction, cash movement reversal retains the original row and repeated reversal returns the same reversal; expected cash is exactly 480.000 ₫. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/cash hoặc close shift/report`.
- **Dữ liệu synthetic tối thiểu:** ca UAT-17, opening cash 1.000.000, paid-in/out nhỏ. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** ghi thu/chi có lý do, bán tiền mặt, refund nếu có, đóng ca và đối chiếu. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** opening + sales + paid-in/out - refunds = expected cash; thiếu/thừa cần reason; ledger immutable/audit đầy đủ. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **movement theo ca bất biến và expected cash đối soát được**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewCommercialSafetyTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Automated evidence — 2026-09-15 complete mapped E2E rerun

- Full mapped `WebViewCommercialSafetyTests`: **6/6 passed, 0 failed, 0 skipped** in 2m13s; TRX `TestResults/us17-full-mapped-commercial-safety-e2e-20260915.trx`. The two directly relevant correction/ledger tests also passed independently **2/2** in 27s (`us17-cash-ledger-corrections-e2e-20260915.trx`).
- All opening/closing-cash boundary and reconciliation executions: **14/14 passed, 0 failed, 0 skipped** in 1m50s; TRX `TestResults/us17-all-cash-boundary-reconciliation-e2e-20260915.trx`.
- Cash-ledger permission, disabled toggle, and cash-ledger/report/close-shift surface audits were part of `TestResults/us05-us17-route-permission-quality-e2e-20260915.trx`: **14/14 passed** for the combined selection, including four widths for each relevant surface.
- Superseding field-error run: opening cash, closing cash and close-shift reconciliation selection **14/14 passed, 0 failed, 0 skipped** in 3m; TRX `TestResults/us17-expanded-field-errors-e2e-20260915.trx`. `Closing_cash_invalid_boundaries_disable_commit` now asserts exact visible errors plus accessible invalid state.
- Result: all six US-17 checklist categories have passing automated evidence. Manual till counting, native-DPI visual review and independent release sign-off remain pending.

## Automated evidence — 2026-09-14 focused rerun

- App under test: `C:/tmp/pos-build-us28-toggle-serial/Debug/net10.0-windows10.0.19041.0/win-x64/Pos.App.exe`; `POS_RUN_WEBVIEW_E2E=1` was set for every WebView execution.
- Commercial cash-ledger flows passed **2/2** in isolated runs: partial refund + cash-ledger paid-in, and full refund + paid-transaction cancellation with exact cash reversals.
- Closing-cash invalid boundaries passed **4/4**; close-shift thiếu/thừa/khớp reconciliation passed **3/3**; opening-cash `0` and maximum boundary both have current passing restart executions (**2/2 across focused run plus isolated startup-flake retry**).
- Disabled module passed **1/1** and cashier permission denial for `/cash-ledger` passed **1/1**.
- Focused Core idempotency/immutable-ledger tests passed **2/2**.
- Initial parallel/grouped attempts contained WebView startup timeouts and a checkout-code wait failure. They are not counted as passing evidence; checkout wait was stabilized to 15 seconds and every affected business assertion subsequently completed in a passing focused execution.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.
