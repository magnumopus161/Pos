# US-06 — Khách hàng

> **RETEST REQUIRED — 2026-12-11 Uno customer editor layout:** dense customer rows now use three readable columns across three rows rather than five inputs and actions in one clipped row. Retest create/edit, long names/phones/emails/tier values, disabled/archived state, validation, save/history/archive/restore, narrow/desktop and keyboard/screen-reader labels. External focused Uno flow still fails its pre-existing UIA Text assertion after saving one customer; no manual PASS restored. No schema/config/backup impact.

> **2026-10-09 LAN customer-access policy — RETEST REQUIRED:** Remote loyalty balance/history reads and redemption reservation now require CustomersLookup or CustomersManage in addition to sales/checkout access; known customer IDs alone are not authorization. App dispatcher regressions pass within `LanRemoteServiceTests` 9/9, but native protocol/manual role checks remain part of the current RETEST. No customer data/schema/config/backup-format change.

> **2026-09-25 E2E rerun:** nhóm AuthTablesCustomersRegression 10/11 (lỗi URL first-run cũ, đã cập nhật test và rerun 1/1); flow khách hàng không lỗi trong batch. [Chi tiết/TRX](RETEST-E2E-20260925.md). Manual phân trang/permission US06 còn RETEST REQUIRED.

> **2026-09-25 UI retest:** `/customers` bỏ icon mũi tên trái rời khỏi nút **Trước**. US06-01…06 đã RETEST REQUIRED; kiểm phân trang đầu/cuối, filter, desktop/màn hẹp/bàn phím khi danh sách có 2+ trang. Static App contract 20/20, WebView duplicate customer 1/1; manual phân trang chưa xác nhận. Owner Product QA; dev/schema 1, không đổi dữ liệu/cấu hình/backup; cập nhật desktop và khởi động lại.


> **2026-09-25 — RETEST REQUIRED (US06):** Signed subscription gates now hide selected in-page actions and deny the table/customer write interfaces after expiry or on a missing module. Sales promo/coupon/loyalty controls and automatic kitchen dispatch change with the tier; verify Mini/Lite/Standard/Pro, invalid/expired licence, staff permissions, direct store/actions, retry/restart and no partial SQLite writes. Core 31/31 focused (including table/customer denial and kitchen skip), Windows MAUI synthetic signed tier/actions 1/1 (`subscription-actions-second.trx`); raw SQLite and other background writers are **not fully gated**. Historical PASS below is not current evidence. Owner Product QA, dev/schema 1, rebuild/restart desktop, backup before update; no config/secret/schema changes.

**Capability:** US-06 — Khách hàng · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-09-11 (manual US06-02; focused WebView E2E US06-04/05/06)

> Trạng thái chứng cứ: hướng dẫn đã được làm rõ bằng checklist thao tác cụ thể; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
>
> **RETEST REQUIRED — 2026-09-11:** quản lý khách hàng đã chuyển khỏi `/settings` sang route `/customers` và dùng quyền mới `CustomersManage`. `CustomersLookup` chỉ dành cho tra cứu/tạo nhanh trong luồng bán hàng; `SettingsManage` không còn ngầm cho phép sửa hồ sơ khách hàng.
>
> **Kết quả retest — 2026-09-11:** người dùng xác nhận US06-01 OK sau khi sửa Lịch sử/Lưu trữ và chuẩn hóa danh sách `/customers` với tìm kiếm, lọc, phân trang và khôi phục hồ sơ.

> 2026-09-24 checkout UI review: customer association remains at the sales workspace; checkout removes the disabled customer field, not the paid-order CustomerSnapshot. The focused real-WebView `Customer_create_search_attach_checkout_and_history_snapshot_persist` and checkout edge tests passed in `checkout-customer-edge.trx` (6/6), including a paid order retaining its customer snapshot with the new note dialog. US06-05 automated-only mapping has current evidence; independent manual customer/profile UAT still requires retest where previously marked RETEST REQUIRED. No schema/config/permissions change; desktop rebuild only. Owner: Product QA.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US06-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `/customers` cho quản lý hồ sơ và lịch sử mua hàng; kết hợp `/` để kiểm tra tra cứu/tạo nhanh và snapshot khách hàng trên đơn. LAN drafts cũng chỉ nhận `CustomerId` khi actor có `CustomersLookup` hoặc `CustomersManage` và license hiện tại cho phép `CustomerProfiles`; thử request trực tiếp với một ID active đã biết, không chỉ dựa vào nút bị ẩn trên UI. Ngoài phạm vi: thay đổi quyền mặc định, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Ba tài khoản synthetic: một có `CustomersManage`, một chỉ có `CustomersLookup`, và một không có hai quyền này; mở ca nếu màn hình yêu cầu.
- Bật/tắt đúng module được nêu trong từng case; nếu case cần provider/thiết bị thì chỉ dùng sandbox, preview, loopback hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic tối thiểu: khách UAT-06, SĐT 0900000006, email synthetic, tag/hạng test. Không dùng credential/token thật. Trước khi chạy, ghi baseline số order, cash, stock, loyalty, invoice và audit để so sánh sau từng case.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US06-01 | Happy path | Mở `/customers, /, /history`; tạo/chuẩn bị khách UAT-06, SĐT 0900000006, email synthetic, tag/hạng test; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công, audit/ledger liên quan có actor và lý do nếu màn hình yêu cầu; customer snapshot trên order giữ nguyên; duplicate phone bị xử lý rõ; loyalty/customer ledger không trùng. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | RETEST REQUIRED | Người dùng xác nhận OK ngày 2026-09-11 sau khi sửa Lịch sử/Lưu trữ và chuẩn hóa danh sách khách hàng. E2E tìm kiếm, phân trang, lưu trữ/khôi phục cũng passed. 2026-09-23: shared PosDatePicker/Calendar day callback and cross-month navigation changed; manually retest date selection, save, restart and downstream on the current build. |
| US06-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | RETEST REQUIRED | Manual 2026-09-11: người yêu cầu xác nhận “US06-02 ok”. 2026-09-23: shared PosDatePicker/Calendar day callback and cross-month navigation changed; manually retest date selection, save, restart and downstream on the current build. |
| US06-03 | Disabled/unavailable | Tắt module/toggle/provider sandbox hoặc mô phỏng unavailable được mô tả trong guide; với feature local luôn bật thì ghi không áp dụng và kiểm route/action fail-closed. | UI thể hiện unavailable rõ ràng, không báo thành công giả, không mutation/audit giả; phần bán hàng/local không liên quan vẫn hoạt động nếu có quyền. | RETEST REQUIRED | 2026-09-11: E2E `Disabled_customer_module_hides_navigation_sales_lookup_and_direct_route_across_restart` passed 1/1 sau bản sửa refresh sidebar; xác nhận cập nhật sidebar ngay lập tức, ẩn lookup, chặn direct route và lưu trạng thái qua restart. 2026-09-25: subscription module/action/write change; retest on this build. |
| US06-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation/direct URL `/customers, /, /history`; POST trực tiếp LAN draft với CustomerId active đã biết khi thiếu `CustomersLookup`/`CustomersManage`, rồi lặp với quyền đủ nhưng license thiếu `CustomerProfiles`; gọi `/api/v1/services` để đọc loyalty balance/history theo known customer ID khi thiếu `CustomersLookup`/`CustomersManage`. | Link/action bị ẩn hoặc Access denied; direct request trả 401 khi thiếu quyền và 403 khi thiếu module; không đọc hồ sơ/loyalty ledger hoặc ghi bill, receipt, audit hay workspace event. | RETEST REQUIRED | 2026-09-11: customer direct-route case trong `Cashier_has_no_privileged_navigation_and_direct_route_is_denied` passed; focused matrix 10/10 passed. 2026-09-25: subscription module/action/write change; retest on this build. Direct LAN known-ID/module denial is covered in the refreshed native draft/preparation run 41/41; generic remote loyalty-read denial is covered by App dispatcher regressions. Manual role confirmation remains pending. |
| US06-05 | Restart/offline | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | RETEST REQUIRED | 2026-09-11: `Customer_create_search_attach_checkout_and_history_snapshot_persist` passed; tạo/gắn khách, thanh toán, restart rồi xác nhận order snapshot và lịch sử local. Không có cloud dependency trong flow này. 2026-09-25: subscription module/action/write change; retest on this build. |
| US06-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; nếu có bản ghi paid/published/posted thì thử sửa cùng version/revision. | Recovery rõ ràng; kết quả đúng một lần; bản ghi bất biến không bị sửa ngầm; không double cash/order/stock/point/invoice/ticket/export. | RETEST REQUIRED | 2026-09-11: `Customer_history_archive_and_duplicate_failure_retry_are_actionable` passed; duplicate phone fail closed, giữ input để sửa/retry và cuối cùng chỉ có đúng một hồ sơ active. 2026-09-25: subscription module/action/write change; retest on this build. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/customers, /, /history`.
- **Dữ liệu synthetic tối thiểu:** khách UAT-06, SĐT 0900000006, email synthetic, tag/hạng test. Ghi mã record/order/bill để đối chiếu lại sau restart.
- **Happy path:** tạo khách, tìm kiếm theo tên/SĐT, sửa thông tin, gắn vào đơn, xem lịch sử mua, archive/restore nếu có. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử field bắt buộc trống, mã/tên/SĐT trùng, giá trị âm hoặc không đúng VND nguyên/số nguyên, ngày/giờ đảo ngược nếu có, record archived/disabled. Kỳ vọng lỗi rõ và không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle thì tắt rồi xác nhận UI fail closed; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và kiểm route permission thay thế.
- **Permission denial:** đăng nhập tài khoản thiếu quyền, kiểm link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không mutation.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng profile/database, ngắt mạng nếu flow không cần provider.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket trùng.
- **Đối chiếu downstream:** customer snapshot trên order giữ nguyên; duplicate phone bị xử lý rõ; loyalty/customer ledger không trùng. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **lưu hồ sơ, snapshot đã che PII và lịch sử mua**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; `Customer_create_search_attach_checkout_and_history_snapshot_persist`, `Customer_history_archive_and_duplicate_failure_retry_are_actionable`, và customer case của `Cashier_has_no_privileged_navigation_and_direct_route_is_denied`; chạy với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.