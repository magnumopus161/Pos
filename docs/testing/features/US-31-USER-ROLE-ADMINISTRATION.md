# US-31 — Quản lý người dùng, vai trò và phân quyền

> **2026-09-25 E2E rerun:** selected User cases 28/29; role focus indicator thất bại trong aggregate, chạy riêng 1/1 PASS (`us-retest-role-focus-isolated-20260925.trx`), aggregate **không** phải 29/29. [Chi tiết](RETEST-E2E-20260925.md). Đã chạy toàn User class **43/43** (`us-retest-user-complete-20260925.trx`); chưa kiểm physical keyboard/screen reader; manual US31 RETEST REQUIRED.

**Capability:** US-31 — User/role administration · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-09-11

> Bổ sung từ test case hiện có vì quản lý account/role là foundational POS feature nhưng không nằm trong US-01→US-30 roadmap gap ban đầu.

> **2026-09-25 — US31-01/04 RETEST REQUIRED:** Sidebar permission và signed-subscription module cùng quyết định visibility; sau chỉnh role, import/gia hạn hoặc restart cần kiểm link ngay và direct route với cashier/admin trên desktop/mobile. E2E subscription Mini→Pro 1/1 và App a11y/design 34/34 không thay kiểm thử phân quyền theo vai trò; lượt lọc WebView legacy timeout không TRX. Lịch sử PASS dưới đây đã hết hiệu lực với navigation hiện tại. Product QA; development/schema 1; no config/schema/secret change, rebuild desktop/backup trước cập nhật.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US31-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử `/users`, role editor, permission editor, deactivation/reactivation, duplicate username, password update/keep, self-protection và access denied. Ngoài phạm vi: cloud OIDC, HR payroll và production IAM.

## Điều kiện tiên quyết

- Đã hoàn tất [US-00](US-00-STARTUP-AUTH-SESSION-SHIFT.md) và có admin đang login.
- Chuẩn bị tài khoản/role theo [TEST-ACCOUNTS.md](../TEST-ACCOUNTS.md).
- Backup database trước khi thử deactivate/admin permission edge cases.

## Dữ liệu kiểm thử

Tạo users synthetic: `cashier`, `minimal`, `locked`, `catalog`, `data-support`; password `1` hoặc giá trị non-empty khác. Tạo role synthetic `UAT Role <timestamp>` để tránh đụng role thật.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US31-01 | Happy path | Admin tạo role, chọn permission, tạo user; sửa tên hiển thị của chính admin đang đăng nhập và quan sát sidebar không reload/login lại; edit role; khi giảm quyền role đang được gán, bấm `Xác nhận và lưu`; login user mới; quay lại admin reactivate/deactivate. | User/role lưu đúng; sidebar cập nhật tên/avatar ngay sau self-edit; xác nhận giảm quyền thực sự lưu và đóng dialog; permission materialize sau login; dialog compact/accessibility đúng; password không hiển thị lại. | RETEST REQUIRED | User xác nhận OK sau fix `Xác nhận và lưu`. Automated bổ sung 2026-09-19: `Assigned_role_cannot_be_deleted_deactivation_blocks_login_and_password_reset_recovers` xác minh deactivate/reactivate role và reset password, cùng `Confirming_permission_reduction_saves_the_assigned_role`, `Editing_current_account_updates_sidebar_without_relogin`. |
| US31-02 | Invalid/boundary | Bỏ trống display name/username/role name/password khi bắt buộc; tạo role không chọn quyền; username duplicate khác hoa/thường/Unicode; tên hiển thị >100, username >64, tên role >80 hoặc mô tả role >500 ký tự. | Field-local validation; role phải có ít nhất một quyền; không ghi một phần; duplicate username bị chặn case-insensitive/normalized; UI nêu rõ giới hạn. | PASS — 2026-09-11 | User xác nhận OK sau khi bổ sung validation role phải có quyền và giới hạn độ dài. Automated: `Role_without_permissions_is_rejected_field_locally`. |
| US31-03 | Disabled/unavailable | Deactivate user; inactive role; thử login bằng đúng mật khẩu hoặc tiếp tục dùng session cũ sau khi role bị tắt. | Login/action fail closed; đúng credentials nhận thông báo tài khoản bị vô hiệu hóa; username sai hoặc password sai vẫn dùng thông báo generic. | PASS — 2026-09-11 | User xác nhận OK. Automated 2026-09-19: real WebView deactivates an assigned role, rejects correct credentials with the inactive-account message, reactivates it, rejects the old password after reset and accepts the new password; Core `DeactivatedLoginTests` also passes. |
| US31-04 | Permission denial | Dùng cashier/minimal mở `/users` bằng nav/direct URL hoặc gọi action quản trị. | Không thấy nav/action; direct route access denied; không I/O trước authorization. | RETEST REQUIRED | `WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied` (gồm `/users`); không manual vì UI cố tính ẩn nav. |
| US31-05 | Restart/offline | Tạo role/user, restart app, login lại từng role. | Role/permission/user state bền vững local; không cần cloud. | PASS — 2026-09-11 | User xác nhận OK sau restart. |
| US31-06 | Failure/retry/recovery | Cancel dialog sau edit; double-click save; lỗi duplicate/concurrent role update; thử xóa role đang được assign hoặc làm mất critical admin permission cuối cùng. | Cancel không mutate; save idempotent; role assigned không bị xóa; không mất last full admin/owner authority. | PASS — 2026-09-11 (E2E) | Automated 2026-09-19: real WebView confirms deleting the assigned role leaves both confirmation and role intact; focused user/role selection passed 5/5. Also `Role_create_search_edit_and_cancel_preserves_saved_name`, `Duplicate_username_is_rejected_and_current_admin_cannot_disable_self`; Core role/deactivation suite passed 16/16 including final-admin safeguards. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/users, /roles`.
- **Dữ liệu synthetic tối thiểu:** user uat31-manager/cashier, role UAT31. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** tạo role, gán/bỏ quyền, tạo user, reset password, disable user, thử route ngay sau đổi quyền. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** permission snapshot/session refresh đúng; không tự khóa admin cuối cùng; audit user/role đầy đủ. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu nav, route protection, audit/log nếu có, và mọi permission-sensitive module: menu, cash ledger, inventory, reports, support. Không dùng tài khoản test trên dữ liệu thật.

## Dọn dẹp

Deactivate hoặc xóa database chứa users synthetic. Khôi phục role admin đầy đủ trước khi kết thúc để tránh khóa tester khỏi app.

## Automated test mapping

- Core: `RoleAuthorizationTests`, `AuthenticationTests`, `DeactivatedLoginTests`, `FailedLoginThrottleTests`.
- App: `LocalLoginTests`, `SessionLogoutTests`, `DesignSystemContractTests`, user/role tests trong `RedesignedSurfacesTests`.
- WebView: `WebViewUserTests`, `WebViewNavigationTests`, `WebViewBoundaryTests.Anonymous_direct_routes_require_login`.
- Evidence 2026-09-19: `us31-role-user-focused-final-20260919.trx` **5/5 passed, 0 failed/skipped** and `us31-role-core-20260919.trx` **16/16 passed**. The focused lifecycle creates an assigned custom role/user, blocks deletion, confirms deactivation, rejects login, reactivates, resets password, rejects the old password and accepts the new one while preserving least-privilege navigation.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | 2026-09-11 | current build | Windows | User (manual) + E2E | Pass | US31-01, 02, 03, 05 manual; US31-04, 06 bằng E2E |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Role/permission là local POS authorization, không thay thế enterprise IAM. (Ghi chú 2026-09-11: Commercial Web identity đã bị xoá cùng nền tảng Commercial.) Password UAT local chỉ cần non-empty.

Giới hạn nhập: tên hiển thị 100 ký tự, username 64 ký tự, tên vai trò 80 ký tự và mô tả vai trò 500 ký tự. Xóa role luôn yêu cầu xác nhận; role đang được tài khoản sử dụng vẫn không thể xóa.