**Capability:** US-28 LAN mobile waiter · **App/schema:** current Development / schema 1, LAN protocol 2 · **Owner:** Product QA · **Last verified:** historical automated evidence 2026-09-30; current shared checkout changes require retest · **Manual:** NOT RUN / RETEST REQUIRED.

> **LAN Client–Server cash restart follow-up — 2026-09-30:** The replacement Client UI now has focused Windows role-binary WebView evidence for lost cash response + restart + exact receipt recovery (`restart_e2e_impl-lan-cash-lost-response-rerun6.trx`) in addition to the safe path. Android, physical two-device LAN, signed package and manual waiter replacement acceptance remain NOT RUN/RETEST REQUIRED.
> **LAN Client–Server cash E2E follow-up — 2026-09-30:** Focused Windows role-binary WebView E2E now covers the replacement Client UI safe path through create+lock+cash and no client `pos.db3` (`cash_e2e-lan-cash-webview-pass.trx`, 1/1). Lost response + client restart + exact restored receipt, Android, physical two-device LAN, signed package and manual waiter replacement acceptance remain NOT RUN/RETEST REQUIRED.

> **LAN Client cash recovery follow-up — 2026-09-30 (Development/schema 1):** Client cash payment now persists exactly one unresolved intent in device secure storage before POST, restores it after component/app restart, binds it to endpoint + pinned certificate, and clears only after authoritative Applied/Replayed or direct authoritative rejection of that command. Malformed/version/wrong-server storage fails closed with support recovery. Focused Core/App tests passed, but no WebView/two-device/Android/physical/manual run; US28 Client–Server replacement and payment gates remain RETEST REQUIRED.

# US-28 — Mobile waiter qua LAN
> **LAN Client–Server cancellation follow-up — 2026-09-30 (Development/schema 1):** Pinned LAN HTTP now propagates caller cancellation instead of converting it to unavailable/unknown, while internal timeout/transport/invalid-body still stays fail-closed/unknown. Logout is fail-safe and token-local. Focused Core/App single-node regressions passed 2/2, 21/21 and 37/37 with TRX artifacts, but no two-device WebView, Android, physical LAN, payment/peripheral or manual UAT ran. This does not restore any US28 manual PASS; Client–Server replacement gates still require lost-response retry, cancellation, permission/shift/licence, restart and downstream audit on real devices.


> **RETIREMENT DECISION — 2026-09-29 (Product):** US-28 sẽ được bỏ khi tính năng LAN đa thiết bị Client–Server thay thế hoàn tất. Không yêu cầu retest thủ công riêng US28-01..06 cho các thay đổi đang phục vụ tính năng thay thế. Các PASS lịch sử bên dưới không phải bằng chứng nghiệm thu Client–Server; E2E hai thiết bị, quyền/ca, restart, concurrent edits và payment phải nằm trong cổng nghiệm thu LAN mới. Cho đến khi thay thế được nghiệm thu, `/waiter` hiện hữu vẫn là chức năng legacy, không được xem là đã được thay thế.

> **Automated regression — 2026-09-29:** Waiter edit từ chối bàn đổi chủ mà không ghi bill/audit/receipt/journal; trả lại chủ và retry cùng intent thành công. Core Waiter/OpenBill/BillOperation 36/36; WebView và hai thiết bị **NOT RUN** cho thay đổi này. Đây là bảo vệ legacy trong thời gian chuyển tiếp, không tạo yêu cầu retest US-28 riêng.

> **RETEST REQUIRED — 2026-09-27 chuyển bàn local (Product QA/schema 1):** Giỏ chưa lưu trên POS đổi bàn bằng transaction hai revision; thử target nhận đơn đồng thời, giữ giỏ nguồn, retry/restart, quyền và ca, audit/report. Core 13/13, Windows WebView 2/2; **không** phải bằng chứng mobile/Android, HTTPS hai máy hay LAN server. Không đổi schema/config/backup; binary mới/restart. Manual US28-01..06 vẫn chờ.

> **RETEST REQUIRED — 2026-09-27 active order code (Product QA/schema 1):** Trước khi bàn chuyển sang Cần dọn, thao tác trạng thái cũ trên bàn Occupied/AwaitingPayment không còn được xóa/thay mã đơn. Core hai kết nối 27/27; WebView checkout+transfer 2/2 và guest QR→bill 1/1; chọn bàn/restart NOT PASS do CDP/UI readiness. Thử quyền, đổi ca, bill/checkout đồng thời, mất mạng/retry, audit/restart trên hai máy; Android/hai máy/manual NOT RUN. Không đổi schema/config/backup; cần cập nhật binary/restart.

> **RETEST REQUIRED — 2026-09-27 probe LAN/ca (Product QA/schema 1):** Receipt dọn bàn nội bộ đã ràng buộc ca; replay cùng ID ở ca khác phải bị từ chối, audit không nhân đôi. Pinned HTTPS/SQLite probe 5/5 (`lan-shift-replay-verified-20260927.trx`); chưa có client sản phẩm/Android/hai máy và chưa chạy UAT thực tế. Không đổi schema/config/backup; retest ca, quyền, retry, khởi động lại và bàn sau thanh toán trước khi bật LAN.

> **RETEST REQUIRED — 2026-09-27 bàn Cần dọn (Product QA/schema 1):** Ghi trạng thái cục bộ muộn không xóa mã đơn của bàn Cần dọn; Core bàn/đơn 24/24 (`lan-status-paid-core-20260927.trx`), WebView checkout + chuyển giỏ 2/2 (`lan-status-paid-webview-20260927.trx`). US28-01..06 vẫn cần retest tay LAN hai thiết bị, quyền, thao tác đồng thời, retry, restart và audit; không suy ra client/server LAN đã triển khai. Không đổi config/schema/backup; binary mới/restart.

> **RETEST REQUIRED — 2026-09-27 writer bàn (Product QA/schema 1):** Khôi phục/xóa/chuyển bàn server cục bộ kiểm tra trong transaction, mã đơn cũ bị từ chối; Core 8/8 và WebView chuyển/khôi phục 2/2 (`lan-table-remaining-writers-20260927.trx`, `lan-remaining-writers-webview-20260927.trx`). US28-01..06 cần thử lại trên hai thiết bị thật, quyền, trạng thái bill, retry/audit/restart; đây chưa phải LAN API sản phẩm. Không đổi config/schema; restart với binary mới.


> **RETEST REQUIRED — 2026-09-27 local table revision gate (Product QA/schema 1):** POS bàn cục bộ nay từ chối lưu thông tin từ bản đọc cũ và không làm mất mã đơn khi sửa bàn đã thanh toán; chặn lưu trữ bàn Cần dọn còn mã đơn. Core 6/6 (`lan-table-writer-final-core-20260927.trx`), Windows WebView CRUD + paid-table edit/denial 2/2 (`lan-writer-ui-code-final-20260927.trx`). US28-01..06 chưa có client gọi lệnh mới và vẫn cần retest LAN thật, refresh, bản cũ, quyền, giao dịch, báo cáo/audit và hai thiết bị; không nâng PASS. Không thêm config/schema/secret; binary mới cần khởi động lại. Owner Product QA.

> **RETEST REQUIRED — 2026-09-27 LAN command experiment (Product QA/schema 1):** An explicitly mounted *Windows HTTPS loopback test probe*, not the waiter app, now handles exactly one table operation (NeedsCleaning → Available) with server-checked actor/shift/Sales+Tables licence, revision CAS and durable command ID. App real TLS/SQLite 5/5 (`lan-paid-guard-final-20260927.trx`, competing commands: one commit; exactly one actor/shift status audit on success, none on replay/conflict; paid order/same-table checks with missing/mismatched/cancelled/refunded/active-bill/unpaid-session denial); Windows native first-run 1/1 does not call API. Checkout retains a paid order code on NeedsCleaning; the probe now verifies the committed paid order's immutable table snapshot before clearing it atomically, pinned HTTPS + SQLite cash `SavePaidAsync` with synthetic payment data passed, but checkout→cleanup WebView has NOT RUN, so it cannot replace US-28. No LAN Wi-Fi bind, Android client/server, paid-order workflow, production certificate or two-device E2E; US28-01..06 manual retest still required, not PASS. Future test two devices, lost response/retry, wrong actor, role revocation, closed shift, licence expiry, paid table, offline/reconnect, persistence/backup/audit, installed upgrade and supervised handover. No customer config/default/port/secret/schema migration or backup-format impact while probe stays unregistered. Owner Product QA.

> **RETEST REQUIRED — 2026-09-27 fresh-target licence gate (Product QA/schema 1):** Importing `.bbbackup` to a new server now retains data but starts with expired trial, not a new sale entitlement. Core distribution/handover 25/25 and rebuilt Windows native login/blocked new sale → synthetic signed reissue via `/support` → menu/product available 1/1 (`handover-reissue-restart-final-20260927.trx`); backup/restore WebView 3/3 (`handover-backup-rebuilt-webview-20260927.trx`). Retest valid/invalid/wrong-shop signed reissue, disabled/permission/shift states, native restart, missing-key/deleted-state denial, failed transfer/retry, backup/restore, report/audit and rollback on installed Windows/Android; issuer/physical/manual NOT RUN. Earlier fresh-target login/menu PASS predates gate. No env/port/schema/backup format; two target-local marker files and updated binary/restart required.

> **RETEST REQUIRED — 2026-09-27 Android backup policy:** New APK disables Android OS automatic cloud/device backup (formerly enabled); no auto-restore may be used as LAN server migration or licence recovery. Source XML/key-loss 2/2, packaged APK manifest `allowBackup=false` verified; installed upgrade, OS restore, signed licence migration and physical LAN tests NOT RUN. Retest update without uninstall, manual verified `.bbbackup`, failed new-device restore, denied writes and supervised reissue/rollback; no new env/port/schema. Owner Product QA/schema 1.

> **RETEST REQUIRED — 2026-09-27 Android local-only UI/protected licence:** OrkoiApi35 admin bootstrap/login/shift and restart/login/catalogue were exercised after the disk-mount fix; Android 15 system-bar overlap fixed. An intermediate APK showed Blazor error after login because licence state required Windows DPAPI; new APK uses device-bound AES-GCM state and restored catalogue after restart. This is **NOT** a waiter client, Android LAN server, two-device sync or physical UAT. Retest US28-01..06 on the existing waiter product; after new Server/Client is actually wired, test reconnect, role/shift, signed entitlement, handover, key-loss and narrow/landscape/keyboard. No customer LAN config/port or schema change; device-only SecureStorage key is listed in CONFIGURATION. Product QA/schema 1, automated/disposable-emulator evidence only.

> **RETEST REQUIRED — 2026-09-27 Android startup:** Android data-mount disk preflight fixed after an installed emulator APK crashed before login; new APK has compile/static/foreground smoke, but initial System UI ANR covered setup; it was dismissed and setup rendered, but no interactive test ran. This does **not** test waiter, LAN or a second device. Recheck startup/restart, low storage and existing US28-01..06 waiter flows manually on a stable Android emulator/physical device before acceptance; Windows first-run WebView 1/1 does not substitute for that. No customer config/schema/secret change.

> **2026-09-27 read-only table-list transport (Product QA/schema 1):** Internal test-only Windows loopback endpoint now returns a minimal active-table snapshot after current staff permission/shift and sales/tables module checks; typed pinned TLS test client only, **not the US-28 waiter app** and no bill/order command. Real SQLite/TLS integration 2/2 with synthetic licence status; unchanged app startup 2/2. US28-01..06 RETEST REQUIRED from prior changes; no actual LAN/Android/signed-licence/manual acceptance. No customer config, secret, schema, backup, installer, port or restart impact. When wired, manually check permission/expiry/closed shift, tables renamed/archived on another device, disconnected/retry and handover before replacing waiter.

> **2026-09-27 pinned client prototype (Product QA/schema 1):** Internal Windows-only test client calls only a test HTTPS loopback probe with an explicit certificate fingerprint; not connected to MAUI UI, waiter, bills, LAN or Android. TLS App integration 1/1, Windows startup 2/2 (`--no-build`); no two-device/client E2E or manual acceptance. US28-01..06 still RETEST REQUIRED from prior changes; no new config/secret/schema/backup/installer/port or restart behavior. Test real Wi-Fi/client login, role/shift, loss/retry and handover after the actual Server/Client composition exists.

> **2026-09-27 transport probe (Product QA/schema 1):** Internal Windows HTTPS loopback login/me/logout proof (App real TLS 1/1, native startup 2/2), not started by POS: no new LAN/client/Android/ordering capability. US28-01..06 manual RETEST REQUIRED from earlier changes; Android/two-device/Wi-Fi, role/shift, outage/retry and independent manual flows still outstanding. No new config/port/secret/schema/backup/installer or restart impact; `tests/Pos.E2E.Tests/COVERAGE.md`.

> **2026-09-27 RETEST REQUIRED (Product QA/schema 1):** Supervised source freeze + fresh target import CLI adds no general LAN Client/API; existing `/waiter` remains. Validate waiter pair/role/table edit and retry when host changes, QR/token revocation, server outage, TLS/private-Wi-Fi and target restart on real Windows/Android; Core/CLI 10/10, isolated target Windows native login/menu 1/1, focused existing Windows waiter flow passed within combined 5/6 (separate cleanup failure on new import E2E rerun 1/1). No Android client/physical manual UAT. No env/config/secret/schema/backup format; target schedule OFF and tool not bundled. `docs/deployment/LAN-HANDOVER.md`.

> **2026-09-27 RETEST REQUIRED (Product QA/schema 1):** New offline source-freeze CLI issues a fresh external backup and SHA-256-bound receipt before denying old host startup, but does not replace existing `/waiter` or implement Client API. Test QR waiter connection/permission/bill after supervised target restore, source restart denial and retry without duplicate save. Focused Core/CLI 9/9 and earlier Windows waiter WebView 1/1; target/client/Android/physical LAN and manual UAT NOT RUN. No config/schema/secret/backup-format change; CLI not packaged, needs stopped POS; old binary may ignore marker. See `docs/deployment/LAN-HANDOVER.md`.

> **2026-09-27 RETEST REQUIRED (Product QA/schema 1):** Offline server freeze now refuses a queued restore, corrupt SQLite or unresolved payment before retiring a waiter host. Test the old host stops serving waiter orders after freeze and that target does not receive a retried unknown bill/charge twice. Core 7/7, Windows frozen-process 1/1 with SQLite; controlled Windows rebuild passed 0 warnings and frozen-start/first-run WebView 2/2, while Android, LAN waiter, physical Wi-Fi and manual UAT NOT RUN. No new config/schema/secret/backup format; verify backup and provider intents, restart matched build; old binary may ignore marker.

> **2026-09-27 RETEST REQUIRED — supervised handover (Development/schema 1, Product QA):** Server startup now refuses if its offline `<data-directory>.handover-frozen` marker is present; verify waiter clients cannot place another bill on retired Windows server after shutdown, and do not switch automatically to target. Confirm unsettled intent is reconciled before any retry on target, wrong actor/shift is denied, and manual source rollback only after target stops and records are reconciled. Real Windows frozen-process 1/1 plus normal startup/restore WebView 2/2; **no** Windows↔Android handover, Android post-change APK, TLS/client API, physical Wi-Fi or independent US28 UAT ran. Historical waiter UAT remains superseded; US28-01..06 RETEST REQUIRED. No new customer config/schema/backup format, but source has a new external marker; stop and back up before update, and do not use an old binary to bypass the marker.

> **2026-09-27 boundary (development/schema 1, Product QA):** Windows **and** Android local SQLite startup now refuse another process using the same directory before migration/restore; Core lease 2/2, Windows build 0 warnings and unpackaged Debug WebView startup/restore 2/2 PASS. This does not implement Android waiter/server/client or prevent a second machine using a copied DB. Android app compiled but packaging timed out; emulator and LAN E2E NOT RUN. Manual US28-01..06 remain RETEST REQUIRED: retest current Windows waiter pair/login, revocation, open shift, bill revision/replay, server restart, second-instance refusal and recovery, then test real Wi-Fi/firewall; do not deprecate US-28. No new config/schema/backup format; Windows lock file sits next to POS data directory, not inside backup. Stop all POS instances and back up before update/rollback.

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