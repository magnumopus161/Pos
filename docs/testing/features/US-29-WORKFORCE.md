# US-29 — Chấm công, lịch làm và báo cáo nhân sự

**Capability:** US-29 — Chấm công, lịch làm và báo cáo nhân sự · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-09-22 — PASS (AUTOMATED), manual release UAT pending

> Trạng thái chứng cứ: US29-01 và US29-02 đã được kiểm tra lại tự động sau các sửa chữa validation **Xếp lịch/Sửa chấm công**. Chấm vào/nghỉ/restart/kết thúc nghỉ/chấm ra, guard thao tác trùng, lịch/correction/report/audit và version cũ đều đạt trên profile E2E tách biệt. Xác nhận trực quan native DPI, mở CSV bằng ứng dụng thật, backup/restore và downstream baseline vẫn là manual release UAT, không được suy ra từ automated PASS.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US29-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `/workforce` cho chấm công, lịch làm và báo cáo nhân sự. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `Workforce permissions`, một không có quyền; mở ca nếu màn hình yêu cầu.
- Bật/tắt đúng module được nêu trong từng case; nếu case cần provider/thiết bị thì chỉ dùng sandbox, preview, loopback hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic tối thiểu: nhân viên UAT-29, ca sáng/chiều, correction reason. Không dùng credential/token thật. Trước khi chạy, ghi baseline số order, cash, stock, loyalty, invoice và audit để so sánh sau từng case.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US29-01 | Happy path | Mở `/workforce`; tạo/chuẩn bị nhân viên UAT-29, ca sáng/chiều, correction reason; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công, audit/ledger liên quan có actor và lý do nếu màn hình yêu cầu; attendance tách khỏi work shift bán hàng; overlap/thiếu giờ bị chặn; audit correction; restart giữ dữ liệu. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | PASS — AUTOMATED | 2026-09-15 post-fix rerun `TestResults/us29-01-attendance-retest-20260915.trx` passed 1/1 in 25 seconds: clock-in, duplicate-action guard, break, full app restart while on break, end break, clock-out and persistence. Focused Core separation test passed 1/1 and confirms attendance lifecycle is independent from the cashier work session. The expanded WebView flow also passes schedule, overlap, swap, reasoned correction/audit, report/CSV and restart. Manual native-DPI and downstream financial/inventory baseline sign-off remain required. |
| US29-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | PASS — AUTOMATED | 2026-09-15 authoritative WebView covers the applicable workforce boundaries: blank schedule/correction reasons, reversed schedule/correction times, unavailable duplicate clock-in and clock-out during break, overlap requiring explicit override, and a stale correction editor after a second store session commits version N+1. The stale UI remains open with a Vietnamese alert; its attempted 23:30 value and extra audit are not written. Duplicate names and negative/VND fields are not inputs of `/workforce`; disabled/permission cases are US29-03/04. Manual native-DPI confirmation remains required. |
| US29-03 | Disabled/unavailable | Tắt module/toggle/provider sandbox hoặc mô phỏng unavailable được mô tả trong guide; với feature local luôn bật thì ghi không áp dụng và kiểm route/action fail-closed. | UI thể hiện unavailable rõ ràng, không báo thành công giả, không mutation/audit giả; phần bán hàng/local không liên quan vẫn hoạt động nếu có quyền. | PASS — AUTOMATED | 2026-09-14: `WebViewUserTests.Disabled_workforce_module_is_hidden_and_direct_route_is_denied` passed 1/1; disabling “Bật nhân sự” hides the navigation link, direct `/workforce` fails closed at `/access-denied`, and core sales remains usable. |
| US29-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `/workforce`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | PASS — AUTOMATED | 2026-09-14: focused cashier parameter `Cashier_has_no_privileged_navigation_and_direct_route_is_denied("/workforce","Nhân sự")` passed 1/1; link is hidden, direct URL redirects to access denied, and the allowed sales page remains usable. |
| US29-05 | Restart/offline | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | PASS — AUTOMATED | 2026-09-14: same focused workforce test restarted during an active break and again after schedule/correction; active break resumed correctly and final attendance/schedule remained visible from the same local database. |
| US29-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; nếu có bản ghi paid/published/posted thì thử sửa cùng version/revision. | Recovery rõ ràng; kết quả đúng một lần; bản ghi bất biến không bị sửa ngầm; không double cash/order/stock/point/invoice/ticket/export. | PASS — AUTOMATED | 2026-09-14: Core `WorkforceTests` 6/6 verifies duplicate clock-in rejection, break-state guard, correction permission/reason/version checks, stale correction rejection, overlap preview/explicit override audit, atomic version-checked swap and stale replay rejection; no partial duplicate record is written. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/workforce`.
- **Dữ liệu synthetic tối thiểu:** nhân viên UAT-29, ca sáng/chiều, correction reason. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** tạo nhân viên, lịch làm, clock-in/out, sửa công có lý do, export/report. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** attendance tách khỏi work shift bán hàng; overlap/thiếu giờ bị chặn; audit correction; restart giữ dữ liệu. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **attendance tách work session; correction/schedule/export có audit**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewWorkforceTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Automated evidence — 2026-09-22 next-wave M5 refresh

- `TestResults/next-wave-m5-workforce-core-20260922.trx`: **12/12 passed**, 0 failed/skipped for `WorkforceTests` and `WorkShiftSchedulerTests`.
- `TestResults/next-wave-m5-workforce-webview-20260922.trx`: **1/1 passed**, 0 failed/skipped against the real Windows MAUI WebView for clock-in/break/restart/out, overnight schedules, overlap override, swap, stale correction, report/CSV, retention and audit.
- `TestResults/next-wave-m5-workforce-access-final-20260922.trx`: **6/6 passed**, 0 failed/skipped for workforce-named access, disabled-module and surface mappings. A preceding broad 25-case access run had one unrelated `/inventory` startup failure and is diagnostic only.
- This refresh is automated evidence, not independent clean-machine/manual workforce policy approval; payroll calculation remains intentionally out of scope.

## Automated evidence — 2026-09-15 focused rerun

- US29-01 post-fix attendance rerun: **1/1 passed, 0 failed, 0 skipped** in 25 seconds; TRX: `TestResults/us29-01-attendance-retest-20260915.trx`. It verifies clock-in success, absence of a second clock-in action, break start, full app restart while on break, restored break state, unavailable clock-out while resting, end break, clock-out and durable attendance. Focused Core `WorkforceTests.Clock_break_out_is_separate_from_cashier_work_session_and_durable` also passed **1/1** in 202 ms, including direct duplicate-clock rejection and separation from cashier work sessions.
- US29-02 authoritative boundary/stale-version run: **1/1 passed, 0 failed, 0 skipped** in 36 seconds; TRX: `TestResults/us29-02-boundary-stale-version-20260915.trx`. A real correction dialog stays open with version N while a second SQLite workforce-store session commits N+1. Submitting the stale dialog displays `Dữ liệu đã thay đổi trên thiết bị khác; hãy tải lại trước khi sửa.` inside the dialog, preserves the second session's clock-out/version, and creates no partial correction/audit. The same run covers seven additional applicable invalid/unavailable/overlap boundaries and successful recovery.
- Latest authoritative `WebViewWorkforceTests.Attendance_break_restart_schedule_and_reasoned_correction_are_durable`: **1/1 passed, 0 failed, 0 skipped** in 37 seconds; TRX: `TestResults/us29-swap-report-retention-authoritative-20260915.trx`. In addition to earlier schedule/correction coverage, it creates a second synthetic employee and schedule, swaps two employees atomically through the UI, checks `ScheduleSwap` actor/reason audit, checks report worked-hours/order/revenue/late fields, verifies the UTF-8 BOM Vietnamese CSV header and that its worked-hours/order/revenue/attendance values match the rendered report, moves a completed synthetic attendance two days back, purges it with yesterday's cutoff, proves a concurrent active attendance remains, and checks `RetentionPurge` actor/reason survives the purge and app restart.
- Focused cashier `/workforce` permission test: **1/1 passed** in 12 seconds; TRX: `TestResults/us29-workforce-permission-20260915.trx`. The privileged route/navigation fails closed. The manager E2E sees and executes **Xuất CSV**; Core separately rejects CSV export without `WorkforceExport`.
- Focused Core `WorkforceTests`: **6/6 passed** in 875 ms. This covers swap transaction/version replay (no half-write), retention deleting only old completed attendance while preserving audit, exact report attribution to attendance intervals, and CSV permission/no-payroll-inference.
- `DesignSystemContractTests`: **15/15 passed** in 338 ms after adding a semantic report-card test hook.
- Several development attempts are not evidence: date-picker automation initially targeted hidden controls/closed popovers, one report assertion assumed exactly one hour despite the real recorded break fraction, and an attempted cashier granular-export check correctly reached access denied before the page. These were corrected or replaced by the focused permission/Core evidence above.

### Scenario mapping requested on 2026-09-15

| Manual scenario | Automated status | Current evidence and remaining manual work |
|---|---|---|
| 5. Đổi ca | PASS — AUTOMATED | Two distinct synthetic employees are swapped; both schedule cards change owner; `ScheduleSwap` contains actor and reason. Core stale replay proves transactional no-half-write. Manual UAT-29 selection/visual confirmation remains required. |
| 7. Báo cáo và CSV | PASS — AUTOMATED | Report card checks worked time, orders, revenue and late minutes; downloaded text has UTF-8 BOM/Vietnamese header and matching row values. Manager export succeeds, cashier route is denied, and Core rejects export without the claim. Manual opening in Excel/native spreadsheet and cross-domain baseline sign-off remain required. |
| 9. Retention | PASS — AUTOMATED | On isolated disposable data, one completed record before cutoff is deleted, an active record remains, count/message are checked, and `RetentionPurge` audit remains after restart. Core confirms the same store rule. Manual backup/restore rehearsal and downstream order/cash/stock/cashier-shift baseline sign-off remain required. |

- Final expanded workforce run `WebViewWorkforceTests.Attendance_break_restart_schedule_and_reasoned_correction_are_durable`: **1/1 passed, 0 failed, 0 skipped** in 22 seconds; TRX: `TestResults/us29-schedule-overlap-correction-validation-final-20260915.trx`. The isolated E2E profile uses synthetic manager `Quản trị E2E` (not the operator's local `UAT29-MANAGER`) and verifies: overnight 22:00→06:00 schedule with **Qua đêm** badge; refresh; overlap blocked before explicit **Ghi đè lịch trùng**; override audit actor/reason; blank correction reason; clock-out-before-clock-in field error and recovery; correction audit; both schedules plus attendance after restart; duplicate clock-in and clock-out-during-break actions unavailable in the UI.
- Focused `WorkforceTests`: **6/6 passed** after the UI repair; covers direct duplicate clock-in, clock-out-during-break, missing correction reason, invalid correction range, stale correction version and overlap explicit-override rules without partial writes.
- Two preceding attempts are not passing evidence: one timed out in post-restart login readiness before the changed flows, and one exposed/fixed an E2E date-selector click against the hidden radio rather than its visible label.
- Final post-validation-fix `WebViewWorkforceTests.Attendance_break_restart_schedule_and_reasoned_correction_are_durable`: **1/1 passed, 0 failed, 0 skipped** in 38 seconds; TRX: `TestResults/us29-schedule-field-validation-final-20260915.trx`. It verifies blank reason and end-before-start errors stay visible inside the open dialog, set `aria-invalid` on the related controls, clear during correction, and then permit the valid schedule to save before continuing the restart/correction/audit/CSV flow.
- One preceding run failed at the existing post-restart login readiness timeout before reaching schedule validation; isolated reruns passed. It is not passing evidence.
- After the time-input consistency repair, `WebViewWorkforceTests.Attendance_break_restart_schedule_and_reasoned_correction_are_durable`: **1/1 passed, 0 failed, 0 skipped** in 27 seconds; TRX: `TestResults/us29-time-input-consistency-20260915.trx`. The test asserts all four schedule/correction inputs render as library `Input type="time"`, use one-minute steps and carry the same WebView indicator/background treatment as Reservations/Pricing, then verifies save, correction, audit, CSV and restart behavior.
- Focused workforce surface audits at 1440 px and 390 px: **2/2 passed**; TRX: `TestResults/us29-time-input-responsive-20260915.trx`.
- `DesignSystemContractTests`: **15/15 passed** after the UI change.
- Manual visual retest is still required at desktop and narrow width before restoring US29-01 to PASS.
- Earlier same-day `WebViewWorkforceTests.Attendance_break_restart_schedule_and_reasoned_correction_are_durable`: **1/1 passed, 0 failed, 0 skipped** in 32 seconds with `POS_RUN_WEBVIEW_E2E=1`; TRX: `TestResults/us29-workforce-rerun-20260915.trx`.
- The first invocation reached CSV export before the asynchronous JS callback completed; the E2E assertion was synchronized with the callback and the focused rerun passed. This was test timing stabilization, not a product behavior repair.
- User independently confirmed the basic US29-01 attendance/restart steps on the local UAT-29 employee profile. Schedule, correction and CSV remain automated evidence rather than manual sign-off.

## Automated evidence — 2026-09-14 focused rerun

- App build: **succeeded**, 0 errors, output `C:/tmp/pos-build-us29-verify/Debug/net10.0-windows10.0.19041.0/win-x64/Pos.App.exe`.
- `WebViewWorkforceTests.Attendance_break_restart_schedule_and_reasoned_correction_are_durable`: **1/1 passed** with `POS_RUN_WEBVIEW_E2E=1`; includes two app restarts, audit actor/reason and workforce CSV assertions.
- `WebViewUserTests.Disabled_workforce_module_is_hidden_and_direct_route_is_denied`: **1/1 passed**.
- Focused cashier permission parameter for `/workforce`: **1/1 passed**.
- Core `WorkforceTests` plus adjacent `WorkShiftSchedulerTests`: **12/12 passed**; the workforce subset is **6/6** and covers state guards, overlap, version/replay safety, retention/audit, report attribution and CSV export permission.
- Responsive `Surface_workforce_*` audit initially hit three transient initial-WebView timeouts; isolated retries for 1024, 390 and 320 each passed 1/1, while 1440 had already passed in the grouped run. Current focused evidence is therefore **4/4 passed** across 1440/1024/390/320; this still does not replace manual native-DPI UAT.
- This is automated evidence only; `US29-02` remains `NOT RUN` because all field-local UI invalid/boundary cases have not been driven through WebView. Manual workforce/payroll policy sign-off remains required.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| Người dùng (phiên hiện tại) | 2026-09-15 | current development build / schema 1 / `e1330bf` | Windows / local UAT-29 profile | Local SQLite; `UAT29-EMPLOYEE` synthetic account | PASS — basic attendance subset of US29-01 | User confirmation: clock-in, break, full app restart preserved break, end break, clock-out; no cashier-shift side effect observed |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.
