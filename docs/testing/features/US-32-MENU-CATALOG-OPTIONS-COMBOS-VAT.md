# US-32 — Quản lý món, danh mục, VAT, option và combo

**Capability:** US-32 — Menu/catalog administration · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Bổ sung vì menu management, product options và combo đã có nhiều automated tests nhưng trước đây chỉ nằm rải trong roadmap US-01→US-30.
>
> **RETEST REQUIRED — 2026-09-11:** tìm món/danh mục dùng debounce thực sự và tự cập nhật không cần Enter. Test lại tìm khớp, không khớp, xóa/reset filter và combobox search.
>
> **RETEST REQUIRED — 2026-09-11:** mục đã Lưu trữ (danh mục/nhóm tùy chọn/combo/món) giờ hiển thị trong danh sách với nút **Khôi phục** và **Xóa** (Xóa cần xác nhận, chỉ áp dụng cho mục đã lưu trữ); lưu trữ nhóm tùy chọn sẽ gỡ nhóm khỏi mọi món đang gán và nhóm đã lưu không còn trong danh sách thêm vào món. Test lại US32-01/US32-03/US32-06.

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
| US32-01 | Happy path | Tạo category; tạo product với ảnh/VAT/category; tạo option single/multiple với giá cộng/trừ; assign vào product; tạo combo nhiều slot; bán thử món/combo. | Product/category/option/combo lưu và hiển thị ở sales; option required/min/max hoạt động; combo component/options/price/VAT đúng; snapshot giữ giá/tên cũ sau edit. | RETEST REQUIRED | ____ |
| US32-02 | Invalid/boundary | Giá âm/decimal/text/overflow; VAT ngoài 0–100; duplicate/blank category/product/option value; min/max option không hợp lệ; combo thiếu slot/component; ảnh sai loại/quá lớn nếu có limit. | Field-local errors trong dialog; không ghi một phần; combobox state không mất lựa chọn; file input dùng library component. | RETEST REQUIRED | ____ |
| US32-03 | Disabled/unavailable | Archive category/product/option/combo; mark unavailable; **Khôi phục** và **Xóa** mục đã lưu trữ (xóa cần xác nhận). | Món archived/unavailable không bán mới nhưng history vẫn đọc được; mục đã lưu trữ hiển thị trong danh sách với trạng thái “Đã lưu trữ”; nhóm tùy chọn đã lưu được gỡ khỏi các món đang gán và không xuất hiện trong danh sách gán cho món; xóa vĩnh viễn mục đã lưu trữ khi xác nhận. | RETEST REQUIRED | ____ |
| US32-04 | Permission denial | Cashier/minimal mở `/menu-management` hoặc direct action. | Route/action bị chặn; không mutate catalog. | NOT RUN | ____ |
| US32-05 | Restart/offline | Tạo/edit/archive rồi restart app; bán offline. | Catalog SQLite bền vững; app bán được không cần cloud; seed menu không nhân đôi. | NOT RUN | ____ |
| US32-06 | Failure/retry/recovery | Cancel dialog, reset filter, double save, conflict stale category/product, assign option group vừa tạo. | Cancel không tạo record; filter reset phục hồi; newly-created option group assignable ngay; retry không duplicate. | RETEST REQUIRED | ____ |

## Ảnh hưởng liên quan

Đối chiếu sales grid, cart configurator, checkout totals, receipt, kitchen/cup label snapshots, reports và history. Edit catalog không được thay đổi paid-order snapshot.

## Dọn dẹp

Sau khi xác nhận kỹ, Xóa vĩnh viễn mục đã lưu trữ (không chạm order snapshot); nếu còn nghi ngờ, Archive các mục synthetic thay vì xóa. Xóa file ảnh/export tạm nếu không cần evidence.

## Automated test mapping

- Core: `SqliteProductStoreTests`, `CatalogCategoryTests`, `ConfigurableCartTests`, `VatSettingsTests`, `MoneyTests`.
- App: `MenuManagementTests`, `OrderScreenConfiguratorTests`, `DesignSystemContractTests`.
- WebView: `WebViewSalesTests.Catalog_create_edit_search_and_archive_product`, `WebViewOptionTests` (gồm `Archived_option_group_restores_deletes_and_stays_out_of_product_assignment`, `Archived_product_restores_and_deletes_with_confirmation`), `WebViewComboTests`, `WebViewMilkTeaTests`, `WebViewDesignTests.Menu_editor_errors_are_attached_to_and_highlight_the_specific_fields`.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Menu/catalog guide này chỉ kiểm thử cấu hình món. Inventory depletion/cost margin thuộc US-08→US-11; promotion/pricing override thuộc US-24/US-27.