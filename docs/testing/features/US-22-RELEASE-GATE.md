# US-22 — Cổng chất lượng và bảo mật phát hành

> **RETEST REQUIRED — 2026-09-27 fresh-target licence gate (Product QA/schema 1):** Importing `.bbbackup` to a new server now retains data but starts with expired trial, not a new sale entitlement. Core distribution/handover 25/25 and rebuilt Windows native login/blocked new sale → synthetic signed reissue via `/support` → menu/product available 1/1 (`handover-reissue-restart-final-20260927.trx`); backup/restore WebView 3/3 (`handover-backup-rebuilt-webview-20260927.trx`). Retest valid/invalid/wrong-shop signed reissue, disabled/permission/shift states, native restart, missing-key/deleted-state denial, failed transfer/retry, backup/restore, report/audit and rollback on installed Windows/Android; issuer/physical/manual NOT RUN. Earlier fresh-target login/menu PASS predates gate. No env/port/schema/backup format; two target-local marker files and updated binary/restart required.

> **RETEST REQUIRED — 2026-09-27 Android backup policy:** New APK disables Android OS automatic cloud/device backup (formerly enabled); no auto-restore may be used as LAN server migration or licence recovery. Source XML/key-loss 2/2, packaged APK manifest `allowBackup=false` verified; installed upgrade, OS restore, signed licence migration and physical LAN tests NOT RUN. Retest update without uninstall, manual verified `.bbbackup`, failed new-device restore, denied writes and supervised reissue/rollback; no new env/port/schema. Owner Product QA/schema 1.

> **RETEST REQUIRED — 2026-09-27 Android prototype:** Android APK builds/installs, setup/login/open shift and restart/login/catalogue on emulator; status-bar safe-area corrected. This is not a release gate PASS: XA4301 duplicate SQLite packaging warning, Android signed licence/key-loss/backup restore, Play AAB/physical LAN and separate Server/Client remain unverified. Windows first-run/licence WebView 2/2 and Core distribution 22/22 only cover changed Windows boundary. Retain manual release/independent UAT NOT RUN, no new config/env/schema.

> **2026-09-27 RETEST REQUIRED (Product QA/schema 1):** Target import now uses one private locked snapshot for SHA-256/manifest/extraction (focused Core 6/6, Windows Debug native target 1/1); test full disk, interrupted copy/crash leftovers and malicious transfer swap in independent UAT. Existing backup/restore 1/1, waiter combined timeout/isolated retry 1/1; no clean combined gate or installed/Android/physical proof. No env/secret/schema/backup-format/installer/CLI argument change; extra staging disk required. `docs/deployment/LAN-HANDOVER.md`.

> **2026-09-27 RETEST REQUIRED (Product QA/schema 1):** Source freeze + fresh-target import CLI is a prototype (Release Core/CLI 10/10; isolated Windows native login/menu 1/1), **not** release GO. Audit forged JSON receipt/checksum trust boundary, zip duplicate/traversal, disk/permission failures, 2-device split-brain, independent installed Windows/Android restore, LAN TLS/client and manual rollback. Negative malformed/modified package and occupied target covered synthetically; network/physical/manual NOT RUN. No env/config/secret/schema/backup format, tool not shipped, new target backup schedule OFF; app restart for source fence. `docs/deployment/LAN-HANDOVER.md`.

> **2026-09-27 RETEST REQUIRED (Product QA/schema 1):** Source-freeze CLI now creates/verifies an external backup while holding writer lease and writes checksum-bound receipt; Core/CLI 9/9 is a prototype gate only, NOT release GO. Need checksum tamper, storage permission, recovery, installed MSIX, Android build, LAN TLS, physical target, upgrade, manual rollback and independent UAT. No config/schema/secret/backup-format change; tool not shipped, updated app needs restart; old binaries ignore marker. Guide: `docs/deployment/LAN-HANDOVER.md`.

> **2026-09-27 RETEST REQUIRED (Product QA/schema 1):** Freeze preflight refuses corrupt SQLite, restore pending and unresolved payments; focused Core 7/7, real Windows frozen-start 1/1 (older app startup binary). Two initial Windows builds timed out; controlled Debug rebuild succeeded 0 warnings and frozen-start plus first-run WebView 2/2. Android, installed MSIX, target-transfer, rollback and manual two-device acceptance NOT RUN; still no release GO. No new config/schema/secret/backup format; restart matching build after backup and provider reconciliation, old binary may ignore marker.

> **2026-09-27 RETEST REQUIRED (Development/schema 1, Product QA):** Bản build thêm `<data-directory>.handover-frozen` để chặn khởi động server cũ trước restore/SQLite. Core fence/lease/session 6/6 và Windows process frozen-start 1/1 PASS; Windows normal setup/restore WebView 2/2. Chưa có bàn giao Windows↔Android, Android APK mới, MSIX Store, tester độc lập hay thử hai máy cùng bán; **không GO phát hành**. Kiểm cold restart, rollback bản cũ (có thể bỏ qua marker), source/target đối soát khi mạng đứt, backup/restore, giữ dữ liệu và báo cáo ca. Không đổi config/schema/secrets/định dạng backup; cập nhật binary sau backup rồi restart, không xóa marker trên máy bán thật.

> 2026-09-26: ReleaseQualityTests synthetic gate scenarios passed as part of [targeted NOT RUN automation](NOT-RUN-AUTOMATION-20260926.md) (Core 39/39 including documentation/e-invoice/hardware/label). **US22-01–06 remain NOT RUN** for a real candidate: current worktree is not clean, and no signed release, independent approval, deployment/rollback rehearsal or complete evidence manifest was executed. Do not infer a GO decision.

**Capability:** US-22 — Cổng chất lượng và bảo mật phát hành · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: hướng dẫn đã được làm rõ bằng checklist thao tác cụ thể; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US22-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `scripts/run-release-gate.ps1` cho cổng chất lượng và bảo mật phát hành. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `Release operator`, một không có quyền; mở ca nếu màn hình yêu cầu.
- Bật/tắt đúng module được nêu trong từng case; nếu case cần provider/thiết bị thì chỉ dùng sandbox, preview, loopback hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic tối thiểu: build commit UAT-22, artifacts folder clean. Không dùng credential/token thật. Trước khi chạy, ghi baseline số order, cash, stock, loyalty, invoice và audit để so sánh sau từng case.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US22-01 | Happy path | Mở `release gate scripts/artifacts`; tạo/chuẩn bị build commit UAT-22, artifacts folder clean; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công, audit/ledger liên quan có actor và lý do nếu màn hình yêu cầu; gate fail closed nếu thiếu evidence/waiver; artifact manifest/hash; skipped tests được ghi là not run. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | NOT RUN | ____ |
| US22-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | NOT RUN | ____ |
| US22-03 | Disabled/unavailable | Tắt module/toggle/provider sandbox hoặc mô phỏng unavailable được mô tả trong guide; với feature local luôn bật thì ghi không áp dụng và kiểm route/action fail-closed. | UI thể hiện unavailable rõ ràng, không báo thành công giả, không mutation/audit giả; phần bán hàng/local không liên quan vẫn hoạt động nếu có quyền. | NOT RUN | ____ |
| US22-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `release gate scripts/artifacts`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | NOT RUN | ____ |
| US22-05 | Restart/offline | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | NOT RUN | ____ |
| US22-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; nếu có bản ghi paid/published/posted thì thử sửa cùng version/revision. | Recovery rõ ràng; kết quả đúng một lần; bản ghi bất biến không bị sửa ngầm; không double cash/order/stock/point/invoice/ticket/export. | NOT RUN | ____ |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `release gate scripts/artifacts`.
- **Dữ liệu synthetic tối thiểu:** build commit UAT-22, artifacts folder clean. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** chạy documentation gate, release gate, test filters required, secret scan, package evidence. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** gate fail closed nếu thiếu evidence/waiver; artifact manifest/hash; skipped tests được ghi là not run. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **No-Go khi thiếu/skip/stale/unsigned hoặc worktree bẩn**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewQualityTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Automated evidence — 2026-09-13 requested ReleaseGate run

- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore --filter FullyQualifiedName~ReleaseQualityTests -v:minimal` — **11/11 passed**.
- `dotnet run --project tools/Pos.ReleaseGate/Pos.ReleaseGate.csproj -c Debug -- docs/release/release-evidence.template.json artifacts/release-gate-test` executed and correctly returned **No-Go** for the template because required release evidence is missing or unsigned: release build/package/update manifest, install/upgrade retention, core/app/migration/webview evidence, documentation dry-run, security review, rollback rehearsal, native DPI, hardware, P0 prerequisites, known-issues triage, and release approval.
- US-22 is therefore validated for gate enforcement behavior, not ready for production release approval.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.