# US-00 — Khởi động, đăng nhập, đăng xuất và mở ca

**Capability:** US-00 — Startup/auth/session/shift · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-09-20 — first-run clean/existing-user startup E2E plus prior login/logout/shift evidence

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
| US00-01 | App start | Tắt và mở app. | Có user → hiện `/login`; database sạch → hiện `/setup`; first admin sau login/mở ca được hướng dẫn vào `/store-setup` nhưng có thể vào bán hàng. | PASS — AUTOMATED | 2026-09-22: `WebViewQualityTests.First_run_setup_login_and_open_shift_via_real_forms` passed **1/1**, 0 failed/skipped, in `TestResults/next-wave-m2-first-run-final5-20260922.trx`. A real MAUI process with an isolated empty profile opened `/setup`; after creating the first administrator, a full process restart opened `/login`, then login/open-shift reached the resumable store wizard and **Vào bán hàng** opened sales. |
| US00-02 | Login đúng | Nhập `admin` / `1`, bấm **Đăng nhập**. | Login thành công; không có tùy chọn ghi nhớ username. | **PASS — 2026-09-10** | User xác nhận login OK. |
| US00-03 | Logout | Từ sidebar bấm **Đăng xuất**, sau đó thử Back/direct protected URL. | Về `/login`; không vào lại protected route. | **PASS — 2026-09-10** | User xác nhận logout OK. |
| US00-04 | Hiện màn hình mở ca | Bảo đảm admin không có ca đang mở; login lại. | Điều hướng đến `/open-shift`; thấy các nút ca và tiền đầu ca. | **PASS — 2026-09-10** | User xác nhận OK. |
| US00-05 | Chọn và mở ca | Chọn ca, nhập `1000000`, bấm **Bắt đầu ca**. | Vào trang được yêu cầu hoặc trang bán hàng; ca mở đúng một lần. | **PASS — 2026-09-10** | User xác nhận OK. |
| US00-06 | Khôi phục ca | Logout, login lại khi ca trên vẫn đang mở. | Không hỏi chọn ca lần nữa; khôi phục ca đang mở và vào app. | **PASS — 2026-09-10** | User xác nhận OK. |
| US00-07 | Login sai | Logout; nhập `admin` / `sai`. | Báo “Tên đăng nhập hoặc mật khẩu không đúng”; password được xóa. | **PASS — 2026-09-10** | User xác nhận OK. |
| US00-07A | Thiếu username | Để trống username, nhập password rồi submit. | Username viền đỏ; “Vui lòng nhập tên đăng nhập.” nằm ngay dưới username; không dùng alert chung. | **PASS — 2026-09-11** | User xác nhận OK. |
| US00-07B | Thiếu password | Nhập username, để trống password rồi submit. | Password viền đỏ; “Vui lòng nhập mật khẩu.” nằm ngay dưới password; không dùng alert chung. | **PASS — 2026-09-11** | User xác nhận OK. |
| US00-08 | Account inactive | Nhập `locked` / `1`. | Báo “Tài khoản đã bị vô hiệu hóa. Vui lòng liên hệ quản trị viên.”; không báo nhầm là sai password. | **PASS — 2026-09-11** | User xác nhận OK. |

### B. Invalid/boundary — tiền đầu ca

Điều kiện: login thành công, chưa có ca mở, đang ở `/open-shift`. Với mỗi dòng, chọn một ca rồi nhập giá trị.

| ID | Giá trị | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---:|---|---|---|
| US00-09 | `0` | PASS, mở ca với 0 VND. | **PASS — 2026-09-11** | User xác nhận OK. |
| US00-10 | `1000000` | PASS, lưu đúng 1.000.000 VND. | **PASS — 2026-09-11** | User xác nhận OK. |
| US00-11 | Trống | Input viền đỏ; lỗi bắt buộc ngay dưới input; không tạo ca. | **PASS — 2026-09-11** | User xác nhận OK. |
| US00-12 | `-1` | Không thể nhập dấu `-`; ô tiền chỉ nhận chữ số. | **PASS — 2026-09-11** | User xác nhận không muốn trình duyệt báo lỗi mặc định. |
| US00-13 | `1000.5` | Dấu thập phân bị chặn; chữ số hợp lệ được hiển thị với phân cách hàng nghìn. | **PASS — 2026-09-11** | User xác nhận OK. |
| US00-14 | `1e6` | Chữ `e` bị chặn; chỉ chữ số hợp lệ được nhận. | **PASS — 2026-09-11** | User xác nhận OK. |
| US00-15 | `abc1000` | Chữ cái bị chặn; số hợp lệ hiển thị `1.000`. | **PASS — 2026-09-11** | User xác nhận OK. |
| US00-16 | `1000000000000` | Hiển thị `1.000.000.000.000`, báo lỗi vượt tối đa và không tạo ca. | **PASS — 2026-09-11** | User xác nhận OK. |

### C. Các trạng thái bắt buộc khác

| ID | Nhóm | Cách test | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US00-17 | Disabled/unavailable | Disable toàn bộ template ca hoặc test ngoài giờ cấu hình. | Hiện cảnh báo rõ; admin có nút mở `/settings` để kích hoạt/tạo ca mà không cần mở ca trước; tài khoản khác được hướng dẫn liên hệ quản trị viên. | **PASS — 2026-09-11** | User xác nhận luồng phục hồi admin OK. |
| US00-18 | Permission denial | Login `minimal`, mở direct URL `/users`. | Route chuyển sang `/access-denied`; tài khoản không có `Users.Manage`/`Roles.Manage`, không render UI quản trị. | **PASS — automated 2026-09-11** | `ShiftOpeningGateTests.User_without_management_permissions_is_redirected_from_users_to_access_denied`; người test không cần tự mở route bị ẩn. |
| US00-19 | Restart/offline | Mở ca, restart app và ngắt mạng. | Dữ liệu local phục hồi; login/mở ca không phụ thuộc cloud. | **PASS — 2026-09-11** | User xác nhận OK. |
| US00-20 | Failure/retry/recovery | Double-click **Bắt đầu ca**, restart quanh lúc lưu. | Chỉ một ca được tạo; retry không nhân đôi. Sau PASS phải giữ đúng account/session/quyền route, không tạo order và ledger chỉ có opening cash. | **PASS — automated 2026-09-11** | App test xác minh 2 lời gọi đồng thời + retry bằng session mới chỉ lưu một ca. SQLite integration test xác minh đúng user/work session và permission snapshot sau restart, route permissions `Settings.Manage`/`Users.Manage` còn hiệu lực, 0 order, đúng 1 cash movement loại `OpeningCash` thuộc ca/account đó. |

## Ảnh hưởng liên quan

Sau khi PASS, kiểm tra user/session/work session đúng account, route permission đúng, không tạo order hoặc cash movement ngoài opening cash. Nếu route protected bị bypass hoặc tạo hai ca, dừng test và ghi issue.

## Dọn dẹp

Kết ca qua UI nếu test đã tạo ca có giao dịch. Khi lịch backup bật, xác nhận có package mới; nếu backup lỗi, không kết ca lần hai và kiểm tra report ca trước khi chạy backup thủ công. Chỉ reset/xóa ca trực tiếp trên database UAT khi ca hoàn toàn rỗng và đã xác nhận không có dữ liệu downstream.

Để đưa **app đã cài** về first-run nhanh và an toàn trên máy UAT, chạy `./scripts/reset-pos-local-profile.ps1`. Script dừng `Pos.App`, chuyển toàn bộ `%LOCALAPPDATA%\BeansAndBills\POS` sang `ResetArchives\POS-<timestamp>`, tạo profile sạch và giữ lại trạng thái licence/trial đã ký; mở app lại sẽ vào `/setup`. Không dùng trên máy cửa hàng khi chưa có backup đã xác minh và phê duyệt của chủ dữ liệu.

## Automated test mapping

- `US00-01..03,07,08`: `FirstRunSetupTests`, `LocalLoginTests`, `SessionLogoutTests`, `AuthenticationTests`, `DeactivatedLoginTests`.
- `US00-04..06`: `ShiftOpeningGateTests`, `AuthenticationTests`.
- `US00-09..16`: `ShiftOpeningGateTests.Open_shift_*`.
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
