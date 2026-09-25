# US-14 — Đơn giao hàng/online

> **2026-09-25 E2E rerun:** OnlineOrder 2/2 (`us-retest-10-11-13-14-20260925.trx`); [chi tiết](RETEST-E2E-20260925.md). Live đối tác và manual US14 RETEST REQUIRED; không coi synthetic import là chứng nhận provider.

**Capability:** US-14 — Đơn giao hàng/online · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Automated + user UAT 2026-09-20; production-provider integration pending

> Trạng thái chứng cứ: local neutral-adapter software flows have current real-WebView evidence. Phần ký xác nhận bên dưới còn trống; không dùng automated evidence để suy ra chứng nhận production provider, thiết bị hoặc máy sạch.

> **2026-09-25 — RETEST REQUIRED:** Subscription sales gate added to `OnlineOrderService.ImportAsync` and `CompleteAsync`, wired to the signed local status in desktop DI. Core focused order/LAN/entitlement selection 41/41 includes expired paid-tier intake/completion denial without new order and recovery after renewal, but uses a synthetic licence status. Earlier PASS entries below are historical, not current UAT for subscription tiers. Retest US14-01…06 with imported signed Mini/Lite/Standard/Pro, pending paid provider order during expiry, network outage/restart/idempotency, reports/audit; no live provider or independent run yet. Schema/config/secrets unchanged; rebuild/restart desktop and back up before update. Owner Product QA.

> **2026-09-25 kitchen addendum:** Online intake/payment on an entitled sales tier remains separate from optional kitchen ticket dispatch. A paid period without `kitchen` no longer sends tickets automatically; verify no phantom ticket, unchanged accepted order, and recovery after licence upgrade. Focused Core kitchen gate 31/31; online WebView not rerun for this addendum. US14 manual RETEST REQUIRED, pilot OFF, schema/config unchanged; rebuild/restart and backup first.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US14-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `/online-orders` cho đơn giao hàng/online. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `SalesAccess`, một không có quyền; mở ca nếu màn hình yêu cầu.
- Bật/tắt đúng module được nêu trong từng case; nếu case cần provider/thiết bị thì chỉ dùng sandbox, preview, loopback hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic tối thiểu: đơn ngoài UAT-14, khách 0900000014, món mapped/unmapped. Không dùng credential/token thật. Trước khi chạy, ghi baseline số order, cash, stock, loyalty, invoice và audit để so sánh sau từng case.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US14-01 | Happy path | Mở `/online-orders, /history`; tạo/chuẩn bị đơn ngoài UAT-14, khách 0900000014, món mapped/unmapped; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công, audit/ledger liên quan có actor và lý do nếu màn hình yêu cầu; mã đơn ngoài idempotent; unmapped bị pending rõ; fee/discount/channel/customer snapshot; cancel/refund không nhân đôi. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | RETEST REQUIRED | Real-WebView: missing mapping → attention queue → reprocess → preparing → provider-paid completion → delivery order/report; separate flow verifies valid import and reasoned cancellation. Production delivery-provider certification remains manual/external. |
| US14-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | RETEST REQUIRED | `Import_boundaries_duplicate_delivery_and_cancel_are_safe_and_persist_after_restart` rejects quantity `0/100`, negative payment, conflicting duplicate payload and too-short cancel reason without partial orders. Date/revision fields are not exposed by the current adapter form. |
| US14-03 | Disabled/unavailable | Tắt module/toggle/provider sandbox hoặc mô phỏng unavailable được mô tả trong guide; với feature local luôn bật thì ghi không áp dụng và kiểm route/action fail-closed. | UI thể hiện unavailable rõ ràng, không báo thành công giả, không mutation/audit giả; phần bán hàng/local không liên quan vẫn hoạt động nếu có quyền. | RETEST REQUIRED | User confirmed 2026-09-20: disabling Online Orders hides its navigation/direct surface as expected while unrelated local sales remains usable. Current build has no production Grab/ShopeeFood adapter to certify. |
| US14-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `/online-orders, /history`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | RETEST REQUIRED | 2026-09-13: focused WebView permission run passed for `/online-orders` direct route/navigation as part of `WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied`; cashier link hidden and direct URL denied. |
| US14-05 | Restart/offline | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | RETEST REQUIRED | A fully cancelled neutral-adapter order survives native-process restart with status, version and cancellation reason unchanged. The flow is local and requires no network. |
| US14-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; nếu có bản ghi paid/published/posted thì thử sửa cùng version/revision. | Recovery rõ ràng; kết quả đúng một lần; bản ghi bất biến không bị sửa ngầm; không double cash/order/stock/point/invoice/ticket/export. | RETEST REQUIRED | Identical provider delivery of the same external ID/payload remains exactly one row; the same ID with changed quantity/payment is rejected, then cancellation increments the version exactly once and persists across restart. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/online-orders, /history`.
- **Dữ liệu synthetic tối thiểu:** đơn ngoài UAT-14, khách 0900000014, món mapped/unmapped. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** nhận/import đơn giao hàng, map món/option, accept, đẩy bếp, mark paid/fulfilled/cancel. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** mã đơn ngoài idempotent; unmapped bị pending rõ; fee/discount/channel/customer snapshot; cancel/refund không nhân đôi. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **mapping và lifecycle theo kênh; tách thanh toán ngoài hệ thống**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewOnlineOrderTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Automated evidence — current passing runs

- `TestResults/us14-online-orders-final3.trx`: existing real-WebView lifecycle passed **1/1**, covering mapping exception, reprocess, preparation, provider-paid completion and delivery channel/payment reporting.
- `TestResults/remaining-manual-gap-e2e-final-20260920.trx`: the new boundary/idempotency/restart scenario plus the mapped US-04/US-33 additions passed **3/3, 0 failed/skipped**. The US-14 test covers quantity/payment boundaries, zero partial rows, exact duplicate delivery, conflicting duplicate rejection, cancel validation and native restart persistence.
- US14-03 is PASS from user UAT confirmation on 2026-09-20 for the local module-toggle/unavailable behavior. Production delivery-provider API/contract/reconciliation remains external integration work and is not claimed by this local adapter evidence.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.
