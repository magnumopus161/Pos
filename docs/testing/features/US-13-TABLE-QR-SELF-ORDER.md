**Capability:** US-13 table QR self-order · **App/schema:** current Development / schema 1 · **Owner:** Product QA · **Last verified:** automated evidence last recorded 2026-09-27; impacted LAN checkout retest required 2026-10-08 · **Manual:** NOT RUN / RETEST REQUIRED.

# US-13 — QR tự gọi món tại bàn

> **RETEST REQUIRED — 2026-09-27 active order code (Product QA/schema 1):** Bàn Occupied/AwaitingPayment gắn mã đơn không cho ghi trạng thái cũ xóa/thay mã. Guest QR→staff open bill WebView 1/1 (`lan-active-code-guest-20260927.trx`), Core 27/27; chưa chạy toàn bộ guest/thiết bị/checkout/hủy/khôi phục sau thay đổi này. Thử invalid QR, quyền, đơn/ca đồng thời, retry/restart, audit/báo cáo, cleanup bằng UAT độc lập. Không đổi schema/config/backup, cần binary mới/restart.

> **RETEST REQUIRED — 2026-09-27 (Product QA/schema 1):** Store từ chối đổi trạng thái nếu bàn Cần dọn đang giữ mã đơn đã thanh toán, để thao tác cũ không ghi đè mã đơn. Self-order đang dùng cùng `SetTableStatusAsync`; kiểm tra lại tạo yêu cầu, retry, chọn bàn còn đơn, thanh toán rồi dọn, quyền, restart, history/audit và thiết bị LAN. Core bàn/đơn 24/24 (`lan-status-paid-core-20260927.trx`), WebView checkout + transfer 2/2 (`lan-status-paid-webview-20260927.trx`); SelfOrder + DynamicQr synthetic WebView đã chạy lại 7/7 (`lan-status-selforder-qr-20260927.trx`), UAT điện thoại LAN chưa chạy. Không đổi cấu hình/schema/backup; binary mới/restart. Manual US13-01..06 chưa được ký PASS.

> **2026-09-25 E2E rerun:** SelfOrder 3/3 (`us-retest-10-11-13-14-20260925.trx`); [chi tiết](RETEST-E2E-20260925.md). Chưa kiểm điện thoại/firewall LAN thật hoặc independent UAT; manual US13 RETEST REQUIRED.

**Capability:** US-13 — QR tự gọi món tại bàn · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last manual evidence:** 2026-09-14 (superseded) · **Latest regression:** 2026-09-25 — Windows waiter/self-order 7/7 · **Current manual status:** US13-01..06 RETEST REQUIRED

> Trạng thái chứng cứ: hướng dẫn đã được làm rõ bằng checklist thao tác cụ thể; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.

> **2026-09-25 addendum:** Automatic kitchen dispatch now checks the paid `kitchen` module and leaves preparation lines unsent when missing, while Standard self-order still accepts its entitled request. Retest order acceptance separately from ticket creation, restart/retry after a later licence change and unchanged SQLite tickets. Core kitchen dispatch suppression 1/1 (focused group 31/31); LAN E2E not rerun for this change. Manual US13-01…06 remain RETEST REQUIRED.

> **2026-09-25 — RETEST REQUIRED (development/schema 1):** Thay đổi kiểm module thuê bao tại server của QR self-order (tạo yêu cầu) ảnh hưởng tất cả ca US13-01…06. PASS lịch sử bên dưới không còn là chứng cứ của build mới. Test lại gói Mini/Lite/Standard/Pro bằng licence đã ký, token/permission, restart, replay/idempotency, mutation và downstream audit. Core waiter/self-order chọn lọc 13/13 chỉ dùng trạng thái synthetic, không thay thế UAT/LAN/thiết bị. Owner Product QA; Store/Android chưa chạy. Không có config/schema/secret/định dạng backup mới; backup trước khi cập nhật, build/restart desktop.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US13-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Shared Razor UI — 2026-09-14, Development / QA

US13-01 and US13-02 are **PASS** from user confirmation. US13-03..06 are **PASS (AUTOMATED)** on the current build; physical Safari/iPhone and production LAN/firewall rehearsal remain separate deployment follow-up. All 9 mapped WebView E2E tests passed again after separating US28 from this route on 2026-09-14. Guest web renders actual Razor/library components; app and guest share sales workspace, product tile and option choice. No public Blazor circuit, staff router or `unsafe-eval`. Guest menu reads assigned available DB options/toppings with the same product-assignment required rules, and the configurator exposes visible quantity +/- controls plus the numeric field.

### Kết quả automated hiện tại

| Test case | Kết quả automated | Evidence chính |
|---|---|---|
| US13-01 Happy path | **PASS** | QR guest mobile 390×844; 13 lựa chọn; số lượng/ghi chú; server pricing; request xuất hiện real-time; xác nhận vào bill; hướng dẫn và link **Mở bill đang mở**. |
| US13-02 Invalid/boundary | **PASS** | Chặn thiếu bàn/món, quantity 0, bàn disabled, option giả và lý do từ chối trống. |
| US13-03 Disabled/unavailable | **PASS** | Tắt module sẽ ẩn navigation, chặn direct route và không làm hỏng màn bán hàng. |
| US13-04 Permission denial | **PASS** | Cashier không thấy navigation và bị chặn khi mở trực tiếp `/self-orders`; token bị thu hồi không truy cập được. |
| US13-05 Restart/offline | **PASS** | Pending request tồn tại sau restart, chỉ xác nhận một lần và bill vẫn mở lại được. |
| US13-06 Failure/retry/recovery | **PASS** | Mất response rồi retry không tạo trùng; cùng idempotency key nhưng payload khác bị từ chối. |

Tổng lượt chạy hiện tại sau khi tách US28: **9 passed / 0 failed / 0 skipped** trong **2m29s**. Bao gồm 3 workflow `WebViewSelfOrderTests`, 4 responsive surface tests ở 1440/1024/390/320 px, 1 cashier permission test và 1 disabled-module test. `SelfOrderTests` cũng **PASS 6/6**; focused component tests kết thúc thành công. Chi tiết lệnh và mapping nằm trong mục **Automated evidence** bên dưới.

Cập nhật 2026-09-25: US13-01…06 hiện `RETEST REQUIRED` do kiểm quyền thuê bao tại server; PASS bên trên chỉ là bằng chứng lịch sử. Physical Safari/iPhone, LAN/firewall và clean-profile deployment rehearsal vẫn là giới hạn vận hành riêng, không được suy ra từ E2E.

## Phạm vi

Kiểm thử thủ công `/self-orders` cho QR tự gọi món tại bàn. Khách **không cài app**: nhân viên in/dán một QR cửa hàng chứa URL web LAN, khách quét bằng camera điện thoại hoặc trình đọc QR, mở bằng trình duyệt trên cùng mạng cửa hàng, chọn đúng khu vực/bàn trên web, chọn món và gửi yêu cầu. QR không tự hết hạn theo giờ; chỉ ngưng dùng khi nhân viên **Thu hồi** hoặc phát hành lại QR cửa hàng. POS định giá lại ở server; yêu cầu luôn vào hàng chờ để nhân viên xác nhận vào bill. Ngoài phạm vi: app khách hàng native, mở port trực tiếp ra Internet, thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `SettingsManage / khách có token`, một không có quyền; mở ca nếu màn hình yêu cầu.
- Bật/tắt đúng module được nêu trong từng case; nếu case cần provider/thiết bị thì chỉ dùng sandbox, preview, loopback hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic tối thiểu: bàn QR-UAT-13, món QR UAT-13, token bàn test. Không dùng credential/token thật. Trước khi chạy, ghi baseline số order, cash, stock, loyalty, invoice và audit để so sánh sau từng case.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US13-01 | Happy path | Mở `/self-orders`; tạo/chuẩn bị bàn QR-UAT-13, món QR UAT-13, token test; dùng **Tạo QR cửa hàng**; quét/mở link QR bằng trình duyệt điện thoại hoặc browser test trên cùng LAN; khách chọn đúng khu vực/bàn trên web; gửi order; không bấm refresh và quan sát request tự xuất hiện; nhân viên xác nhận vào bill; mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công, request mới tự xuất hiện ngay trên màn hình nhân viên; server reprice không tin giá client; QR đang dùng không tự hết hạn, chỉ bị chặn sau khi Thu hồi/phát hành lại; một request chỉ vào bill một lần. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | RETEST REQUIRED | User confirmed US13-01 OK on 2026-09-14. Current 9/9 US13 WebView run also verifies mobile 390px guest UI, 13 assigned options, scroll to quantity/note, server total, lost-response retry, immediate staff update, accept into bill, explicit next-step copy/link, reject validation/close and persisted bill. Physical phone/LAN scan remains manual UAT. |
| US13-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | RETEST REQUIRED | User confirmed US13-02 OK on 2026-09-14. Automated coverage also verifies invalid guest table/cart/quantity, disabled table, forged option, changed idempotency payload and revoked token are blocked without partial mutation; field-local option spacing is covered by `GuestOrderPageTests`. |
| US13-03 | Disabled/unavailable | Tắt module/toggle/provider sandbox hoặc mô phỏng unavailable được mô tả trong guide; với feature local luôn bật thì ghi không áp dụng và kiểm route/action fail-closed. | UI thể hiện unavailable rõ ràng, không báo thành công giả, không mutation/audit giả; phần bán hàng/local không liên quan vẫn hoạt động nếu có quyền. | RETEST REQUIRED | 2026-09-14 post-split run: `Disabled_self_order_module_is_hidden_and_direct_route_is_denied` passed; disabling US13 hides only QR self-order while `/waiter-devices` and its navigation remain available. The independent LAN switches are also covered by the US28 regression run; disabling QR self-order hides navigation, denies direct `/self-orders`, and leaves sales usable. |
| US13-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation/direct URL trên `/self-orders`, kiểm link QR hợp lệ/revoked bằng browser khách, và thử submit/action nếu nút còn hiện do cache. | Link/action quản trị bị ẩn hoặc Access denied; link khách chỉ thấy menu theo token hợp lệ; token revoked hoặc bị rotate không đọc/ghi dữ liệu; không tạo mutation/audit giả. | RETEST REQUIRED | 2026-09-14 current automated run: cashier `/self-orders` permission-denial test passed; guest links remain token-scoped and the self-order workflow verifies revoked-token blocking. |
| US13-05 | Restart/offline | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | RETEST REQUIRED | 2026-09-14 current automated run: `Invalid_retry_and_restart_recovery_are_fail_closed_and_idempotent` passed; pending request survives app restart, is confirmed once, and appears in `/bills`. |
| US13-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; nếu có bản ghi paid/published/posted thì thử sửa cùng version/revision. | Recovery rõ ràng; kết quả đúng một lần; bản ghi bất biến không bị sửa ngầm; không double cash/order/stock/point/invoice/ticket/export. | RETEST REQUIRED | 2026-09-14 current automated run: lost response retry and repeated API submit return one request; changed payload with the same key is rejected. `SelfOrderTests` passed 6/6 for pricing, assignment rules, revoke/rotate, fail-closed validation and idempotency. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/self-orders` cho nhân viên; link QR web dạng `http(s)://<máy POS hoặc IP LAN>/order/<token>` cho khách. Khách dùng camera/trình đọc QR + trình duyệt, **không cài app**.
- **Dữ liệu synthetic tối thiểu:** bàn QR-UAT-13, món QR UAT-13, token test. Ghi lại mã request/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** vào `/settings` → **QR tự gọi món qua LAN**, bật LAN self-order, để trống URL LAN để app tự dò IP máy POS hoặc nhập URL thủ công khi máy có nhiều mạng/VPN, khởi động lại app nếu vừa đổi cấu hình; dùng **Tạo QR cửa hàng** để in/dán một QR dùng chung; mở link khách bằng browser/điện thoại trong cùng mạng, chọn đúng khu vực/bàn trên web, chọn món và gửi yêu cầu; không bấm refresh, xác nhận hàng chờ tự xuất hiện ngay trên `/self-orders`, rồi nhân viên xác nhận vào bill. Sau thao tác lưu, mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** server reprice không tin giá client; QR không tự hết hạn theo giờ; token bị thu hồi hoặc rotate bị chặn; một request chỉ vào bill một lần. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **token hash + revoke/rotate; POS định giá và deduplicate request**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; complete US13 filter: `FullyQualifiedName~WebViewSelfOrderTests|Name~Disabled_self_order_module_is_hidden_and_direct_route_is_denied|Name~self-orders` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Automated evidence

- 2026-09-14 current post-US28-split run: `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-build-us13-us28-split/bin/Pos.App/debug_net10.0-windows10.0.19041.0_win-x64/Pos.App.exe dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-build --filter "FullyQualifiedName~WebViewSelfOrderTests|Name~Disabled_self_order_module_is_hidden_and_direct_route_is_denied|Name~self-orders" ...` — **9/9 passed, 0 failed, 0 skipped, 2m29s**. TRX local: `tests/Pos.E2E.Tests/TestResults/us13-after-us28-split-2026-09-14.trx` (TestResults là artifact được git-ignore theo policy).
- 2026-09-13 historical run: `WebViewSelfOrderTests` — **3/3 passed**.
- 2026-09-14 `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore --filter FullyQualifiedName~SelfOrderTests ...` — **6/6 passed**.
- The 9-test run contains 3 `WebViewSelfOrderTests`, 4 responsive `/self-orders` surface tests, 1 cashier permission test and 1 disabled-module test; these tests were executed, not inferred or skipped.
- Evidence covers LAN host enabled by configuration, QR rendered with scanner-safe white background, one shop QR opening a real browser/API page without CSP-blocked style/script/image/`eval` console errors, customer-selectable area/table list excluding disabled tables, no time-expiry copy, guest menu server-pricing (`42.000 ₫`), guest submit with table id/quantity/note, staff queue showing `Chờ xác nhận`, staff `Xác nhận`, request becoming `Đã vào bill`, `/bills` showing the resulting QR/open bill, invalid no-item/disabled-table/forged-option errors, revoke/rotate fail-closed behavior, restart persistence, idempotent retry, and optional-module/permission fail-closed behavior. The guest page avoids Safari-15-risky syntax/APIs and CSP `eval` requirements in the critical path by using app CSS/theme assets, static ES5-style script, `XMLHttpRequest`, guarded `crypto.randomUUID` fallback, and an E2E browser check that the page leaves `Đang tải thực đơn…`. Manual UAT on a real iOS/Safari 15 device and real LAN/firewall/device conditions remains required.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.

> 2026-09-14: US13-01/02 được người dùng xác nhận **PASS**; US13-03/04/05/06 là **PASS (AUTOMATED)** và toàn bộ mapping đạt **9/9, không skipped** sau khi tách route quản trị US28. Điện thoại/Safari thật, LAN/firewall vật lý và clean-profile deployment rehearsal vẫn chưa chạy.
