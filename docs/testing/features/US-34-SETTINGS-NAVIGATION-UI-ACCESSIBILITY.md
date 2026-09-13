# US-34 — Settings, navigation, UI contract và accessibility

**Capability:** US-34 — Cross-cutting app shell/settings/design/accessibility · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Bổ sung từ các design-system, navigation, accessibility và settings tests. Đây là cross-cutting smoke cho mọi release/manual regression.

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
| US34-01 | Happy path | Mở `/settings và toàn bộ navigation`; tạo/chuẩn bị viewport desktop/narrow, keyboard only, screen reader smoke; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công, audit/ledger liên quan có actor và lý do nếu màn hình yêu cầu; route permission/nav nhất quán; setting persisted; no native forbidden controls; WCAG smoke không lỗi blocker. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | RETEST REQUIRED | Navigation và page split mới cần xác nhận. |
| US34-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | RETEST REQUIRED | ____ |
| US34-03 | Disabled/unavailable | Tắt module/toggle/provider sandbox hoặc mô phỏng unavailable được mô tả trong guide; với feature local luôn bật thì ghi không áp dụng và kiểm route/action fail-closed. | UI thể hiện unavailable rõ ràng, không báo thành công giả, không mutation/audit giả; phần bán hàng/local không liên quan vẫn hoạt động nếu có quyền. | NOT RUN | ____ |
| US34-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `/settings và toàn bộ navigation`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | PASS (AUTOMATED) | 2026-09-13: focused WebView permission run passed for `/settings` direct route/navigation as part of `WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied`; cashier link hidden and direct URL denied. |
| US34-05 | Restart/offline | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | NOT RUN | ____ |
| US34-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; nếu có bản ghi paid/published/posted thì thử sửa cùng version/revision. | Recovery rõ ràng; kết quả đúng một lần; bản ghi bất biến không bị sửa ngầm; không double cash/order/stock/point/invoice/ticket/export. | RETEST REQUIRED | ____ |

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

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Static/component accessibility tests không thay thế screen-reader/manual keyboard pass. Physical printer/drawer certification vẫn thuộc US-21.
