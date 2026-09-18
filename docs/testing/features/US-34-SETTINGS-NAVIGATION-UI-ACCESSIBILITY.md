# US-34 — Settings, navigation, UI contract và accessibility

**Capability:** US-34 — Cross-cutting app shell/settings/design/accessibility · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-09-15 — automated contract/functional/surface suite passed; manual assistive-technology UAT pending

> Bổ sung từ các design-system, navigation, accessibility và settings tests. Focused app contracts đạt **35/35**, Core contracts **29/29**; functional/design/settings selection đạt **53/53** sau isolated reruns; full four-width surface audit đạt **113/113** qua grouped run và focused regression reruns. Đây là cross-cutting automated smoke; keyboard-only, screen-reader, 200% native zoom và visual review độc lập vẫn bắt buộc.

> **RETEST REQUIRED — 2026-09-11:** focus indicator của `Input`/`Textarea` đã được chuẩn hóa toàn app; user/role editor chuyển lỗi xác định được về đúng field. Test lại focus bằng bàn phím và trạng thái invalid trên các dialog có input/textarea, đặc biệt `/users`.

> **RETEST REQUIRED — 2026-09-11:** dialog (mặc định `Dismissable=false`) **không còn đóng khi bấm ra ngoài hoặc Esc** — chỉ đóng bằng nút Hủy/✕; điều này áp dụng toàn app mọi dialog chưa chỉ định explicit. Test lại các dialog modal quen thuộc (user/role editor, menu/product editor, chi tiết đơn, cấu hình) theo đúng cách đóng mới.

> **RETEST REQUIRED — 2026-09-11:** scrollbar toàn app đã ẩn nút mũi tên trên/dưới (`::-webkit-scrollbar-button`); khu vực "Hình ảnh món" trong product editor đã `ShowFileIcon="false"` (chỉ giữ thumbnail preview + nút Chọn/Thay đổi). Test scroll trên list/page/dialog và product editor.
>
> **RETEST REQUIRED — 2026-09-11:** `/settings` không còn chứa quản lý bàn/bếp hoặc khách hàng. Navigation mới đưa quản lý bàn/bếp tới `/tables` và khách hàng tới `/customers`, chỉ hiển thị theo `DiningManage`/`KitchenManage`/`CustomersManage`; kiểm tra desktop, mobile, direct route và active state.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US34-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử app shell, sidebar/mobile navigation, shared page header, `/settings`, payment settings, VAT settings, receipt seller/printer config, date picker/combobox/file input controls, dialogs, responsive/narrow/200% zoom, keyboard/focus và static accessibility. Ngoài phạm vi: từng domain flow chuyên sâu đã có US riêng.

## Điều kiện tiên quyết

- Đã có admin/manager/cashier accounts theo [TEST-ACCOUNTS.md](../TEST-ACCOUNTS.md).
- Có baseline screenshots nếu thực hiện visual review.
- Dùng preview/loopback cho printer/network; không nhập secret thật.

## Dữ liệu kiểm thử

Dùng setting synthetic: VAT 0/8/10/100, seller name/address placeholder, receipt preview path, disabled/enabled payment methods, shift template `Ca UAT`.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US34-01 | Happy path | Mở `/settings và toàn bộ navigation`; tạo/chuẩn bị viewport desktop/narrow, keyboard only, screen reader smoke; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công; route permission/nav nhất quán; setting persisted; no native forbidden controls; WCAG smoke không lỗi blocker. | PASS — AUTOMATED | 2026-09-15: navigation/design/settings tests plus 113 four-width surface audits passed; `/kitchen` and optional `/inventory` were repaired/covered. Manual keyboard/screen-reader/native zoom remains pending. |
| US34-02 | Invalid/boundary | Chạy validation trong settings/dialogs và responsive widths 320/390/1024/1440. | Mỗi lỗi bị chặn bằng thông báo field-local/alert rõ ràng; không overflow; không ghi một phần. | PASS — AUTOMATED | 2026-09-15: focused settings/dialog validation, focus-trap, axe, overflow and design-contract runs passed. |
| US34-03 | Disabled/unavailable | Tắt module tùy chọn, restart, kiểm link/direct route và sales baseline. | Module ẩn/fail closed, setting persisted; phần bán hàng không liên quan vẫn hoạt động. | PASS — AUTOMATED | 2026-09-15: repeated feature-toggle save survives restart, disabled data protection fails closed and sales remains available; focused optional-module tests passed. |
| US34-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `/settings và toàn bộ navigation`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | PASS (AUTOMATED) | 2026-09-13: focused WebView permission run passed for `/settings` direct route/navigation as part of `WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied`; cashier link hidden and direct URL denied. |
| US34-05 | Restart/offline | Lưu settings/toggle, đóng app hoàn toàn, mở lại cùng profile; kiểm state và route. | Settings local phục hồi; navigation/direct route phản ánh state persisted. | PASS — AUTOMATED | 2026-09-15: settings and repeated feature-toggle state persist after full process restart; local shell remains usable without provider network. |
| US34-06 | Failure/retry/recovery | Lưu feature toggle lặp lại, restart, kiểm route bị tắt và sales baseline. | Save idempotent, fail closed, không vô hiệu hóa sales hoặc tạo mutation trùng. | PASS — AUTOMATED | 2026-09-15: `Feature_toggle_repeated_save_survives_restart_and_fails_closed_without_disabling_sales` passed after reacquiring post-restart locators. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/settings và toàn bộ navigation`.
- **Dữ liệu synthetic tối thiểu:** viewport desktop/narrow, keyboard only, screen reader smoke. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** kiểm sidebar/nav, shared page header, settings save/restart, keyboard tab/focus, aria labels. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** route permission/nav nhất quán; setting persisted; no native forbidden controls; WCAG smoke không lỗi blocker. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu mọi route operational: shared `PosPageHeader`, page shell, label typography, flat dialog, compact density, responsive layout, date picker state callback và searchable combobox/entity selectors. Visual regression ở shared theme phải kiểm tra các state create/edit/empty/populated/enabled/disabled.

## Dọn dẹp

Khôi phục settings về baseline, xóa preview/log tạm nếu không cần evidence, lưu screenshots đã redaction.

## Automated test mapping

- App: `DesignSystemContractTests`, `AccessibilityAuditTests`, `StartupReadinessMarkerTests`, settings assertions trong `RedesignedSurfacesTests`.
- WebView: `WebViewNavigationTests`, `WebViewDesignTests`, `WebViewSettingsTests`, `WebViewInteractionTests`, `WebViewQualityTests.Surface_audit`, `PosDesktopFlows.Capture_design_review_screenshots_for_main_surfaces`.
- Core: `VatSettingsTests`, `WorkShiftSchedulerTests`, `HardwareSupportTests`, `SupportDiagnosticsTests`, `VietnameseEncodingTests`.

## Automated evidence — 2026-09-15 comprehensive run

- App contract selection: **35/35 passed**; Core contract selection: **29/29 passed**; TRX `TestResults/us34-app-contracts-20260915.trx` and `TestResults/us34-core-contracts-20260915.trx`.
- Functional/design/settings selection reached **53/53 current passing cases**: grouped run passed 50/53; the two corrected sidebar-density cases and corrected feature-toggle restart case then passed in focused reruns (`TestResults/us34-feature-toggle-retry-20260915.trx`). A separate 27/28 dialog/permission selection had only a `/customers` login-readiness timeout; that exact parameter then passed 1/1 in `TestResults/us34-customers-permission-final-20260915.trx`. Failed startup executions are not passing evidence.
- `Surface_audit` grouped run passed 105/113 and exposed missing `/kitchen` plus inventory setup. Kitchen page/navigation were restored; all four kitchen surfaces passed in `TestResults/us34-kitchen-inventory-regression-fixed-20260915.trx`. Inventory desktop passed there, mobile passed 2/2 in `TestResults/us34-inventory-mobile-fixed-20260915.trx`, and the remaining 1440 contrast regression passed in `TestResults/us34-inventory-toast-contrast-fixed2-20260915.trx`. These focused reruns complete current evidence for all 113 parameterized surfaces.
- Success/error toast colors now use semantic AA surfaces. Manual keyboard-only traversal, screen-reader announcement/order, 200% native zoom and independent visual sign-off are still required.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Static/component accessibility tests không thay thế screen-reader/manual keyboard pass. Physical printer/drawer certification vẫn thuộc US-21.
