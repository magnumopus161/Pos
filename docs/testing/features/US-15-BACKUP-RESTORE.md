# US-15 — Sao lưu, phục hồi và xuất dữ liệu

**Capability:** US-15 — Sao lưu, phục hồi và xuất dữ liệu · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-09-15 — focused automated suite passed; clean-machine restore rehearsal pending

> Trạng thái chứng cứ: `WebViewCommercialSafetyTests` đạt **7/7** và Core `CommercialSafetyTests` đạt **7/7**. Coverage gồm backup/change/restore database + user assets qua restart, manifest/hash/integrity, lịch và backup sau kết ca, health states, disabled backup, corrupt restore rejection, same-path restore rejection và cleanup pending-restore artifact. Không dùng evidence này để suy ra clean-machine/device-identity/rollback deployment sign-off.
>
> **RETEST REQUIRED — 2026-09-11:** backup manifest giờ kèm metadata tổ chức/chi nhánh/thiết bị; màn hình có cảnh báo backup tắt/chưa chạy/thất bại/quá hạn, preview metadata và xác nhận máy thay thế/clone khi package có Device ID; kết ca sẽ backup nếu lịch đã được cấu hình. Test lại tạo backup, cảnh báo stale/failure, backup sau kết ca, validate manifest, restore sang profile/máy mới, đổi Device ID trên máy thay thế và xác nhận đúng dữ liệu + đúng chi nhánh.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US15-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `/data-protection` cho sao lưu, phục hồi và xuất dữ liệu. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `SettingsManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
- Bật/tắt đúng module được nêu trong từng case; nếu case cần provider/thiết bị thì chỉ dùng sandbox, preview, loopback hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic tối thiểu: backup UAT-15 trước và sau khi có order paid. Không dùng credential/token thật. Trước khi chạy, ghi baseline số order, cash, stock, loyalty, invoice và audit để so sánh sau từng case.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US15-01 | Happy path | Mở `/data-protection`; tạo backup UAT-15, thay đổi database/user asset, preview/restore rồi restart. | Backup chứa database/config/assets cần thiết, restore có preflight/confirm, app mở lại đúng snapshot; pending payment không bị ghi đè. | PASS — AUTOMATED | 2026-09-15: WebView backup/change/restore roundtrip verifies database and user asset content returns after restart; Core verifies manifest/checksum/integrity and migration. Manual clean-machine/device identity remains pending. |
| US15-02 | Invalid/boundary | Thử destination trùng database, package hỏng/hash sai/schema không tương thích và pending restore artifact. | Lỗi bị chặn rõ ràng; live database không bị thay; temporary/pending restore state được dọn an toàn. | PASS — AUTOMATED | 2026-09-15: Core rejects corrupt backup; WebView rejects same-file database destination and proves a failed restore leaves no pending artifact and does not alter live content after restart. |
| US15-03 | Disabled/unavailable | Tắt backup tự động hoặc dùng destination không ghi được; kiểm health, kết ca và bán hàng. | Cảnh báo đúng, không báo backup success giả; kết ca đã commit không bị rollback bởi backup failure; local sales remains usable. | PASS — AUTOMATED | 2026-09-15: Core covers disabled close-shift backup plus never-run/failed/stale health states; WebView covers disabled schedule warning and close-shift backup behavior. |
| US15-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `/settings hoặc backup/restore flow`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | PASS (AUTOMATED) | 2026-09-13: `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-e2e-us27-05/... dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --filter FullyQualifiedName~WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied ...` expanded permission run passed 23/23 for `/data-protection` protected route/direct navigation; cashier link hidden and direct URL redirected to access denied. |
| US15-05 | Restart/offline | Sau backup/restore, đóng app hoàn toàn, mở lại cùng database/profile và kiểm dữ liệu/assets/health. | Snapshot phục hồi local; restart không nhân đôi order/ledger/asset và không cần network. | PASS — AUTOMATED | 2026-09-15: WebView performs the restore then a full process restart before asserting database and user asset snapshot. Manual restore to a separate clean Windows profile remains pending. |
| US15-06 | Failure/retry/recovery | Thử restore package hỏng và package hợp lệ sau thất bại; kiểm live DB và pending artifact qua restart. | Failure giữ live DB, cleanup staging, retry an toàn; không để app boot vào partial restore. | PASS — AUTOMATED | 2026-09-15: corrupt restore rejection and the new failed-restore/no-pending-artifact WebView case passed; subsequent restart preserves original live content. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/settings hoặc backup/restore flow`.
- **Dữ liệu synthetic tối thiểu:** backup UAT-15 trước và sau khi có order paid. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** tạo backup, kiểm manifest/hash, restore vào profile test mới, thử restore file sai schema/hỏng. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** backup chứa database/config cần thiết, restore có preflight/confirm, app mở lại được; không restore đè khi có pending payment. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **backup có checksum/integrity; restore có safety backup và rollback**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewCommercialSafetyTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Automated evidence — 2026-09-15 comprehensive run

- `WebViewCommercialSafetyTests`: **7/7 passed, 0 failed, 0 skipped** in 1m26s; TRX `TestResults/us15-all-commercial-safety-20260915.trx`.
- Core `CommercialSafetyTests`: **7/7 passed**; TRX `TestResults/us15-core-comprehensive-20260915.trx`.
- App/component filter attempted for backup-specific tests matched zero tests and is not evidence.
- Manual clean-machine/profile restore, external destination permissions/media failure and replacement-device identity confirmation remain required before release sign-off.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.
