# US-28 — Mobile waiter qua LAN

> **2026-09-25 E2E rerun:** Waiter 4/4 (`us-retest-27-28-32-20260925.trx`); [chi tiết](RETEST-E2E-20260925.md). Browser loopback không thay thế điện thoại/firewall LAN thật; manual US28 RETEST REQUIRED.

**Capability:** US-28 — Mobile waiter qua LAN · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last manual evidence:** 2026-09-15 (superseded) · **Latest automated regression:** 2026-09-25 — Windows WebView waiter/self-order 7/7 · **Current manual status:** US28-01..06 RETEST REQUIRED

> Trạng thái chứng cứ: UAT 2026-09-15 và waiter E2E 4/4 là lịch sử trước thay đổi kiểm quyền thuê bao. Regression WebView 7/7 không thay thế kiểm tra LAN trên thiết bị, clean-machine deployment, firewall/security review hoặc ký duyệt GA.

> **2026-09-25 — RETEST REQUIRED (development/schema 1):** Thay đổi kiểm module thuê bao tại server của waiter LAN (tạo/sửa bill) ảnh hưởng tất cả ca US28-01…06. PASS lịch sử bên dưới không còn là chứng cứ của build mới. Test lại gói Mini/Lite/Standard/Pro bằng licence đã ký, token/permission, restart, replay/idempotency, mutation và downstream audit. Core waiter/self-order chọn lọc 13/13 chỉ dùng trạng thái synthetic, không thay thế UAT/LAN/thiết bị. Owner Product QA; Store/Android chưa chạy. Không có config/schema/secret/định dạng backup mới; backup trước khi cập nhật, build/restart desktop.

> **2026-09-25 kitchen addendum:** Standard waiter writes remain entitled but automatic kitchen dispatch now skips tickets if the new period has no `kitchen`, without marking cart lines sent. Retest LAN bill creation/edit versus ticket persistence, restart and upgrade; focused Core kitchen 31/31, waiter WebView not rerun for this addendum. Manual US28 RETEST REQUIRED, pilot OFF; no config/schema/secret change, rebuild/restart and backup first.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US28-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công route quản trị độc lập `/waiter-devices` và waiter client `/waiter` cho mobile waiter qua LAN. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `WaiterAccess / SettingsManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
- US28 sẵn sàng tự động, không có công tắc/cấu hình HTTPS trong Settings; chỉ dùng HTTP trên private LAN hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic tối thiểu: thiết bị waiter UAT-28, bàn UAT-28, QR ghép nối/pairing code test. Không dùng credential/token thật. Trước khi chạy, ghi baseline số order, cash, stock, loyalty, invoice và audit để so sánh sau từng case.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US28-01 | Happy path | Mở `/waiter-devices` và waiter client HTTP `/waiter`; tạo thiết bị waiter UAT-28, bàn UAT-28 và QR ghép nối test; quét QR để pair; chọn bàn, cấu hình món và lưu; xác nhận giỏ được xóa và về Chọn bàn; chọn lại bàn, cập nhật bill từ client khác và quan sát cả waiter lẫn màn Bill đang mở tự đổi không reload; cuối cùng bấm **Thu hồi**. | Waiter dùng cùng pattern với Tự gọi món QR; lưu xong reset workspace; tự đồng bộ dữ liệu sạch nhưng không ghi đè draft/dialog; tổng authoritative khớp app; không lộ revision kỹ thuật và không có tùy chọn bar/bếp đã bỏ. | RETEST REQUIRED | User confirmed US28 OK on 2026-09-15. E2E `Manager_pairs_phone_waiter_and_edits_table_bill` also covers QR pair, dialog, save/reset, realtime waiter/app update and revoke. |
| US28-02 | Invalid/boundary | Thử QR thiếu/sai/đã dùng, tên thiết bị không hợp lệ, bill rỗng, payload quá giới hạn, bàn disabled/archived và revision cũ. | Mỗi lỗi bị chặn bằng thông báo rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | RETEST REQUIRED | User confirmed full US28 UAT on 2026-09-15; automated API/Core coverage verifies invalid pair, bill bounds, stale revision and changed-payload rejection. |
| US28-03 | Disabled/unavailable | Tắt US13 và xác nhận `/waiter-devices` cùng HTTP `/waiter` vẫn hoạt động; sau đó dùng deployment override `POS_WAITER_ENABLED=0`, restart và thử `/waiter`, `/api/waiter/*`. | Không có card/công tắc LAN trong Settings; tắt US13 không ảnh hưởng US28; override triển khai `0` mới trả unavailable và không tạo mutation/audit giả. | RETEST REQUIRED | User confirmed full US28 UAT on 2026-09-15; `Self_order_feature_toggle_does_not_disable_waiter_host` passed in the 4/4 focused run. |
| US28-04 | Permission denial | Dùng tài khoản thiếu `WaiterAccess` hoặc `SalesAccess` để pair/gọi waiter client; dùng tài khoản thiếu `SettingsManage` thử mở route quản trị/phát hành QR. | Pair/API hoặc route/action quản trị bị từ chối; không tạo device, bill hoặc audit giả. | RETEST REQUIRED | User confirmed full US28 UAT on 2026-09-15; focused Core authorization tests also pass. |
| US28-05 | Restart/offline | Sau khi ghép QR và lưu bill, đóng app hoàn toàn, mở lại cùng database/profile; xác nhận token thiết bị vẫn dùng được cho đến khi thu hồi; ngắt/kết nối lại Wi-Fi rồi retry cùng intent. | Device/token và dữ liệu local phục hồi không có giới hạn thời gian; pending/unknown không tự chuyển success; retry không nhân đôi order/ledger/ticket/export. | RETEST REQUIRED | User confirmed full US28 UAT on 2026-09-15; `Api_retry_conflict_restart_and_revocation_fail_closed` covers restart persistence and revocation. |
| US28-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; thử ghi bằng revision cũ. | Recovery rõ ràng; kết quả đúng một lần; không double cash/order/stock/point/invoice/ticket/export. | RETEST REQUIRED | User confirmed full US28 UAT on 2026-09-15; focused E2E covers identical-key retry, changed-payload rejection, stale revision conflict and revoked token fail-closed. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/settings`, route quản trị `/waiter-devices`, waiter client `/waiter` và `/api/waiter/*`. Tắt feature US13 phải không ẩn navigation hoặc chặn `/waiter-devices`.
- **Dữ liệu synthetic tối thiểu:** thiết bị waiter UAT-28, bàn UAT-28, QR ghép nối/pairing code test. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** pair thiết bị một lần bằng QR, waiter mở session không nhập tài khoản/mật khẩu trên điện thoại, gửi order, sửa quantity/note, revoke session. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** tắt US13 và xác nhận US28 vẫn chạy; chỉ dùng `POS_WAITER_ENABLED=0` trong lượt triển khai/test riêng để xác nhận waiter page/API fail-closed. Không được coi mất mạng là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** QR/pairing code và device không tự hết hạn; token hash lưu local; revoke chặn request cũ; revision conflict hiện rõ; retry bill dedup đúng. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **pairing một lần, session hash/revoke, revision và dedup bill**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewWaiterTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Automated evidence — 2026-09-15 final US28 run

- Command: `POS_RUN_WEBVIEW_E2E=1 dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj -c Debug --no-build --filter "FullyQualifiedName~WebViewWaiterTests" --logger "trx;LogFileName=us28-final-20260915.trx" --results-directory TestResults`.
- Result: **4/4 passed, 0 failed, 0 skipped in 1m12s**.
- Evidence: `TestResults/us28-final-20260915.trx` (local test artifact; do not treat as deployment sign-off).
- User confirmed **US28-01..06 PASS** on 2026-09-15.

## Historical automated evidence — 2026-09-14 Settings toggle rerun

- App and E2E projects built successfully with serialized MSBuild against `C:/tmp/pos-build-us28-toggle-serial/.../Pos.App.exe`.
- New persisted Settings-toggle case: **1/1 passed**.
- Full `WebViewWaiterTests` grouped run: **3/4 passed**, with the one failure occurring before assertions while initial WebView content was unavailable; isolated retry of that manager/phone case passed **1/1**. All four waiter cases therefore have current focused passing executions.
- 2026-09-14 route-split regression run: **10/10 passed, 0 failed, 0 skipped**. It covers the four waiter workflows, four `/waiter-devices` responsive surfaces, route permission denial, and verifies that disabling US13 hides only QR self-order while US28 navigation/direct route remain available.
- Superseding 2026-09-14 evidence: serialized `WebViewWaiterTests` passed **4/4, 0 failed, 0 skipped in 2m38s**; TRX: `C:/tmp/pos-us28-http-results/us28-http-revoke-only-serial.trx`. Coverage includes trusted-LAN HTTP, phone pairing/bill update, US13 independence, exact retry, restart persistence and explicit revocation.
- Focused Core passed **5/5**, including pairing-code/device validity after two simulated years and immediate revocation. A physical secondary-device/Wi-Fi/firewall UAT remains required.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| UAT user confirmation | 2026-09-15 | Current development build / schema 1 / working tree | User UAT environment | Trusted LAN waiter flow | PASS — US28-01..06 | User stated “US28 ok hết”; focused E2E 4/4 in `TestResults/us28-final-20260915.trx` |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.