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

| ID | Nhóm | Các bước ngắn gọn | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US34-01 | Happy path | Duyệt toàn bộ nav desktop/mobile; vào `/settings`, `/tables`, `/customers`; chỉnh VAT, payment methods, receipt config, shift templates; mở các dialog chuẩn. | Header/shell nhất quán; Settings không còn card bàn/bếp/khách hàng; route mới có active state đúng; controls dùng Shadcn/shared components; settings persist; mobile sheet đóng đúng. | RETEST REQUIRED | Navigation và page split mới cần xác nhận. |
| US34-02 | Invalid/boundary | VAT ngoài range; tắt hết payment methods; time overlap shift; invalid printer host/port; form labels/errors. | Validation field-local, không ghi setting sai; không dùng native date/select/file khi library có equivalent. | RETEST REQUIRED | ____ |
| US34-03 | Disabled/unavailable | Printer/drawer/network unavailable; reduced motion; missing optional provider. | Trạng thái unavailable rõ, retry được, không báo success giả; local POS core vẫn hoạt động. | NOT RUN | ____ |
| US34-04 | Permission denial | Cashier mở settings/support/hardware/menu routes bằng nav/direct URL. | Nav/action ẩn hoặc access denied; diagnostics/export không chạy trước authorization. | NOT RUN | ____ |
| US34-05 | Restart/offline | Lưu settings rồi restart; chạy offline/cloud unavailable. | Settings bền vững; app shell không reload document; offline không phá local controls. | NOT RUN | ____ |
| US34-06 | Failure/retry/recovery | Cancel dialog bằng nút Hủy/✕, focus trap, browser back, route not found/error. | Bấm ngoài hoặc Esc không đóng dialog; chỉ nút Hủy/✕ đóng; focus trở về trigger, không keyboard trap; not found/error/access denied copy an toàn, không stack/secret/PII. | RETEST REQUIRED | ____ |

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