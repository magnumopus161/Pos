# US-32 — Quản lý món, danh mục, VAT, option và combo

**Capability:** US-32 — Menu/catalog administration · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-09-11 (manual US32-01/02/03; focused automation US32-04/05/06)

> Bổ sung vì menu management, product options và combo đã có nhiều automated tests nhưng trước đây chỉ nằm rải trong roadmap US-01→US-30.
>
> **RETEST REQUIRED — 2026-09-11:** tìm món/danh mục dùng debounce thực sự và tự cập nhật không cần Enter. Test lại tìm khớp, không khớp, xóa/reset filter và combobox search.
>
> **RETEST REQUIRED — 2026-09-11:** mục đã Lưu trữ (danh mục/nhóm tùy chọn/combo/món) hiển thị với nút **Khôi phục** và **Xóa**. Đã sửa thiếu nút **Xóa** ở danh mục và sửa cả bốn dialog xác nhận xóa (danh mục/nhóm tùy chọn/combo/món) để tự đóng sau khi xóa thành công; khi xóa thất bại dialog vẫn phải mở để người dùng đọc lỗi/retry. Lưu trữ nhóm tùy chọn sẽ gỡ nhóm khỏi mọi món đang gán và nhóm đã lưu không còn trong danh sách thêm vào món.
>
> **FIX IMPLEMENTED — 2026-09-11:** tên danh mục, món, nhóm tùy chọn và combo không được trùng với cả mục đang dùng lẫn mục đã lưu trữ; lỗi combo được gắn trực tiếp dưới field tên/giá/thứ tự/slot/số lượng/phụ thu/thành phần. US32-02 vẫn là **RETEST REQUIRED** đến khi tester xác nhận UI.
>
> **RETEST REQUIRED — 2026-09-11:** đã sửa số đếm combobox trong dialog **Áp tùy chọn hàng loạt** và bổ sung giá trị mặc định cho nhóm tùy chọn. Admin có thể không đặt default; nhóm chọn một tối đa một default, nhóm chọn nhiều có thể có nhiều default trong giới hạn tối đa. Khi mở cấu hình bán món/combo, default được chọn sẵn và người bán vẫn có thể thay đổi theo quy tắc nhóm.
>
> Dialog hàng loạt thêm/gỡ nhiều nhóm cho nhiều món, bỏ qua assignment đã có và hỗ trợ chọn nhanh theo danh mục. Khi thêm, **từng nhóm đã chọn** có Switch riêng để đặt **Tùy chọn** hoặc **Bắt buộc** (mặc định Tùy chọn); assignment đã tồn tại được giữ nguyên.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US32-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử `/menu-management`, catalog seed, category CRUD/archive, product CRUD/archive/availability, VAT 0–100%, ảnh món, option group/value, product-option assignment, combo slots/components và immutable snapshots khi bán. Ngoài phạm vi: supplier costing và stock deduction, xem US-08→US-11.

## Điều kiện tiên quyết

- Đăng nhập account có `Catalog.Manage`/admin theo [TEST-ACCOUNTS.md](../TEST-ACCOUNTS.md).
- Đã mở ca nếu cần kiểm tra món xuất hiện ở sales screen.
- Chuẩn bị ảnh synthetic nhỏ, tên món tiếng Việt dài, category `UAT Menu`, option groups `Size`, `Đường`, `Topping`.

## Dữ liệu kiểm thử

Dùng product `UAT Trà sữa`, combo `UAT Combo`, VAT 0%, 8%, 10%, 100%, giá integer VND. File upload dùng ảnh/test file không chứa PII.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước ngắn gọn | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US32-01 | Happy path | Tạo category; tạo product với ảnh/VAT/category; tạo option single/multiple với giá cộng/trừ và default tùy chọn; assign vào product; tạo combo nhiều slot; bán thử món/combo. | Product/category/option/combo lưu và hiển thị ở sales; default được chọn sẵn nhưng có thể đổi; option required/min/max hoạt động; combo component/options/price/VAT đúng; snapshot giữ giá/tên cũ sau edit. | PASS | Manual 2026-09-11: người yêu cầu xác nhận “US32-01 ok” sau thay đổi default và combobox hàng loạt. |
| US32-02 | Invalid/boundary | Giá âm/decimal/text/overflow; VAT ngoài 0–100; duplicate/blank category/product/option value; min/max option không hợp lệ; combo thiếu slot/component; ảnh sai loại/quá lớn nếu có limit. | Field-local errors trong dialog; không ghi một phần; combobox state không mất lựa chọn; file input dùng library component. | PASS | Manual 2026-09-11: người yêu cầu xác nhận “US32-02 ok”. |
| US32-03 | Disabled/unavailable | Archive category/product/option/combo; mark unavailable; **Khôi phục** và **Xóa** mục đã lưu trữ (xóa cần xác nhận). | Món archived/unavailable không bán mới nhưng history vẫn đọc được; mục đã lưu trữ hiển thị trong danh sách với trạng thái “Đã lưu trữ”; nhóm tùy chọn đã lưu được gỡ khỏi các món đang gán và không xuất hiện trong danh sách gán cho món; xóa thành công tự đóng dialog, xóa thất bại giữ dialog mở; xóa vĩnh viễn mục đã lưu trữ khi xác nhận. | PASS | Manual 2026-09-11: người yêu cầu xác nhận “US32-03 ok” sau bản sửa nút Xóa và đóng dialog. |
| US32-04 | Permission denial | Cashier/minimal mở `/menu-management` hoặc direct action. | Route/action bị chặn; không mutate catalog. | PASS (AUTOMATED) | 2026-09-11: `Cashier_has_no_privileged_navigation_and_direct_route_is_denied` passed trong focused WebView run 11/11. |
| US32-05 | Restart/offline | Tạo/edit/archive rồi restart app; bán offline. | Catalog SQLite bền vững; app bán được không cần cloud; seed menu không nhân đôi. | PASS (AUTOMATED) | 2026-09-11: `Assignment_persists_and_required_selection_and_surcharge_affect_cart` cả 2 variants; SQLite catalog tests 22/22. |
| US32-06 | Failure/retry/recovery | Cancel dialog, reset filter, double save, conflict stale category/product, assign option group vừa tạo. | Cancel không tạo record; filter reset phục hồi; newly-created option group assignable ngay; retry không duplicate. | PASS (AUTOMATED) | 2026-09-11: E2E `Cancel_conflict_and_retry_do_not_duplicate_and_new_group_is_immediately_assignable` passed; filter reset đã có WebView interaction coverage. |

## Ảnh hưởng liên quan

Đối chiếu sales grid, cart configurator, checkout totals, receipt, kitchen/cup label snapshots, reports và history. Edit catalog không được thay đổi paid-order snapshot.

## Dọn dẹp

Sau khi xác nhận kỹ, Xóa vĩnh viễn mục đã lưu trữ (không chạm order snapshot); nếu còn nghi ngờ, Archive các mục synthetic thay vì xóa. Xóa file ảnh/export tạm nếu không cần evidence.

## Automated test mapping

- Core: `SqliteProductStoreTests`, `CatalogCategoryTests` (gồm duplicate active/archived và bulk add/remove), `ConfigurableCartTests`, `VatSettingsTests`, `MoneyTests`.
- App: `MenuManagementTests` (gồm duplicate category/product/combo và combo field-local errors), `OrderScreenConfiguratorTests`, `DesignSystemContractTests`.
- WebView: `WebViewSalesTests.Catalog_create_edit_search_and_archive_product`, `WebViewOptionTests` (gồm `Duplicate_category_and_invalid_combo_errors_are_field_local`, `Cancel_conflict_and_retry_do_not_duplicate_and_new_group_is_immediately_assignable`, bulk add/remove, archive/restore/delete), `WebViewComboTests`, `WebViewMilkTeaTests`, `WebViewDesignTests.Menu_editor_errors_are_attached_to_and_highlight_the_specific_fields`.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Menu/catalog guide này chỉ kiểm thử cấu hình món. Inventory depletion/cost margin thuộc US-08→US-11; promotion/pricing override thuộc US-24/US-27.