> **PARTIAL DEVICE EVIDENCE — 2026-10-07 (vivo V2134, Android 12, arm64, isolated `com.beansandbills.pos.navuat`):** operator-style UAT driven by real `adb input tap` on the device (coordinates from the Playwright/CDP bounding box **plus the status-bar offset** `screen.height − innerHeight`; without it every tap lands one row high). Verified on the compacted screen: **US00-04** login → `/open-shift` renders shift cards + opening-cash field; **US00-05** manual shift pick by tap → "Chọn thủ công Ca chiều."; preset chip `+1.000.000đ` by tap → input value `1.000.000`; "Đặt lại 0" by tap; focusing the cash field opens the **real soft keyboard** (`dumpsys input_method mInputShown=true`); an over-limit value shows the field-local red error "Tiền mặt đầu ca không được vượt quá 999.999.999.999 ₫." (screenshot `US00-05-boundary-error.png`). Evidence: `artifacts/mobile-uat-screens/uat-us00/` (run log + screenshots `US00-04-open-shift`, `US00-05-chip-1m`, `US00-05-typed-250k`, `US00-05-boundary-error`, `US00-19-after-restart`). Trap: `adb shell input text` at full speed drops keystrokes under the real IME (six digits arrived as "200"), so type one digit per command with a short delay. **Still NOT verified and keeping US00-04/05/19 RETEST REQUIRED:** submit with a valid value → `/store-setup`/home, the `_busy` "Đang mở ca..." state, the zero/`MaxOpeningCash` boundaries by tap, and restart persistence (a force-stop lands on `/login`; session restore/re-login must be re-checked). The run stopped because the phone dropped off USB (`adb devices` empty) mid-session — reconnect the device and resume. Owner Product QA; schema 1/protocol 2.

> **RETEST REQUIRED — 2026-10-06 compacted Open Shift screen (mobile) + Android TextZoom pin:** `OpenShift.razor` was rebuilt for phones (2-col shift cards, preset chips in one row, icon-only status header, shorter descriptions) and the Android WebView now pins `TextZoom=100` so the OS font scale (measured 1.54× on a vivo V2134) no longer multiplies fonts over the layout. Automated: `ShiftOpeningGateTests` 20/20 (`shift-mobile-contracts.trx`); physical-device before/after screenshots in `artifacts/mobile-uat-screens/{before,after}/00-open-shift*.png`. Manual retest before restoring PASS: US00-04/US00-05 flow on a real phone (select shift, typing opening cash, preset chips, numeric keypad with the soft keyboard, submit while busy, error and boundary cash states), plus login→open-shift→store-setup after restart and a large-system-font operator profile to confirm readability without overflow. Owner Product QA; schema 1/protocol 2; rebuild/restart required; no config/schema/backup change.

> **RETEST REQUIRED — 2026-10-03 asynchronous route admission/render fix:** The shared router now binds admission to the captured route/URI and discards stale asynchronous completions. Retest Local/Server/Client login/logout, rapid allowed/denied navigation, permission/shift revocation, restart/outage recovery, protected deep links and downstream sales/checkout/bills/orders/history/report navigation; Client must never instantiate local business pages or create SQLite. Current native rerun is pending; earlier PASS is historical, not current manual acceptance. Cover invalid/disabled/licence denial and reconcile pending intents before cleanup. Owner Product QA; schema 1/protocol 2; no customer config/schema/backup-format change. [Coverage/evidence](../LAN-INTERACTION-REGRESSION.md).

> **RETEST REQUIRED — 2026-09-30 LAN Client restart cash recovery evidence:** Focused Windows role-binary WebView E2E (`restart_e2e_impl-lan-cash-lost-response-rerun6.trx`) restarts only the LAN Client profile after a post-commit lost cash response and restores the secure-storage intent without creating client `pos.db3`. Broader startup/session revocation, physical LAN, Android, signed package and manual auth/shift testing remain NOT RUN/RETEST REQUIRED.
> **RETEST REQUIRED — 2026-09-30 LAN cash auth/shift:** Cash payment and cash receipt lookup now recheck `SalesCheckout`, active account/role/session, open shift and Sales/Tables licence; 401 clears LAN bearer while 403 keeps unknown payment unresolved. Retest permission revoked, shift closed and licence/module denied during payment/receipt before restoring PASS.

> **RETEST REQUIRED — 2026-09-30 LAN cancellation/logout semantics (Product QA/schema 1):** Caller-canceled LAN HTTP requests now propagate cancellation for session/licence/read/write/receipt methods instead of being treated as unavailable/unknown; internal timeout/transport/invalid-body remains fail-closed. LAN logout clears only the captured local bearer on unavailable/server failure and cannot clear a newer login token, while still surfacing caller cancellation. Retest Client logout, cancel/retry during login/session/licence refresh, lost-response receipt lookup, reconnect and Local auth unaffected. Focused Core/App tests 2/2, 21/21 and 37/37; no WebView, signed package, physical/two-device LAN or manual UAT.

> **RETEST REQUIRED — 2026-09-30 LAN session hardening (Product QA/schema 1):** LAN Client login with a server-open shift now lands on home/remembered destination instead of `/open-shift`. Session refresh now distinguishes unauthorized from temporary unavailable: only no bearer/401 clears the local shell identity; network/timeout/5xx/invalid session body keeps the current UI identity while later business requests fail closed. Retest enrolled Client login with/without open server shift, remembered return URL, permission revocation/401, closed shift/licence denial, reconnect after server outage, logout, restart and Local login unaffected. Focused App tests 52/52; no WebView, signed package, physical/two-device LAN or manual UAT.

> **RETEST REQUIRED — 2026-09-30 LAN client revocation callback follow-up (Product QA/schema 1):** A typed transport unauthorized event now clears the LAN Client shell immediately on exact HTTP `401` from business/session/receipt routes; `403` shift/licence denial, `404`/null receipt, `409` conflict and network failure must leave the session intact and show denial/unknown-write guidance. Retest remote login, permission removal while active, shell redirect/session display, receipt retry with same command ID, closed shift, expired licence and reconnect. Focused App host/shell tests 27/27 (`lan-revocation-implementation.trx`); no WebView, signed package, physical/two-device LAN or manual UAT.

# US-00 — Khởi động, đăng nhập, đăng xuất và mở ca

> **RETEST REQUIRED — 2026-09-30 LAN business-session revocation hardening (Product QA/schema 1):** LAN Server business endpoints now return `401` for revoked/permission-lost bearer tokens and `LanPinnedClient` clears tokens on `401` from any endpoint; closed shift and expired/missing licence remain `403` business denial. Bill lock requires `SalesCheckout`; table clean requires `DiningManage`; exact-intent receipts recheck the same permission/shift/licence and `404`/null remains unknown. Focused App/Core tests passed (`lan-server-authz-final.trx` 6/6, `lan-session-registry-authz.trx` 2/2); current rerun passed Core session 2/2 (`lan-session-registry-authz-rerun.trx`) and combined App LAN host/client sales 11/11 (`lan-app-authz-sales-rerun.trx`). No WebView, signed package, two-device physical LAN or manual UAT. Retest remote login, permission removal while signed in, closed shift, expired licence, receipt lookup after a lost response, reconnect/relogin and Local auth unaffected.

> **RETEST REQUIRED — 2026-09-30 LAN Client route admission fail-closed (Product QA/schema 1):** LAN Client direct protected routes are now denied before local pages can render; only login/logout/access-denied/not-found and the `/` sales workspace shell remain eligible, and unavailable feature policy fails closed for Client. Focused App route tests passed; full WebView, signed package, two-device LAN, and manual route-bypass UAT NOT RUN. Retest Client login/enrolment, direct `/checkout`/`/settings`/`/tables`/`/bills`/`/data-protection`, revoked session, closed shift, restart, and Local route behavior before release.

> **RETEST REQUIRED — 2026-09-29 role-neutral shell session (Product QA/schema 1):** Setup, login, logout, open-shift, access-denied, router and navigation now consume `IPosSession`; Local DI aliases the existing `AuthSession`, while immutable LAN Client builds use a server snapshot and refuse setup/open-shift until remote commands exist. Focused Local App shell tests passed 39/39; combined role/shell/probe passed 52/52; Windows LAN Client unenrolled startup 1/1 and Android emulator login smoke passed without local DB. Recheck all Local startup/auth/logout/open-shift/manual recovery states and direct protected routes after restart; separately verify Client failure messaging/enrolment once implemented. No schema/backup change. Signed installed Local/Client packages and manual UAT NOT RUN.

> **RETEST REQUIRED — 2026-09-27 fresh-target licence gate (Product QA/schema 1):** Importing `.bbbackup` to a new server now retains data but starts with expired trial, not a new sale entitlement. Core distribution/handover 25/25 and rebuilt Windows native login/blocked new sale → synthetic signed reissue via `/support` → menu/product available 1/1 (`handover-reissue-restart-final-20260927.trx`); backup/restore WebView 3/3 (`handover-backup-rebuilt-webview-20260927.trx`). Retest valid/invalid/wrong-shop signed reissue, disabled/permission/shift states, native restart, missing-key/deleted-state denial, failed transfer/retry, backup/restore, report/audit and rollback on installed Windows/Android; issuer/physical/manual NOT RUN. Earlier fresh-target login/menu PASS predates gate. No env/port/schema/backup format; two target-local marker files and updated binary/restart required.

> **RETEST REQUIRED — 2026-09-27 Android backup-policy change:** Automatic OS backup/device transfer is now disabled in Android APK (source contract/key-loss 2/2, packaged manifest verified false); before release retest installed update keeping app data, restart/login, attempted restore to new device (must fail closed), manual archive preservation and entitlement reissue procedure. Emulator OS backup/restore and physical device NOT RUN. No env/port/schema; see CONFIGURATION. Owner QA/schema 1.

> **RETEST REQUIRED — 2026-09-27 Android device-key/status-bar follow-up:** OrkoiApi35 disposable UI completed admin setup → login → open shift; persisted account/login after force-stop/restart, and after adding Android AES-GCM protected distribution state login reached sales catalogue across a second force-stop/restart. Previously login raised Windows DPAPI-only Blazor error. Android safe-area now separates status bar from the app header in portrait. Independent manual US00 setup/login/shift/logout, low-space/backup, credential/key-loss, landscape/IME and physical UAT still required; Windows distribution/credentials 22/22 and first-run/licence WebView 2/2 do not establish Android sign-off. No new customer setting/port/schema; see CONFIGURATION for internal secure key.

> **RETEST REQUIRED — 2026-09-27 Android startup mount (Product QA):** Android pre-migration guard now checks free bytes on the POS data mount, not `/`; a previous APK crashed on the emulator when `/` reported 50 MB despite `/data` having 4.1 GB. Verify fresh profile, restart with an existing database, genuinely low `/data` (must block without damaging DB), recovery after freeing space, backup/integrity and login/shift after restart. Core low/adequate-space 1/1 and Windows first-run WebView 1/1 pass; Android APK process smoke passed, but initial screenshot showed a System UI ANR overlay; setup rendered after dismissing it, but no interactive Android PASS. Prior US00 manual retests remain open; no config/schema/secret change.

> **2026-09-27 test-only TLS table query:** every request independently rechecks employee permission and open shift; closing a shift denies the query even with a previously valid bearer. App SQLite/TLS tests 2/2, unchanged native startup 2/2; no POS authentication, UI, real LAN or signed-licence path changed. No impact to existing manual US00 steps; their earlier RETEST REQUIRED remains. No config/secret/schema/backup/installer/restart change. Before shipping a client, test login/role changes/closed shift/reconnect on two devices.

**Capability:** US-00 — Startup/auth/session/shift · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-09-25 — focused automated opening-cash tests; independent manual retest pending

> **RETEST REQUIRED — 2026-09-25 (tiền đầu ca, Product QA):** `OpenShift` nay nối sự kiện `oninput` của library `Input` vào bộ lọc số; `Immediate=true` trước đây chỉ là thuộc tính HTML chuyển tiếp và không gọi Blazor state khi gõ. App `ShiftOpeningGateTests` **20/20**; WebView `Opening_cash_filters_non_digit_characters` **2/2**, invalid input **2/2** (rerun), preset/clamp/reset **1/1**, boundary + native restart **2/2** và gõ từng phím/dán/blur/lưu **1/1** (`POS_RUN_WEBVIEW_E2E=1`). Lần đầu bài gõ/dán lỗi vì test chỉ chờ 5 giây trong khi trang kết ca còn đang tải; tăng timeout cho assertion và chạy lại đạt **1/1**, không tính lần lỗi là PASS. Đợt WebView gộp trước đó **2/3** do một ca không khởi động được CDP, *không* tính là đạt; ca đó đạt khi chạy lại. Các PASS thủ công US00-05, US00-09…16 chuyển thành **RETEST REQUIRED** cho bản này; tự động không thay UAT gõ/dán, blur, lưu, restart trên máy UAT. Không chạy full WebView suite vì chỉ sửa ô tiền mở ca; các luồng auth/kết ca còn lại nên smoke test trước release. Không đổi config/schema/backup/secret; rebuild/restart desktop sau backup.

> **RETEST REQUIRED — 2026-09-11 (kết ca):** khi lịch backup đã cấu hình, kết ca thành công giờ tạo backup; nếu backup lỗi, ca vẫn đóng đúng một lần và UI giữ cảnh báo thay vì điều hướng. Các PASS login/mở ca không bị ảnh hưởng, nhưng mọi bằng chứng kết ca trước thay đổi không còn là bằng chứng hiện tại.

## Cách dùng checklist

1. Điền thông tin lần chạy bên dưới.
2. Chạy từng test case theo thứ tự từ `US00-01`.
3. Ghi một trạng thái: `PASS`, `FAIL`, `BLOCKED`, hoặc `NOT RUN`.
4. Khi `FAIL/BLOCKED`, ghi issue và evidence ngay trên cùng dòng; không chỉ đánh dấu chung cả feature.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

App start, first setup, login, logout, route gate, session và mở ca tại `/setup`, `/login`, `/logout`, `/open-shift`. Không test cloud identity, payroll hoặc kết ca chuyên sâu trong guide này.

## Điều kiện tiên quyết

- Dùng database UAT, không dùng dữ liệu khách hàng thật.
- Tài khoản trong [TEST-ACCOUNTS.md](../TEST-ACCOUNTS.md); password mặc định `1`.
- Để test màn hình mở ca, tài khoản phải **không có ca đang mở**. Nếu ca cũ còn mở, app khôi phục ca đó và chuyển thẳng vào màn hình làm việc — đây là hành vi persistence mong đợi.
- Account `locked` phải inactive; account `minimal` chỉ có `Sales.Access`.

## Dữ liệu kiểm thử

- Hợp lệ: `admin` / `1`.
- Sai password: `admin` / `sai`.
- Inactive: `locked` / `1`.
- Tiền đầu ca hợp lệ: `0`, `1000000`.
- Tiền đầu ca sai: trống, `-1`, `1000.5`, `1e6`, `abc1000`, `1000000000000`.

## Kịch bản kiểm thử

### A. Happy path và authentication chính — chạy theo thứ tự

| ID | Test case | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US00-01 | App start | Tắt và mở app. | Có user → hiện `/login`; database sạch → hiện `/setup`; first admin sau login/mở ca được hướng dẫn vào `/store-setup` nhưng có thể vào bán hàng. | RETEST REQUIRED | 2026-09-22: `WebViewQualityTests.First_run_setup_login_and_open_shift_via_real_forms` passed **1/1**, 0 failed/skipped, in `TestResults/next-wave-m2-first-run-final5-20260922.trx`. A real MAUI process with an isolated empty profile opened `/setup`; after creating the first administrator, a full process restart opened `/login`, then login/open-shift reached the resumable store wizard and **Vào bán hàng** opened sales. |
| US00-02 | Login đúng | Nhập `admin` / `1`, bấm **Đăng nhập**. | Login thành công; không có tùy chọn ghi nhớ username. | **RETEST REQUIRED — 2026-09-29** | User xác nhận login OK. |
| US00-03 | Logout | Từ sidebar bấm **Đăng xuất**, sau đó thử Back/direct protected URL. | Về `/login`; không vào lại protected route. | **RETEST REQUIRED — 2026-09-29** | User xác nhận logout OK. |
| US00-04 | Hiện màn hình mở ca | Bảo đảm admin không có ca đang mở; login lại. | Điều hướng đến `/open-shift`; thấy các nút ca và tiền đầu ca. | **RETEST REQUIRED — 2026-09-29** | User xác nhận OK. |
| US00-05 | Chọn và mở ca | Chọn ca, nhập `1000000`, bấm **Bắt đầu ca**. | Vào trang được yêu cầu hoặc trang bán hàng; ca mở đúng một lần. | **RETEST REQUIRED — 2026-09-25** | PASS 2026-09-10 là lịch sử; `oninput` tiền đầu ca thay đổi. Thử gõ/dán, blur, submit, restart và xác nhận không mở ca trùng. |
| US00-06 | Khôi phục ca | Logout, login lại khi ca trên vẫn đang mở. | Không hỏi chọn ca lần nữa; khôi phục ca đang mở và vào app. | **RETEST REQUIRED — 2026-09-29** | User xác nhận OK. |
| US00-07 | Login sai | Logout; nhập `admin` / `sai`. | Báo “Tên đăng nhập hoặc mật khẩu không đúng”; password được xóa. | **RETEST REQUIRED — 2026-09-29** | User xác nhận OK. |
| US00-07A | Thiếu username | Để trống username, nhập password rồi submit. | Username viền đỏ; “Vui lòng nhập tên đăng nhập.” nằm ngay dưới username; không dùng alert chung. | **RETEST REQUIRED — 2026-09-29** | User xác nhận OK. |
| US00-07B | Thiếu password | Nhập username, để trống password rồi submit. | Password viền đỏ; “Vui lòng nhập mật khẩu.” nằm ngay dưới password; không dùng alert chung. | **RETEST REQUIRED — 2026-09-29** | User xác nhận OK. |
| US00-08 | Account inactive | Nhập `locked` / `1`. | Báo “Tài khoản đã bị vô hiệu hóa. Vui lòng liên hệ quản trị viên.”; không báo nhầm là sai password. | **RETEST REQUIRED — 2026-09-29** | User xác nhận OK. |

### B. Invalid/boundary — tiền đầu ca

Điều kiện: login thành công, chưa có ca mở, đang ở `/open-shift`. Với mỗi dòng, chọn một ca rồi nhập giá trị.

| ID | Giá trị | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---:|---|---|---|
| US00-09 | `0` | PASS, mở ca với 0 VND. | **RETEST REQUIRED — 2026-09-25** | PASS 2026-09-11 là lịch sử; xác nhận giá trị lưu sau restart. |
| US00-10 | `1000000` | PASS, lưu đúng 1.000.000 VND. | **RETEST REQUIRED — 2026-09-25** | PASS 2026-09-11 là lịch sử; gõ/dán, blur và kiểm tra hiển thị `1.000.000` + snapshot sau restart. |
| US00-11 | Trống | Input viền đỏ; lỗi bắt buộc ngay dưới input; không tạo ca. | **RETEST REQUIRED — 2026-09-25** | PASS 2026-09-11 là lịch sử; kiểm tra `aria-invalid`, không có ca lưu. |
| US00-12 | `-1` | Không thể nhập dấu `-`; ô tiền chỉ nhận chữ số. | **RETEST REQUIRED — 2026-09-25** | PASS 2026-09-11 là lịch sử; thử gõ và dán `-1`. |
| US00-13 | `1000.5` | Dấu thập phân bị chặn; chữ số hợp lệ được hiển thị với phân cách hàng nghìn. | **RETEST REQUIRED — 2026-09-25** | PASS 2026-09-11 là lịch sử; thử gõ và dán. |
| US00-14 | `1e6` | Chữ `e` bị chặn; chỉ chữ số hợp lệ được nhận. | **RETEST REQUIRED — 2026-09-25** | PASS 2026-09-11 là lịch sử; thử gõ và dán. |
| US00-15 | `abc1000` | Chữ cái bị chặn; số hợp lệ hiển thị `1.000`. | **RETEST REQUIRED — 2026-09-25** | PASS 2026-09-11 là lịch sử; thử gõ và dán. |
| US00-16 | `1000000000000` | Hiển thị `1.000.000.000.000`, báo lỗi vượt tối đa và không tạo ca. | **RETEST REQUIRED — 2026-09-25** | PASS 2026-09-11 là lịch sử; vượt tối đa phải báo lỗi ngay dưới input và không lưu ca. |

### C. Các trạng thái bắt buộc khác

| ID | Nhóm | Cách test | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US00-17 | Disabled/unavailable | Disable toàn bộ template ca hoặc test ngoài giờ cấu hình. | Hiện cảnh báo rõ; admin có nút mở `/settings` để kích hoạt/tạo ca mà không cần mở ca trước; tài khoản khác được hướng dẫn liên hệ quản trị viên. | **RETEST REQUIRED — 2026-09-29** | User xác nhận luồng phục hồi admin OK. |
| US00-18 | Permission denial | Login `minimal`, mở direct URL `/users`. | Route chuyển sang `/access-denied`; tài khoản không có `Users.Manage`/`Roles.Manage`, không render UI quản trị. | **RETEST REQUIRED — 2026-09-29** | `ShiftOpeningGateTests.User_without_management_permissions_is_redirected_from_users_to_access_denied`; người test không cần tự mở route bị ẩn. |
| US00-19 | Restart/offline | Mở ca, restart app và ngắt mạng. | Dữ liệu local phục hồi; login/mở ca không phụ thuộc cloud. | **RETEST REQUIRED — 2026-09-29** | User xác nhận OK. |
| US00-20 | Failure/retry/recovery | Double-click **Bắt đầu ca**, restart quanh lúc lưu. | Chỉ một ca được tạo; retry không nhân đôi. Sau PASS phải giữ đúng account/session/quyền route, không tạo order và ledger chỉ có opening cash. | **PASS — automated 2026-09-11** | App test xác minh 2 lời gọi đồng thời + retry bằng session mới chỉ lưu một ca. SQLite integration test xác minh đúng user/work session và permission snapshot sau restart, route permissions `Settings.Manage`/`Users.Manage` còn hiệu lực, 0 order, đúng 1 cash movement loại `OpeningCash` thuộc ca/account đó. |

## Ảnh hưởng liên quan

Sau khi PASS, kiểm tra user/session/work session đúng account, route permission đúng, không tạo order hoặc cash movement ngoài opening cash. Nếu route protected bị bypass hoặc tạo hai ca, dừng test và ghi issue.

## Dọn dẹp

Kết ca qua UI nếu test đã tạo ca có giao dịch. Khi lịch backup bật, xác nhận có package mới; nếu backup lỗi, không kết ca lần hai và kiểm tra report ca trước khi chạy backup thủ công. Chỉ reset/xóa ca trực tiếp trên database UAT khi ca hoàn toàn rỗng và đã xác nhận không có dữ liệu downstream.

Để đưa **app đã cài** về first-run nhanh và an toàn trên máy UAT, chạy `./scripts/reset-pos-local-profile.ps1`. Script dừng `Pos.App`, chuyển toàn bộ `%LOCALAPPDATA%\BeansAndBills\POS` sang `ResetArchives\POS-<timestamp>`, tạo profile sạch và giữ lại trạng thái licence/trial đã ký; mở app lại sẽ vào `/setup`. Không dùng trên máy cửa hàng khi chưa có backup đã xác minh và phê duyệt của chủ dữ liệu.

## Automated test mapping

- `US00-01..03,07,08`: `FirstRunSetupTests`, `LocalLoginTests`, `SessionLogoutTests`, `AuthenticationTests`, `DeactivatedLoginTests`.
- `US00-04..06`: `ShiftOpeningGateTests`, `AuthenticationTests`.
- `US00-09..16`: `ShiftOpeningGateTests.Open_shift_*` (**20/20** toàn lớp sau khi sửa `oninput`; WebView nhập số/invalid/preset/boundary/gõ-dán **8/8** qua các nhóm tập trung, không phải full suite).
- `US00-17..20`: `WorkShiftSchedulerTests`, `FailedLoginThrottleTests`, focused WebView auth/shift tests với `POS_RUN_WEBVIEW_E2E=1`.
- 2026-09-20 US00-01 current-tree evidence: `us00-01-first-run-restart-final-20260920.trx` **1/1 passed, 0 failed/skipped**. It drives the real first-run form from an empty isolated profile, restarts the native process, verifies the existing-user login route, then logs in and opens a shift.
- 2026-09-19 focused auth expansion: `us00-auth-boundaries-first-20260919.trx` **2/2 passed, 0 failed/skipped**. Real first-run setup rejects display names over 100 and usernames over 64 characters, normalizes the full-width Unicode username `ａｄｍｉｎ`, then logs in as `ADMIN`. Login preserves the value while reveal/hide toggles `password`/`text`, locks after five wrong passwords with the same generic error for a correct credential during lockout, and succeeds after the 30-second expiry. `AuthenticationTests` + `FailedLoginThrottleTests` passed **22/22**; `FirstRunSetupTests` passed **3/3** after its route fixture registered the newly required settings dependency. Concurrent first-admin atomicity remains Core/Data evidence rather than a two-process UI test.

## Bằng chứng thủ công

| Test case fail/blocked | Screenshot/log đã redaction | Issue | Retest result |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

Người phê duyệt: ____ · Chữ ký: ____

## Giới hạn đã biết

- Ca đang mở được persistence theo user; vì vậy login sẽ bỏ qua `/open-shift`. Đây không phải lỗi nếu `US00-06` PASS.
- Password local POS chỉ yêu cầu không trống.
- Automated tests không thay thế manual restart, keyboard, screen reader hoặc clean-profile UAT.
