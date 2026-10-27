# US-04 — In tem ly

> **2026-10-26 — RETEST REQUIRED (Development/schema 1; Product QA):** Footer and per-line print/reprint now disappear when label printing is disabled or unsupported, rather than allowing a click that reports “Tem đang tắt”. Recheck off/on, restart, empty/busy states, preview contents, selected-line reprint, failed send/retry and unchanged cart totals at 320/390/1280px. Printer-settings failure hides print actions without breaking sales. Unsupported LAN Client must not query printer settings. Historical PASS below predates this UI change; physical printer and manual UAT remain unverified. No new setting/schema/backup/migration; complete app publish/restart required. See [cart acceptance checklist](US-33-SALES-CHECKOUT-ORDERS-HISTORY-RECEIPTS.md).

> 2026-09-26: label-profile/reprint Windows WebView rerun 1/1 ([evidence](NOT-RUN-AUTOMATION-20260926.md)); no label-specific no-SettingsManage/no-SalesAccess denial scenario was selected. **US04-04 remains NOT RUN**; physical printer output and restricted-role UAT still required.

> **2026-09-25 E2E rerun:** MilkTea 10/10 (`us-retest-01-02-04-06-07-20260925.trx`). FnB label profile rerun class 28/29 due WebView restart bootstrap timeout; riêng label test 1/1 (`us-retest-fnb-label-isolated-20260925.trx`), không tính aggregate 29/29. Xem [ma trận retest](RETEST-E2E-20260925.md). Máy in tem thật, profile vật lý và manual US04 vẫn RETEST REQUIRED/NOT RUN tương ứng.

**Capability:** US-04 — In tem ly · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Automated 2026-09-20; physical UAT pending

> **CURRENT AUTOMATED EVIDENCE — 2026-09-20:** focused real-WebView cup-label run passed **2/2, 0 failed, 0 skipped** in `TestResults/us04-current-20260920.trx`; the expanded boundary scenario then passed in the **3/3** cross-story run `TestResults/remaining-manual-gap-e2e-final-20260920.trx`. Coverage includes disabled-state feedback, FilePreview content/sequence, profile persistence across restart, selected-line print/reprint, unchanged cart, and rejected copies/host/port/media boundaries without replacing the saved profile. This does not certify a physical TSPL printer, media alignment, native network disconnect/recovery, permission combinations or rapid-click idempotency.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US04-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `/ và /settings` cho in tem ly. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `SalesAccess / SettingsManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
- Bật/tắt đúng module được nêu trong từng case; nếu case cần provider/thiết bị thì chỉ dùng sandbox, preview, loopback hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic tối thiểu: món Trà sữa UAT-04, option Ít đá/50 đường, tên khách UAT04. Không dùng credential/token thật. Trước khi chạy, ghi baseline số order, cash, stock, loyalty, invoice và audit để so sánh sau từng case.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US04-01 | Happy path | Mở `/, label preview/printer`; tạo/chuẩn bị món Trà sữa UAT-04, option Ít đá/50 đường, tên khách UAT04; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công, audit/ledger liên quan có actor và lý do nếu màn hình yêu cầu; mỗi ly một label, có order/line/options/sequence; reprint không tạo order/line mới; line hủy không còn label active. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | RETEST REQUIRED | Automated 2026-09-20: FilePreview verifies two sequenced labels with order/product/option/note/service-location data and no financial content; selected-line print/reprint leaves the cart unchanged. Manual steps below remain required for cancelled-line behavior and physical output. |
| US04-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | PASS (AUTOMATED) | 2026-09-20 real-WebView coverage rejects copies `0/11`, blank host, port `65536`, width `39/101` and height `39/151`; invalid saves create no partial label profile and retain the previous FilePreview profile. Generic date/revision/duplicate-code checks do not apply to this profile. |
| US04-03 | Disabled/unavailable | Tắt module/toggle/provider sandbox hoặc mô phỏng unavailable được mô tả trong guide; với feature local luôn bật thì ghi không áp dụng và kiểm route/action fail-closed. | UI thể hiện unavailable rõ ràng, không báo thành công giả, không mutation/audit giả; phần bán hàng/local không liên quan vẫn hoạt động nếu có quyền. | RETEST REQUIRED | Historical 2026-09-20 evidence clicked the disabled feature and reported `Tem đang tắt`; since 2026-10-26 the expected result is **no footer or per-line print/reprint action**, and no preview write. Physical TCP disconnect/timeout and recovery are still manual. |
| US04-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `/, label preview/printer`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | NOT RUN | No label-specific permission-denial E2E is mapped. Run both the no-`SettingsManage` configuration check and no-`SalesAccess` sales/print check below. |
| US04-05 | Restart/offline | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | RETEST REQUIRED | Historical automated evidence: `Label_profile_persists_and_selected_line_reprint_does_not_duplicate_cart` performs a full process restart, reloads the saved device/transport/media profile, returns to local FilePreview, prints/reprints one selected line and verifies unchanged cart total and line count. |
| US04-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; nếu có bản ghi paid/published/posted thì thử sửa cùng version/revision. | Recovery rõ ràng; kết quả đúng một lần; bản ghi bất biến không bị sửa ngầm; không double cash/order/stock/point/invoice/ticket/export. | RETEST REQUIRED | Automated 2026-09-20 verifies an intentional selected-line reprint does not duplicate the cart. Rapid double-click, failed TCP send and one controlled retry still require manual evidence. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/, label preview/printer`.
- **Dữ liệu synthetic tối thiểu:** món Trà sữa UAT-04, option Ít đá/50 đường, tên khách UAT04. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** tạo cart/order có 2 ly khác option, preview/in tem, reprint một tem, hủy một line trước paid. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** mỗi ly một label, có order/line/options/sequence; reprint không tạo order/line mới; line hủy không còn label active. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **tạo preview/TSPL được đánh dấu, không đổi tài chính**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewFnbRoadmapTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Focused E2E rerun — 2026-09-25

With `POS_RUN_WEBVIEW_E2E=1`, current Debug Windows MAUI WebView label toggle/preview and profile validation/restart/selected-line reprint passed **2/2** (`tests/Pos.E2E.Tests/TestResults/other-us04-label-current.trx`). This does not cover US04-04 label-specific denial or physical TCP disconnect/rapid-click; manual statuses below remain unchanged. Full WebView suite deferred in favor of the two mapped label tests.

## Automated evidence — 2026-09-20 current-tree rerun

- `TestResults/us04-current-20260920.trx`: **2 passed / 0 failed / 0 skipped** in 22 seconds against the rebuilt real Windows MAUI WebView.
- `Cup_label_feature_toggle_and_preview_contain_complete_non_financial_snapshot` verifies disabled feedback, two labels (`1/2`, `2/2`), order/product/option/note/service-location fields and absence of invoice/payment/VAT content.
- `Label_profile_persists_and_selected_line_reprint_does_not_duplicate_cart` verifies copies `0/11`, blank host, port `65536`, width `39/101`, height `39/151`, no partial profile mutation, saved valid profile/media values across a full process restart, narrow layout, FilePreview print/reprint and unchanged cart total/line count.
- `TestResults/remaining-manual-gap-e2e-final-20260920.trx`: the expanded label scenario plus US-14 and US-33 additions passed **3/3**. The final strengthened label-only rerun passed **1/1** in `TestResults/us04-boundaries-atomic-final-20260920.trx`, additionally proving invalid label input cannot partially save adjacent receipt settings.
- The historical 2026-09-13 F&B run remains prior evidence only. The focused current run is sufficient for the two mapped software flows; the full WebView suite was not run because this change affects only cup-label evidence and one US-33 test synchronization.

## Phần bắt buộc kiểm thử manual và cách thực hiện

E2E dùng FilePreview và profile/database tạm nên **không** chứng minh máy in tem thật. Chạy các bước sau trên UAT profile đã backup, với endpoint và dữ liệu synthetic; không dùng cửa hàng đang bán:

1. **Output vật lý — US04-01:** cấu hình đúng model TSPL test, IP/port `9100`, khổ tem và số bản; tạo hai ly cùng món nhưng option/note khác nhau rồi in. Đếm đúng hai tem, đọc được tiếng Việt, đúng thứ tự `1/2` và `2/2`, không bị cắt chữ/lệch khổ. Ghi ảnh đã redaction và model/firmware/media.
2. **Reprint và line hủy — US04-01:** in lại đúng một line và xác nhận chỉ thêm đúng một tem có dấu `IN LẠI`; cart/order không tăng line. Xóa một line trước paid rồi in phần còn lại; không được sinh tem active cho line đã xóa.
3. **Khổ tem vật lý — US04-01:** sau khi cấu hình một width/height hợp lệ ở sát biên hỗ trợ, xác nhận media thật không cắt nội dung và profile vẫn đúng sau khi mở lại Settings. Các boundary không hợp lệ của US04-02 đã được tự động hóa; chỉ lặp manual khi model/driver có giới hạn riêng.
4. **Thiết bị unavailable/recovery — US04-03/06:** tắt máy in hoặc ngắt LAN, nhấn in một lần và xác nhận có lỗi, không có success giả và không đổi order/cash/stock/loyalty. Khôi phục kết nối rồi retry đúng một lần; chỉ một batch tem được in.
5. **Quyền — US04-04:** tài khoản thiếu `SettingsManage` không được xem/sửa cấu hình printer qua navigation hoặc direct `/settings`; tài khoản thiếu `SalesAccess` không được vào `/` hoặc kích hoạt in tem. Đối chiếu không có preview/job/audit giả.
6. **Rapid click/restart — US04-05/06:** double-click nhanh nút in và nút reprint khi job đang chạy; mỗi thao tác chủ ý chỉ tạo một batch. Đóng hẳn app, mở lại cùng UAT profile khi offline, kiểm profile còn nguyên; sau khi nối lại máy in, một retry không được phát lại job cũ ngoài ý muốn.
7. **Đối chiếu và cleanup:** so baseline order, cash, stock, loyalty, invoice và audit trước/sau; in tem không được tạo thanh toán hoặc ledger. Khôi phục toggle/profile, xóa file preview tạm sau khi giữ evidence, đóng ca test và ghi kết quả từng dòng checklist.

Không chuyển US04-01/03/04/06 sang `PASS` cho đến khi tester độc lập ghi đủ evidence tương ứng. US04-02 đã có PASS tự động cho toàn bộ boundary áp dụng ở UI hiện tại. Không cần lặp lại các điều kiện generic về ngày, revision hay mã trùng vì current label profile không có các trường đó.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.