# US-15 — Sao lưu, phục hồi và xuất dữ liệu

**Capability:** US-15 — Sao lưu, phục hồi và xuất dữ liệu · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-09-20 — US15-01 user-confirmed after repair; focused real-MAUI rerun passed 6/6

> **PASS — 2026-09-20:** the user rechecked the repaired restore-file interaction and reported that it now appears correct. The first clipping follow-up was insufficient because it injected a file directly and did not detect that a real click focused the hidden native file input, causing Chromium to programmatically scroll the `overflow:hidden` app inset. The current repair uses non-scrollable `overflow:clip` shell ancestors, keeps the real file input over its visible control, removes the forced panel scroll, preserves the full viewport after a real file-chooser click, and retains the compact one-device-pixel focus border. The renewed user observation is supported by the current focused real-MAUI rerun passing 6/6.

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
| US15-01 | Happy path | Mở `/data-protection`; chọn OneDrive/Google Drive hoặc USB/NAS; xác nhận đường dẫn chỉ đọc và nút **Chọn thư mục** mở native folder picker; chọn thư mục, tạo backup UAT-15 bằng **Sao lưu ngay** hoặc **Sao lưu thủ công**, thay đổi database/user asset, preview/restore rồi restart. | Backup chứa database/config/assets cần thiết, restore có preflight/confirm, app mở lại đúng snapshot; pending payment không bị ghi đè. Với cloud, POS chỉ báo tạo file local và người test xác nhận upload hoàn tất trên provider. | PASS | User confirmation 2026-09-20 after the actual-click shell-clipping repair: selected-file UI now appears correct. Current focused real-MAUI rerun passed 6/6, including real file-chooser shell containment, two restore round trips, OneDrive persistence, corrupt package and wrong-confirmation recovery. |
| US15-02 | Invalid/boundary | Thử destination trùng database, package hỏng/hash sai/schema không tương thích và pending restore artifact. | Lỗi bị chặn rõ ràng; live database không bị thay; temporary/pending restore state được dọn an toàn. | PASS — AUTOMATED | 2026-09-15: Core rejects corrupt backup; WebView rejects same-file database destination and proves a failed restore leaves no pending artifact and does not alter live content after restart. |
| US15-03 | Disabled/unavailable | Tắt backup tự động; dùng destination không ghi được; thử OneDrive/Google Drive chưa cài, offline hoặc sync lỗi; kiểm health, kết ca và bán hàng. | Cảnh báo đúng, không báo backup/cloud-upload success giả; kết ca đã commit không bị rollback bởi backup failure; local sales remains usable. | PASS | Manual 2026-09-20: user confirmed `US15-03 ok`. Automated 2026-09-20: focused real-WebView unavailable-provider case passed 1/1, verifying backup-off health, missing OneDrive warning, disabled save/backup actions, no folder or false-success side effect, and continued local sales; current Core commercial-safety run passed 8/8 for health/close-shift safety. |
| US15-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `/settings hoặc backup/restore flow`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | PASS (AUTOMATED) | 2026-09-13: `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-e2e-us27-05/... dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --filter FullyQualifiedName~WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied ...` expanded permission run passed 23/23 for `/data-protection` protected route/direct navigation; cashier link hidden and direct URL redirected to access denied. |
| US15-05 | Restart/offline | Sau backup/restore, đóng app hoàn toàn, mở lại cùng database/profile và kiểm dữ liệu/assets/health. | Snapshot phục hồi local; restart không nhân đôi order/ledger/asset và không cần network. | PASS — AUTOMATED | 2026-09-15: WebView performs the restore then a full process restart before asserting database and user asset snapshot. Manual restore to a separate clean Windows profile remains pending. |
| US15-06 | Failure/retry/recovery | Thử restore package hỏng và package hợp lệ sau thất bại; kiểm live DB và pending artifact qua restart. | Failure giữ live DB, cleanup staging, retry an toàn; không để app boot vào partial restore. | PASS — AUTOMATED | 2026-09-15: corrupt restore rejection and the new failed-restore/no-pending-artifact WebView case passed; subsequent restart preserves original live content. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/settings hoặc backup/restore flow`.
- **Dữ liệu synthetic tối thiểu:** backup UAT-15 trước và sau khi có order paid. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** chọn OneDrive/Google Drive hoặc USB/NAS/thư mục khác; dùng **Chọn thư mục** và xác nhận hủy native picker không làm mất lựa chọn cũ; với cloud, xác nhận app desktop provider đã đăng nhập và thư mục tự phát hiện đúng. Tạo backup bằng cả entry point đầu trang **Sao lưu ngay** hoặc nút trong thẻ **Sao lưu thủ công** khi phù hợp, kiểm manifest/hash, chờ provider báo sync xong và xác nhận file trên website provider; restore vào profile test mới, thử restore file sai schema/hỏng. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** backup chứa database/config cần thiết, restore có preflight/confirm, app mở lại được; không restore đè khi có pending payment. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **backup có checksum/integrity; restore có safety backup và rollback**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

**Deployment/configuration impact:** No impact. Không đổi schema, key cấu hình, secret, installer, data path, provider contract hoặc yêu cầu restart ngoài restart vốn có của restore. Support/runbook và feature matrix không đổi; hướng dẫn quản lý chỉ được làm rõ về toast ngắn và alert chứa đường dẫn đầy đủ.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewCommercialSafetyTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Automated evidence — refreshed 2026-09-20

- 2026-09-20 user-confirmation rerun passed **6/6** (`us15-01-user-confirmation-authoritative-20260920.trx`): real file-chooser shell containment, two database/asset restore round trips, OneDrive destination persistence, corrupt package rejection, wrong confirmation, and successful retry. The first aggregate attempt exposed stale synchronization/file-fixture/locator assumptions in `WebViewBackupRestoreTests`; those test defects were repaired before this clean authoritative rerun.
- 2026-09-20 post-fix US15-01 rerun passed **4/4** (`us15-01-after-overflow-fix-final-20260920.trx`): two independent database + asset restore round trips, OneDrive destination/package/restart persistence, and the 390×720 selected-file/restore-feedback overflow regression. The initial post-fix run was not accepted because one older test used an ambiguous page-wide text locator after the concise toast was added; scoping it to the persistent alert resolved the test defect.
- 2026-09-20 actual-click shell-clipping repair: `Selected_restore_file_does_not_scroll_the_app_shell_and_keeps_the_panel_reachable` passed **1/1** (`us15-restore-shell-clipping-final-20260920.trx`) using a real Playwright file-chooser click at `1264×711`, then checking the full app viewport, non-scrolling shell, narrow `390×720` containment/reachability, and compact FileInput focus border. The complete affected `WebViewCommercialSafetyTests` suite passed **10/10** (`us15-commercial-shell-clipping-final-20260920.trx`), `WebViewNavigationTests` passed **15/15** (`us15-shell-navigation-final-20260920.trx`), and design/accessibility contracts passed **34/34** (`us15-shell-contracts-20260920.trx`).
- Superseded 2026-09-20 attempt: the earlier `Selected_restore_file_keeps_the_full_restore_panel_visible_and_scrollable` pass (`us15-restore-scroll-focus-fix-final5-20260920.trx`) and its 10/10 aggregate (`us15-commercial-scroll-focus-final-20260920.trx`) did not reproduce the native-click focus path and therefore are not evidence for the vertical shell-clipping defect.
- Earlier 2026-09-20 restore-layout/toast repair: the same scenario passed **1/1** at 390×720 (`us15-restore-layout-toast-final-20260920.trx`), the complete then-current `WebViewCommercialSafetyTests` suite passed **10/10** (`us15-commercial-ui-fix-20260920.trx`), and shared toast styling regression passed **1/1** (`toast-wrap-regression-20260920.trx`).
- 2026-09-20 US15-01 focused real-MAUI WebView rerun passed **2/2** (`us15-01-current-20260920.trx`): OneDrive destination detection/save/package/restart and database + user-asset backup/change/restore through a full native-process restart.
- 2026-09-20 US15-03 unavailable-provider E2E passed **1/1** (`us15-03-unavailable-final-20260920.trx`), verifying backup-off health, missing-OneDrive guidance, disabled save/backup actions, no destination creation or false success, and continued local sales. The complete current `WebViewCommercialSafetyTests` suite then passed **9/9** (`us15-commercial-safety-current-20260920.trx`), while Core `CommercialSafetyTests` passed **8/8** (`us15-03-core-current-20260920.trx`) for backup health and close-shift failure safety. Together with the user's manual confirmation, US15-03 is `PASS`.
- After introducing shared `FolderPicker`, focused OneDrive destination passed **1/1** (`us15-onedrive-focused-current.trx`; earlier `us15-folder-picker-final2-20260915.trx`), verifying a read-only path, accessible picker action, detected OneDrive root, saved schedule, final `.bbbackup` with no `.partial`, and restart persistence. The OS dialog itself is not automated.
- Current full group `us15-folder-picker-full-20260915.trx`: **7/8 passed**; the restore case timed out at an unrelated sales product click and is not passing evidence from that run. Its isolated retry passed **1/1** in `us15-folder-picker-corrupt-retry-20260915.trx`, so all eight cases have current passing evidence across grouped + isolated runs, but no clean 8/8 aggregate after FolderPicker.
- Before FolderPicker, cloud-folder `WebViewCommercialSafetyTests` passed **8/8** in `us15-cloud-full-final-20260915.trx`; historical only for the replaced typed-path UI.
- Responsive/accessibility `Surface_data-protection`: 1440/1024/390 passed in the grouped run and isolated 320 retry passed (`us15-cloud-responsive-20260915.trx`, `us15-cloud-responsive-320-retry-20260915.trx`). The grouped 320 attempt timed out while Playwright was taking the evidence screenshot after fonts loaded, before axe/layout assertions; it is not passing evidence and is superseded only by the isolated 320 pass.
- Earlier `WebViewCommercialSafetyTests`: **7/7 passed, 0 failed, 0 skipped** in 1m26s; TRX `TestResults/us15-all-commercial-safety-20260915.trx`.
- Core `CommercialSafetyTests`: **7/7 passed**; TRX `TestResults/us15-core-comprehensive-20260915.trx`.
- App/component filter attempted for backup-specific tests matched zero tests and is not evidence.
- Manual clean-machine/profile restore, external destination permissions/media failure, replacement-device identity confirmation, and actual OneDrive/Google Drive upload/download remain required before release sign-off.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| User-confirmed UAT | 2026-09-20 | `3f29814` / schema 1 | Windows current shop profile | Restore selected-file UI after shell-clipping repair | PASS — US15-01 | User reported the repaired interaction now appears correct; authoritative focused real-MAUI rerun passed 6/6. |
| User-confirmed UAT | 2026-09-20 | `34462d6` / schema 1 | Windows current shop profile | OneDrive unavailable/offline handling and recovery | PASS — US15-03 | User confirmed `US15-03 ok`; focused E2E/Core evidence listed above. |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

US15-01 và US15-03 đã được người dùng xác nhận. Chưa có dry-run độc lập bởi tester khác trên máy/profile/database sạch trong thay đổi này. Signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.
