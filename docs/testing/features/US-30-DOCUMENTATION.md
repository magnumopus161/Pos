# US-30 — Tài liệu, UAT, đào tạo và triển khai

> **RETEST REQUIRED — 2026-09-27 fresh-target licence gate (Product QA/schema 1):** Importing `.bbbackup` to a new server now retains data but starts with expired trial, not a new sale entitlement. Core distribution/handover 25/25 and rebuilt Windows native login/blocked new sale → synthetic signed reissue via `/support` → menu/product available 1/1 (`handover-reissue-restart-final-20260927.trx`); backup/restore WebView 3/3 (`handover-backup-rebuilt-webview-20260927.trx`). Retest valid/invalid/wrong-shop signed reissue, disabled/permission/shift states, native restart, missing-key/deleted-state denial, failed transfer/retry, backup/restore, report/audit and rollback on installed Windows/Android; issuer/physical/manual NOT RUN. Earlier fresh-target login/menu PASS predates gate. No env/port/schema/backup format; two target-local marker files and updated binary/restart required.

> **RETEST REQUIRED — 2026-09-27 Android backup policy:** New APK disables Android OS automatic cloud/device backup (formerly enabled); no auto-restore may be used as LAN server migration or licence recovery. Source XML/key-loss 2/2, packaged APK manifest `allowBackup=false` verified; installed upgrade, OS restore, signed licence migration and physical LAN tests NOT RUN. Retest update without uninstall, manual verified `.bbbackup`, failed new-device restore, denied writes and supervised reissue/rollback; no new env/port/schema. Owner Product QA/schema 1.

> **RETEST REQUIRED — 2026-09-27 Android security/startup docs:** CONFIGURATION now records Android internal SecureStorage key `orkoi-distribution-state-key-v1` (device-bound, no operator default/export), UPDATE-ROLLBACK and RUNBOOKS say backup alone cannot move encrypted distribution state to a new device. Verify instructions on isolated target including key-loss and reissue before publishing; no signed Android/Store or cross-device manual dry run. No new env/port/schema; Core 22/22, Windows licence/startup WebView 2/2 and local emulator login/restart are limited evidence.

> **2026-09-27 RETEST REQUIRED (Product QA/schema 1):** Updated `docs/deployment/LAN-HANDOVER.md` with source and fresh-target CLI, independent receipt/hash check, target schedule OFF, consent/data retention, unencrypted backup handling, failure/rollback and human split-brain risk. Core/CLI 10/10 and isolated Windows native target login/menu 1/1 are automation, **not** independent Windows/Android operator walkthrough or physical/manual acceptance. Retest happy/invalid/permission/disabled/persistence/failure/downstream audit/cleanup, installed signed builds and training. No env/secret/schema/backup format; CLI required args no defaults, not shipped, binary restart needed.

> **2026-09-27 RETEST REQUIRED (Product QA/schema 1):** New `docs/deployment/LAN-HANDOVER.md` covers source CLI freeze, encrypted transport requirement for unencrypted `.bbbackup`, SHA-256 receipt, role/shift/payment audit, restore/rollback/cleanup and split-brain risk. Core/CLI 9/9 is automated-only; independent Windows/Android clean-profile walkthrough, installed signed package, physical LAN, operator training and manual US30 acceptance NOT RUN. No config/schema/secret/backup-format change; tool not shipped, updated POS restart needed, old binaries may bypass marker.

> **2026-09-27 RETEST REQUIRED (Product QA/schema 1):** Hướng dẫn mới: freeze offline khi SQLite lỗi, restore pending hoặc giao dịch chưa rõ **phải dừng và báo hỗ trợ/đối soát**, không xóa file để đi tiếp. Core 7/7, Windows test process 1/1 với DB thật; Windows Debug rebuild thành công 0 warnings và frozen-start/first-run WebView 2/2; Android, cài MSIX và dry-run độc lập NOT RUN; US30 manual chưa ký duyệt. No impact config/schema/secret/format backup; sao lưu rồi restart binary phù hợp, bản cũ có thể bỏ qua dấu khóa.

> **2026-09-27 RETEST REQUIRED (Development/schema 1, Product QA):** Hướng dẫn bàn giao server nay xác định operator phải dừng server cũ/kiểm intent, sao lưu nhất quán, nghiệm thu target và không tự ghép hai DB; marker `<data-directory>.handover-frozen` ngoài backup chặn bản **mới** khởi động source nhưng bản cũ có thể bỏ qua. Cập nhật CONFIGURATION, UPDATE-ROLLBACK, RUNBOOKS, US20/22/28/33/34; chưa có UI/CLI bàn giao, bản Android mới, hai thiết bị thực, dry-run độc lập, hay xác nhận người đào tạo. Core 6/6, Windows frozen-start 1/1, normal setup/restore 2/2 chỉ là bằng chứng kỹ thuật. US30 manual vẫn NOT RUN/RETEST REQUIRED theo bảng ca; cần người khác thử theo tài liệu trên profile sạch trước GA. Không đổi schema/secrets/default/format backup; binary mới cần restart sau backup.

> 2026-09-26: DocumentationQualityTests synthetic contract scenarios passed as part of [targeted NOT RUN automation](NOT-RUN-AUTOMATION-20260926.md) (Core 39/39 including release/e-invoice/hardware/label). **US30-01–06 remain NOT RUN** for an actual clean-profile deployment/training dry-run and independent reviewer sign-off; unit fixture success does not audit every current instruction or supply human acceptance.

**Capability:** US-30 — Tài liệu, UAT, đào tạo và triển khai · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: hướng dẫn đã được làm rõ bằng checklist thao tác cụ thể; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US30-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `docs/ và release gate` cho tài liệu, uat, đào tạo và triển khai. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `QA / Deployment / Support`, một không có quyền; mở ca nếu màn hình yêu cầu.
- Bật/tắt đúng module được nêu trong từng case; nếu case cần provider/thiết bị thì chỉ dùng sandbox, preview, loopback hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic tối thiểu: guide UAT synthetic, config diff, support runbook. Không dùng credential/token thật. Trước khi chạy, ghi baseline số order, cash, stock, loyalty, invoice và audit để so sánh sau từng case.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US30-01 | Happy path | Mở `docs/, release gate, manual dry-run`; tạo/chuẩn bị guide UAT synthetic, config diff, support runbook; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công, audit/ledger liên quan có actor và lý do nếu màn hình yêu cầu; gate bắt thiếu link/config/env key; sign-off thủ công vẫn bắt buộc; không chứa secret/PII. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | NOT RUN | ____ |
| US30-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | NOT RUN | ____ |
| US30-03 | Disabled/unavailable | Tắt module/toggle/provider sandbox hoặc mô phỏng unavailable được mô tả trong guide; với feature local luôn bật thì ghi không áp dụng và kiểm route/action fail-closed. | UI thể hiện unavailable rõ ràng, không báo thành công giả, không mutation/audit giả; phần bán hàng/local không liên quan vẫn hoạt động nếu có quyền. | NOT RUN | ____ |
| US30-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `docs/, release gate, manual dry-run`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | NOT RUN | ____ |
| US30-05 | Restart/offline | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | NOT RUN | ____ |
| US30-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; nếu có bản ghi paid/published/posted thì thử sửa cùng version/revision. | Recovery rõ ràng; kết quả đúng một lần; bản ghi bất biến không bị sửa ngầm; không double cash/order/stock/point/invoice/ticket/export. | NOT RUN | ____ |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `docs/, release gate, manual dry-run`.
- **Dữ liệu synthetic tối thiểu:** guide UAT synthetic, config diff, support runbook. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** kiểm docs feature guide, operator guide, configuration, deployment, runbook, feature matrix, dry-run checklist. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** gate bắt thiếu link/config/env key; sign-off thủ công vẫn bắt buộc; không chứa secret/PII. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **documentation gate kiểm tra đủ roadmap guide, supplemental foundational guide, link và config drift; sign-off vẫn thủ công**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~DocumentationQualityTests` với `POS_RUN_WEBVIEW_E2E=1`.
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