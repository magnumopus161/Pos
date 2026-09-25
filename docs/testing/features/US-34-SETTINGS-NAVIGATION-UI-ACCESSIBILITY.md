# US-34 — Settings, navigation, UI contract và accessibility

> **2026-09-25 E2E rerun:** Navigation 17/17, selected User 28/29 (focus indicator passed isolated 1/1); App contracts 40/40. Lượt Settings đầu cũ SePay timed out **without TRX**; test cập nhật Xinvoice qua 1/1 và toàn Settings **16/16** (`us-retest-settings-complete-20260925.trx`), toàn User **43/43** (`us-retest-user-complete-20260925.trx`). [Chi tiết](RETEST-E2E-20260925.md). Manual DPI/keyboard/screen reader/US34 RETEST REQUIRED.

**Capability:** US-34 — Cross-cutting app shell/settings/design/accessibility · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-09-23 — native border-pointer and forced-colors automation passed; manual assistive-technology/DPI UAT pending

> Bổ sung từ các design-system, navigation, accessibility và settings tests. Focused app contracts đạt **35/35**, Core contracts **29/29**; functional/design/settings selection đạt **53/53** sau isolated reruns; full four-width surface audit đạt **113/113** qua grouped run và focused regression reruns. Đây là cross-cutting automated smoke; keyboard-only, screen-reader, 200% native zoom và visual review độc lập vẫn bắt buộc.

> **RETEST REQUIRED — 2026-09-24 button states and right window edge:** POS shared theme now renders enabled secondary actions on a terracotta-tinted surface with an explicit border; compact disabled buttons use a muted surface on all screens (previously only inside `.ui-form-surface`). App design contracts 17/17 passed; no current real WebView or manual visual-state run. Recheck secondary/disabled pairs on login, open shift, sales/checkout and settings at narrow and desktop widths, including focus/hover/disabled behavior. At Windows Scale 100%, customer screenshot shows an approximately 9px strip beyond the WebView/title bar at the far right. Real Windows MAUI WebView diagnostic (2026-09-24, `POS_RUN_WEBVIEW_E2E=1`, native group 6/6) found the NUnit runner is DPI-unaware: earlier 7/8px and `#FFFFFF` samples were **DPI-virtualized coordinates/unrelated pixels, not physical border measurements**. Repeated with per-monitor DPI-aware native calls on the only test monitor (1920px, DPI 144/150%): window outer x=240..1890, client x=251..1879, DWM visible frame x=249..1881. Thus 11 physical px per side comprise 9px invisible resize region plus 2px visible border; physical client x=1877..1878 is `#FAF5EE`, visible border x=1879..1880 is `#4D4D4D` at y=330, and x=1881+ samples the dark desktop. `WS_THICKFRAME`/`WS_CAPTION` are present; right frame hits HTRIGHT=11, inner client HTCLIENT=1, corner HTBOTTOMRIGHT=17. Maximizing moves native side frame off screen. This identifies the source, not the exact 100% color/width on the user's display; only a 150% monitor is available on the test host. The border has not been removed. Retest US34-01/02 with native border resize and screenshots at 100% plus maximize/restore. No config/schema/permissions/data/backup changes; rebuilt app required for the button style. Owner: Product QA; app/schema: current development/1; evidence: screenshot + contract 17/17 + focused native diagnostic 1/1, manual NOT RUN.

> **RETEST REQUIRED — refreshed 2026-09-20:** app thay native Windows caption bằng `BlazorHybrid.TitleBarKit` (git submodule). Người dùng đã xác nhận minimize/close hoạt động trên desktop; automation xác minh native press-hold drag thực sự đổi tọa độ cửa sổ, double-click maximize, system menu bằng right-click/Escape, `HTBOTTOMRIGHT` resize target, native resize, maximize/restore/minimize và cold-process restart. Vẫn phải kiểm tra resize bằng chuột thật, keyboard focus toàn app, high contrast thật, 100%/150%/200% DPI và screen reader trên máy Windows.

> **RETEST REQUIRED — 2026-09-11:** focus indicator của `Input`/`Textarea` đã được chuẩn hóa toàn app; user/role editor chuyển lỗi xác định được về đúng field. Test lại focus bằng bàn phím và trạng thái invalid trên các dialog có input/textarea, đặc biệt `/users`.

> **RETEST REQUIRED — 2026-09-11:** dialog (mặc định `Dismissable=false`) **không còn đóng khi bấm ra ngoài hoặc Esc** — chỉ đóng bằng nút Hủy/✕; điều này áp dụng toàn app mọi dialog chưa chỉ định explicit. Test lại các dialog modal quen thuộc (user/role editor, menu/product editor, chi tiết đơn, cấu hình) theo đúng cách đóng mới.

> **RETEST REQUIRED — 2026-09-11:** scrollbar toàn app đã ẩn nút mũi tên trên/dưới (`::-webkit-scrollbar-button`); khu vực "Hình ảnh món" trong product editor đã `ShowFileIcon="false"` (chỉ giữ thumbnail preview + nút Chọn/Thay đổi). Test scroll trên list/page/dialog và product editor.
>
> **RETEST REQUIRED — 2026-09-11:** `/settings` không còn chứa quản lý bàn/bếp hoặc khách hàng. Navigation mới đưa quản lý bàn/bếp tới `/tables` và khách hàng tới `/customers`, chỉ hiển thị theo `DiningManage`/`KitchenManage`/`CustomersManage`; kiểm tra desktop, mobile, direct route và active state.

> **2026-09-25 — RETEST REQUIRED, signed subscription navigation:** Sidebar desktop và Sheet mobile ẩn route thiếu module đã ký; cùng bảng module chặn direct URL, cập nhật ngay khi import licence, sau restart và đổi trang. Recovery `/support`, `/settings`, `/data-protection` vẫn hiện theo permission/toggle. Core phân tầng 38/38, App a11y/design 34/34, Windows MAUI WebView nhập licence Mini→Lite→Standard→Pro 1/1 (`subscription-navigation-final.trx`) gồm mobile 390px và restart. Một lọc WebView regression cũ timeout 200s **không có TRX, không phải PASS**. Test lại US34-01…06 trên máy thật gồm role, keyboard, 320/390/desktop, gói hết hạn, toggle disabled và nav sau import/restart; lịch sử PASS 03–06 không xác nhận build này. Owner Product QA; development/schema 1, không đổi cấu hình, schema hoặc secret, desktop rebuild/restart; backup trước nâng cấp.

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
| US34-01 | Happy path | Mở `/settings và toàn bộ navigation`; tạo/chuẩn bị viewport desktop/narrow, keyboard only, screen reader smoke; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công; route permission/nav nhất quán; setting persisted; no native forbidden controls; WCAG smoke không lỗi blocker. | RETEST REQUIRED | 2026-09-23: `us34-navigation-expanded.trx` **16/16** real WebView including native pointer-border horizontal resize, keyboard focus/forced-colors emulation and cold restart. Full keyboard-only traversal, real 100/150/200% Windows scaling, OS contrast theme and NVDA announcement/order still require human review; emulation is not a real screen reader. |
| US34-02 | Invalid/boundary | Chạy validation trong settings/dialogs và responsive widths 320/390/1024/1440. | Mỗi lỗi bị chặn bằng thông báo field-local/alert rõ ràng; không overflow; không ghi một phần. | RETEST REQUIRED | 2026-09-23: `us34-navigation-expanded.trx` **16/16**, including 390/1440 forced-colors emulation, focus/overflow/24px targets and Win32 pointer drag of the actual HTBOTTOMRIGHT border that increased native width (initial 1100×700 window at OS minimum height). Vertical border drag, genuine DPI scale/OS contrast theme and visual/AT sign-off remain manual. |
| US34-03 | Disabled/unavailable | Tắt module tùy chọn, restart, kiểm link/direct route và sales baseline. | Module ẩn/fail closed, setting persisted; phần bán hàng không liên quan vẫn hoạt động. | RETEST REQUIRED | 2026-09-15: repeated feature-toggle save survives restart, disabled data protection fails closed and sales remains available; focused optional-module tests passed. |
| US34-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `/settings và toàn bộ navigation`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | RETEST REQUIRED | 2026-09-13: focused WebView permission run passed for `/settings` direct route/navigation as part of `WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied`; cashier link hidden and direct URL denied. |
| US34-05 | Restart/offline | Lưu settings/toggle, đóng app hoàn toàn, mở lại cùng profile; kiểm state và route. | Settings local phục hồi; navigation/direct route phản ánh state persisted. | RETEST REQUIRED | 2026-09-22: `next-wave-m1-navigation-final-20260922.trx` passed 15/15 after TitleBarKit local `58cb6dd` (based on upstream `448a0f2`, including teardown fix `3ea4e1b` and host-font inheritance); renderer/process teardown no longer leaves the restarted app at `Loading...`, the custom title bar reattaches, accessible Razor window controls remain enabled, and native `WS_CAPTION` is retained intentionally for Windows non-client gestures while the MAUI title row stays hidden. |
| US34-06 | Failure/retry/recovery | Lưu feature toggle lặp lại, restart, kiểm route bị tắt và sales baseline. | Save idempotent, fail closed, không vô hiệu hóa sales hoặc tạo mutation trùng. | RETEST REQUIRED | 2026-09-15: `Feature_toggle_repeated_save_survives_restart_and_fails_closed_without_disabling_sales` passed after reacquiring post-restart locators. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/settings và toàn bộ navigation`.
- **Dữ liệu synthetic tối thiểu:** viewport desktop/narrow, keyboard only, screen reader smoke. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** kiểm sidebar/nav, shared page header, settings save/restart, keyboard tab/focus, aria labels. Trên title bar: kéo bằng vùng icon/title, double-click để maximize/restore, thử từng nút minimize/maximize/restore/close và right-click mở system menu; interactive action không được vô tình kéo cửa sổ. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Với native shell, resize đến kích thước nhỏ, đổi Windows scale 100%/150%/200%, bật high contrast và kiểm title/icon/ba nút không chồng, cắt hoặc mất focus ring. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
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
- Inventory desktop passed in `TestResults/us34-kitchen-inventory-regression-fixed-20260915.trx`, mobile passed 2/2 in `TestResults/us34-inventory-mobile-fixed-20260915.trx`, and the remaining 1440 contrast regression passed in `TestResults/us34-inventory-toast-contrast-fixed2-20260915.trx`.
- Success/error toast colors now use quiet semantic AA surfaces without elevation. The toast case passed 1/1 and full `WebViewNavigationTests` passed **8/8** in `navigation-toast-current-20260920.trx`, verifying top placement away from the Windows taskbar, semantic success styling, visible icon/close control, polite success announcements and assertive error announcements. Manual keyboard-only traversal, screen-reader announcement/order, 200% native zoom and independent visual sign-off are still required.
- 2026-09-19 navigation refresh: full `WebViewNavigationTests` passed **6/6** (`TestResults/navigation-complete-20260919.trx`), including an unknown route that retains the authenticated shell and browser Back returning to the prior Orders route.
- 2026-09-20 expanded navigation/interaction run passed **14/14** (`TestResults/us34-navigation-interaction-authoritative-20260920.trx`). New coverage verifies native minimize/restore and cold restart, keyboard activation with a visible forced-colors focus indicator at 390/1440, no horizontal settings overflow, 24px primary targets, non-dismissable dialog Esc/backdrop behavior, focus trapping and trigger-focus restoration. A first run exposed the missing forced-colors focus ring; `compact.css` now uses a system-color outline and the final focused addition passed **4/4** (`us34-expanded-final-20260920.trx`).
- 2026-09-23 current navigation/native regression **16/16**, 0 failed/skipped (`tests/Pos.E2E.Tests/TestResults/us34-navigation-expanded.trx`), adds Win32 pointer-down/drag/up on the actual native resize corner and verifies window width grows and `/settings` remains responsive without horizontal overflow. On this 1280×800 test display the window is at its 700px minimum height, so vertical border enlargement is not asserted. OS display scaling/high contrast and NVDA are not set by Playwright emulation and remain manual. Earlier development attempt asserted both dimensions and failed at minimum height; it is not passing evidence.
- 2026-09-20 native desktop title-bar run passed **4/4** (`TestResults/us34-native-desktop-final2-20260920.trx`), and the complete current `WebViewNavigationTests` suite passed **15/15** (`TestResults/us34-navigation-native-complete-20260920.trx`). It uses Win32 pointer input to press-hold-drag the custom title region and verifies the window coordinates move while the WebView remains responsive; drives the double-click contract and verifies native maximized state; opens the real `#32768` owner-process system menu by right-click and dismisses it with Escape; and verifies a real `HTBOTTOMRIGHT` hit target plus an enlarged native window rectangle. Earlier caption/drag-freeze evidence remains in `titlebar-drag-freeze-fixed-20260919.trx`; the user separately confirmed minimize/close. Physical mouse-border resize, full keyboard traversal, real DPI/high contrast and screen-reader behavior remain manual, so US34-01/02 remain `RETEST REQUIRED`.

## Công cụ và cách retest US34-01/02 trên Windows thật

1. **DPI thật (không phải CSS viewport/zoom):** trên máy/profile UAT sạch, Windows **Settings → System → Display → Scale** lần lượt 100%, 150%, 200% (sign out/in nếu Windows yêu cầu). Mở app sau mỗi lần đổi; dùng chuột kéo cạnh trái/phải/dưới và góc cửa sổ từ kích thước tối thiểu đến lớn, maximize/restore; kiểm `/settings`, `/users` dialog và trang menu ở desktop/narrow: không che nút, cắt chữ, tràn ngang hay mất focus ring. Chụp ảnh đã che dữ liệu cùng ảnh trang Scale/độ phân giải; khôi phục scale ban đầu khi xong.
2. **Contrast themes thật:** Windows **Settings → Accessibility → Contrast themes → Apply** (chọn một theme sáng và một theme tối nếu có); thử Tab/Shift+Tab/Enter/Space/Esc ở sidebar, title bar, picker và dialog có lỗi field-local. Kiểm focus, label, nút disable và alert đọc được; trả về **None** sau khi thử. Playwright `ForcedColors.Active` chỉ là mô phỏng CSS, không xác nhận theme hệ điều hành.
3. **Screen reader:** cài **NVDA** từ `https://www.nvaccess.org/download/` trên profile UAT; dùng Chrome/Edge WebView2 app, bật NVDA rồi Tab/Shift+Tab qua sidebar, `/settings`, picker, dialog; `NVDA+F7` liệt kê links/headings (nếu hoạt động trong WebView), `NVDA+Tab` đọc focus, `NVDA+↓` đọc tiếp. Đảm bảo tên/role/state của nút cửa sổ, label/error, thông báo thành công/lỗi và thứ tự focus được đọc đúng; không kẹt focus, không cần chuột. Dùng **Accessibility Insights for Windows** (`https://accessibilityinsights.io/downloads/`) để inspect UI Automation tree/Live Inspect nếu NVDA không đọc; lỗi UIA cần ghi rõ OS/WebView2/NVDA version, không đổi case thành PASS vì axe không báo lỗi.
4. Ghi app commit/schema, Windows version, độ phân giải, scale và theme, phiên bản NVDA/WebView2, người thử độc lập, ảnh/log đã che dữ liệu và từng kết quả vào bảng evidence phía dưới. Không coi `PASS` automation là chứng nhận WCAG hoặc dấu xác nhận thủ công.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Static/component accessibility tests không thay thế screen-reader/manual keyboard pass. Physical printer/drawer certification vẫn thuộc US-21.
