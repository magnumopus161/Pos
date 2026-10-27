# US-32 — Quản lý món, danh mục, VAT, option và combo

> **2026-10-27 — VAT policy RETEST REQUIRED (Development/schema 1; Product QA):** Settings now saves one VAT policy (rate 0–100%, ≤2 decimals, vi-VN comma or `.`; mode *Chưa gồm VAT* default or *Đã gồm VAT*; revision +1 per save) atomically. Retest: US32-VAT-A exclusive 25.000 ₫ @10% ⇒ 27.500 ₫; US32-VAT-B inclusive ⇒ 25.000 ₫ with VAT 2.273 ₫ and label "Đã gồm VAT 10%" on cart, checkout, receipt, order detail; US32-VAT-C rate 0% in both modes hides the VAT row on cart/checkout/receipt/order detail but reports still hold tax = 0; US32-VAT-D invalid entries (`10,555`, `10.5.5`, `abc`, `101`, `-1`, empty) show the field-local error and save nothing; US32-VAT-E changing the mode needs the confirmation alert, Hủy keeps the old mode; US32-VAT-F restart keeps the policy; US32-VAT-G an open bill, recovered cart and sold order keep their captured policy after the owner changes it; US32-VAT-H LAN Client draft after a policy change shows "Chính sách VAT trên máy chủ vừa thay đổi" and re-quotes; US32-VAT-I split keeps the policy and merge of different modes is refused; waiter edits keep the bill's policy. Existing manual PASS rows are historical. Automated: Core VatPolicyTests/LanDraftVatServiceModeTests, App suite, native WebVatPolicy E2E (see feature matrix). No physical/Android/UAT. Config: no new env/secret; additive schema, see `docs/deployment/CONFIGURATION.md`.

> **2026-09-25 E2E rerun:** Option 18/18, Combo 9/9 (`us-retest-27-28-32-20260925.trx`), MilkTea 10/10 (`us-retest-01-02-04-06-07-20260925.trx`); [chi tiết](RETEST-E2E-20260925.md). Bản cài màn hẹp/phân trang/menu và manual US32 RETEST REQUIRED.

**Capability:** US-32 — Menu/catalog administration · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-09-19 (manual US32-01/02/03 from 2026-09-11; focused automation refreshed 2026-09-19)

> **2026-09-25 — US32-01 RETEST REQUIRED:** `/menu-management` bỏ mũi tên thừa đứng ngoài nút **Trước** trong phân trang; không đổi số trang hay truy vấn. Kiểm tra danh sách nhiều trang tại desktop và màn hẹp: trang đầu/về trước bị khóa, sang trang 2 rồi quay lại, đổi bộ lọc reset về trang 1, chỉ còn một mũi tên trong mỗi nút. Kiểm tra bàn phím/đọc màn hình không còn biểu tượng rời. App contract phân trang 1/1 và WebView filter-reset 1/1 (2026-09-25, `POS_RUN_WEBVIEW_E2E=1`); manual trên bản cài, nhiều trang và màn hẹp chưa được xác nhận. Owner Product QA, app dev/schema 1; không đổi config/schema/secret/backup; rebuild/restart desktop sau backup. Deployment/rollback: dùng quy trình cập nhật desktop hiện hành, không thay đổi installer hoặc dữ liệu. Support: nếu vẫn thấy biểu tượng thừa, kiểm tra bản desktop đang chạy và gửi ảnh đã che thông tin. Feature matrix: chỉ chỉnh hình thức quản lý món.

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

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US32-01 | Happy path | Mở `/menu, /, /history`; tạo/chuẩn bị món UAT-32, option size/topping, combo UAT-32, VAT taxable/non-taxable; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công, audit/ledger liên quan có actor và lý do nếu màn hình yêu cầu; cart/receipt có option/combo/VAT breakdown; archived item không bán mới nhưng history giữ snapshot. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | RETEST REQUIRED | Manual 2026-09-11 (historical). Automated 2026-09-19: category rename, archive/restore, image/restart. 2026-09-25 pagination visual changed: retest installed desktop/narrow/keyboard, page transition/filter reset; prior PASS is not current evidence. |
| US32-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | PASS | Manual 2026-09-11. Automated bổ sung 2026-09-19: tên món trống, giá âm và file không phải ảnh bị chặn field-local; xóa category archived đang chứa món bị chặn và confirmation giữ mở. |
| US32-03 | Disabled/unavailable | Tắt module/toggle/provider sandbox hoặc mô phỏng unavailable được mô tả trong guide; với feature local luôn bật thì ghi không áp dụng và kiểm route/action fail-closed. | UI thể hiện unavailable rõ ràng, không báo thành công giả, không mutation/audit giả; phần bán hàng/local không liên quan vẫn hoạt động nếu có quyền. | PASS | Manual 2026-09-11: người yêu cầu xác nhận “US32-03 ok” sau bản sửa nút Xóa và đóng dialog. |
| US32-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `/menu, /, /history`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | PASS (AUTOMATED) | 2026-09-11: `Cashier_has_no_privileged_navigation_and_direct_route_is_denied` passed trong focused WebView run 11/11. |
| US32-05 | Restart/offline | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | PASS (AUTOMATED) | 2026-09-11: `Assignment_persists_and_required_selection_and_surcharge_affect_cart` cả 2 variants; SQLite catalog tests 22/22. |
| US32-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; nếu có bản ghi paid/published/posted thì thử sửa cùng version/revision. | Recovery rõ ràng; kết quả đúng một lần; bản ghi bất biến không bị sửa ngầm; không double cash/order/stock/point/invoice/ticket/export. | PASS (AUTOMATED) | 2026-09-11: E2E `Cancel_conflict_and_retry_do_not_duplicate_and_new_group_is_immediately_assignable` passed; filter reset đã có WebView interaction coverage. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/menu, /, /history`.
- **Dữ liệu synthetic tối thiểu:** món UAT-32, option size/topping, combo UAT-32, VAT taxable/non-taxable. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** tạo category/product/option/combo/VAT, bán từng loại, archive/restore. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** cart/receipt có option/combo/VAT breakdown; archived item không bán mới nhưng history giữ snapshot. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu sales grid, cart configurator, checkout totals, receipt, kitchen/cup label snapshots, reports và history. Edit catalog không được thay đổi paid-order snapshot.

## Dọn dẹp

Sau khi xác nhận kỹ, Xóa vĩnh viễn mục đã lưu trữ (không chạm order snapshot); nếu còn nghi ngờ, Archive các mục synthetic thay vì xóa. Xóa file ảnh/export tạm nếu không cần evidence.

## Automated test mapping

- Core: `SqliteProductStoreTests`, `CatalogCategoryTests` (gồm duplicate active/archived và bulk add/remove), `ConfigurableCartTests`, `VatSettingsTests`, `MoneyTests`.
- App: `MenuManagementTests` (gồm duplicate category/product/combo và combo field-local errors), `OrderScreenConfiguratorTests`, `DesignSystemContractTests`.
- WebView: `WebViewSalesTests.Catalog_create_edit_search_and_archive_product`, `WebViewOptionTests` (gồm category rename/archive/in-use delete/restore, product image/availability/restart, invalid image/name/price, option group/value edit/reorder/inactive/minimum/maximum, duplicate field errors, retry, bulk add/remove và archive/restore/delete), `WebViewComboTests` (gồm category eligibility, edit/disable/archive/restore/delete/restart), `WebViewMilkTeaTests` và `WebViewDesignTests.Menu_editor_errors_are_attached_to_and_highlight_the_specific_fields`.
- Evidence 2026-09-19: `catalog-lifecycle-final-20260919.trx` **2/2 passed**; `option-lifecycle-final-20260919.trx` **1/1 passed**; final combo lifecycle `combo-lifecycle-final-20260919.trx` **1/1 passed**, including slot reorder and inactive eligible-product exclusion. Combined option/combo run reached **25/27 passed**, with two WebView2 process-start crashes (`-1073741189`) rather than assertion failures; both affected restart cases immediately passed **2/2** in `catalog-restart-retry-20260919.trx`. The older category route-readiness race was corrected with explicit destination waits.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Menu/catalog guide này chỉ kiểm thử cấu hình món. Inventory depletion/cost margin thuộc US-08→US-11; promotion/pricing override thuộc US-24/US-27.