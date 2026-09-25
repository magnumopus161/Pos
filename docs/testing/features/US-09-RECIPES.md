# US-09 — Công thức và tự động trừ kho

**Capability:** US-09 — Công thức và tự động trừ kho · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Guide này cố ý ghi rõ **vào màn nào, bấm gì, nhập gì, xem kết quả ở đâu**. Automated PASS chỉ chứng minh phần ghi trong Evidence; chưa thay thế dry-run độc lập trên máy/profile/database sạch.

## Cách dùng checklist

1. Dùng database/profile UAT riêng, không dùng dữ liệu cửa hàng thật.
2. Chạy theo thứ tự từ `US09-01`; các case bán hàng dùng dữ liệu chuẩn đã tạo trước đó.
3. Trước mỗi case có trừ kho, ghi lại tồn hiện tại và số dòng ledger của 2 nguyên liệu UAT.
4. Nếu fail, dừng case, chụp evidence đã redaction, ghi issue; không sửa dữ liệu để làm case pass.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

- **Happy path:** tạo món/option/nguyên liệu, lưu công thức món và option, thanh toán đơn paid và trừ kho đúng công thức.
- **Invalid/boundary:** thiếu target/nguyên liệu, quantity rỗng/chữ/0/âm và nguyên liệu trùng trong cùng công thức.
- **Disabled/unavailable:** US-9 tắt thì thẻ công thức ẩn; US-9 không hoạt động độc lập nếu US-8 tắt.
- **Permission denial:** tài khoản thiếu quyền không mở/sửa được kho/công thức; tài khoản thiếu quyền bán không tạo movement bán.
- **Restart/offline:** công thức, tồn và ledger nằm trong SQLite local và vẫn đúng sau restart/không mạng.
- **Failure/retry/recovery:** double-click/retry thanh toán không được nhân đôi order paid hoặc movement bán.
- **M3 edge cases:** combo dùng công thức product/variant của từng component; nguyên liệu inactive chặn toàn bộ movement set; báo cáo phân biệt giá vốn `0` có chứng từ nhận hàng với tồn chưa có giá.

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md).
- Tài khoản quản trị có `SettingsManage` và `SalesAccess`; một tài khoản thiếu quyền để kiểm tra access denied.
- Mở ca nếu màn hình bán hàng yêu cầu.
- Trong **Cài đặt → Tính năng tùy chọn**: bật US-8 và US-9; để US-11 và tồn âm tắt trừ khi case yêu cầu. Khi US-8+US-9 bật, màn bán hàng vẫn phải kiểm tra tồn ngay ở **Thêm vào giỏ** theo công thức, không đợi đến thanh toán.
- Ghi baseline trước khi chạy: số nguyên liệu, số movement ledger, tồn hiện tại của nguyên liệu UAT, số đơn đã thanh toán.

## Luồng màn hình cần dùng

- **Cài đặt:** `/settings` → thẻ **Tính năng tùy chọn** → checkbox **Bật kho nguyên liệu (US-8)**, **Bật công thức trừ kho (US-9)**, **Bật cảnh báo hết món (US-11)**, **Chặn nhân viên bán món hết hàng**, **Cho quản lý duyệt bán vượt tồn** → nút **Lưu tính năng**.
- **Kho/công thức:** `/inventory` → thẻ **Nguyên liệu (US-8)** để tạo nguyên liệu; phần tạo phiếu kho để kiểm kê/nhập tồn; thẻ **Công thức món (US-9)** để tạo công thức; phần **Sổ biến động** để xem movement.
- **Menu:** `/menu-management` → tạo món `Cà phê sữa UAT-US09`, tạo nhóm tùy chọn `Size UAT-US09`, option `Lớn UAT-US09`, gán option group vào món.
- **Bán hàng:** `/` → chọn món, chọn option, bấm **Thêm vào giỏ**, chỉnh số lượng nếu cần, bấm **Hoàn tất** → màn **Thanh toán** → chọn tiền mặt đủ số tiền → **Xác nhận thanh toán**.
- **Đối chiếu sau bán:** quay lại `/inventory`; xem tồn trên card nguyên liệu và lọc **Sổ biến động** theo nguyên liệu/lý do/loại **Bán**. Nếu cần đối chiếu đơn, mở `/history`.

## Dữ liệu kiểm thử chuẩn

Dùng đúng tên để dễ tìm kiếm và dọn dẹp:

| Loại dữ liệu | Giá trị |
|---|---|
| Món chính | `Cà phê sữa UAT-US09` |
| Giá món | `50000` hoặc giá UAT bất kỳ nhưng phải ghi lại |
| Nhóm option | `Size UAT-US09` |
| Option | `Lớn UAT-US09` |
| Nguyên liệu 1 | `Sữa đặc UAT-US09` · đơn vị `ml` · tồn tối thiểu `100` |
| Nguyên liệu 2 | `Cà phê bột UAT-US09` · đơn vị `g` · tồn tối thiểu `50` |
| Tồn nền | Sữa đặc `1000 ml`; Cà phê bột `500 g` |
| Công thức món | Sữa đặc `30 ml`; Cà phê bột `15 g` |
| Công thức size lớn | Sữa đặc `40 ml`; Cà phê bột `15 g` — đây là **tổng công thức cuối cùng** của size L, không cộng thêm vào công thức mặc định |
| Đơn bán chuẩn | `2 × Cà phê sữa UAT-US09`, mỗi món chọn option `Lớn UAT-US09` |

### Công thức đối chiếu cho đơn chuẩn

- Size L dùng công thức riêng, không cộng công thức mặc định: Sữa đặc `40 × 2 = 80 ml`; tồn kỳ vọng `1000 - 80 = 920 ml`.
- Cà phê bột: `15 × 2 = 30 g`; tồn kỳ vọng `500 - 30 = 470 g`.
- Ledger phải có movement loại/lý do **Bán** cho từng nguyên liệu; không tạo movement khi chỉ tạo/sửa/xóa công thức.

## Kịch bản kiểm thử chi tiết

| ID | Mục đích | Các bước phải làm | Kết quả phải kiểm tra | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US09-01 | Phụ thuộc US-9 vào US-8 | 1) Vào `/settings`. 2) Tắt **Bật kho nguyên liệu (US-8)**. 3) Bật **Bật công thức trừ kho (US-9)** nếu UI cho bấm. 4) Bấm **Lưu tính năng**. 5) Mở lại `/settings` và mở `/inventory`. 6) Bật lại US-8+US-9 để chạy tiếp. | Hệ thống không để US-9 hoạt động độc lập: hoặc tự bật US-8 khi lưu US-9, hoặc tắt/normalize US-9 an toàn. `/inventory` chỉ mở khi US-8 bật. Ghi rõ thực tế là “auto bật US-8” hay “không cho bật US-9”. | PASS | Manual 2026-09-12: user confirmed “US09-01 ok”. |
| US09-02 | Tắt US-9 thì ẩn công thức | 1) Bật US-8, tắt US-9, lưu. 2) Vào `/inventory`. 3) Tìm chữ **Công thức món (US-9)** và các nút **Thêm nguyên liệu**, **Lưu công thức**. 4) Nếu đã có công thức cũ, bật lại US-9 và xem lại. | Khi US-9 tắt: thẻ công thức bị ẩn hoàn toàn, không còn nút thao tác công thức. Khi bật lại: dữ liệu công thức cũ xuất hiện lại, không bị xóa. | PASS (AUTOMATED) | 2026-09-12: `Inventory_optional_cards_follow_feature_toggles_and_dependencies` passed for hide-when-disabled behavior. |
| US09-03 | Tạo dữ liệu nền | 1) Vào `/menu-management`, tạo món `Cà phê sữa UAT-US09`. 2) Tạo option group `Size UAT-US09` với option `Lớn UAT-US09`, gán vào món. 3) Vào `/inventory`, tạo `Sữa đặc UAT-US09` và `Cà phê bột UAT-US09`. 4) Tạo phiếu **Kiểm kê** hoặc **Điều chỉnh** để tồn lần lượt là `1000 ml` và `500 g`. 5) Refresh `/inventory`. | Menu có đúng món và option. Kho có đúng 2 nguyên liệu, tồn hiển thị `1000 ml` và `500 g`. Sổ biến động có phiếu nền; refresh không đổi tồn và không nhân đôi ledger. | PASS | Manual 2026-09-12: user confirmed “US09-03 ok”. |
| US09-04 | Tạo công thức món mặc định | 1) Vào `/inventory` → **Công thức món (US-9)**. 2) Chọn loại target **Món mặc định**. 3) Chọn `Cà phê sữa UAT-US09`. 4) Chọn `Sữa đặc UAT-US09`, nhập quantity `30`, bấm **Thêm nguyên liệu**. 5) Chọn `Cà phê bột UAT-US09`, nhập `15`, bấm **Thêm nguyên liệu**. 6) Bấm **Lưu công thức**. | Editor có 2 dòng trước khi lưu. Toast **Đã lưu toàn bộ công thức món/biến thể.**. Danh sách công thức có nhóm `Cà phê sữa UAT-US09` với `Sữa đặc · 30 ml` và `Cà phê bột · 15 g`. Tồn và ledger kho không đổi. | PASS | Manual 2026-09-12: user confirmed “US09-04 ok” after current “Món mặc định/biến thể” wording. |
| US09-05 | Tạo công thức size/biến thể của từng món | 1) Trong thẻ công thức, chọn loại công thức **Biến thể của món**. 2) Ở ô **Món**, chọn `Cà phê sữa UAT-US09`. 3) Ở ô **Biến thể**, chọn `Size UAT-US09: Lớn UAT-US09`. 4) Chọn `Sữa đặc UAT-US09`, nhập `40`, bấm **Thêm nguyên liệu**. 5) Chọn `Cà phê bột UAT-US09`, nhập `15`, bấm **Thêm nguyên liệu**. 6) Bấm **Lưu công thức**. | Danh sách có nhóm công thức riêng cho cặp `Cà phê sữa UAT-US09 · Size UAT-US09: Lớn UAT-US09` với **tổng công thức cuối cùng**: `Sữa đặc · 40 ml`, `Cà phê bột · 15 g`. Khi bán size L của món này, hệ thống dùng công thức này thay cho công thức mặc định, không cộng thêm `30 + 40`, và không áp dụng nhầm cho món khác cũng có size L. Tồn và ledger kho không đổi. | PASS | Manual 2026-09-12: user confirmed “US09-05 ok”. Automated WebView `Product_variant_recipe_replaces_default_recipe_and_deducts_stock_after_paid_order` also verified product+variant recipe replacement and stock deduction. |
| US09-06 | Validation công thức | Chạy từng thử nghiệm và chụp lỗi tại field: A) chưa chọn món/size rồi lưu; B) chưa chọn nguyên liệu rồi bấm thêm; C) quantity rỗng; D) quantity `abc`; E) quantity `0`; F) quantity `-1`; G) thêm lại `Sữa đặc` vào cùng target. | Mỗi thử nghiệm bị chặn, lỗi nằm gần field liên quan; không thêm dòng nháp sai; không lưu một nửa công thức. Trường hợp trùng nguyên liệu báo **Nguyên liệu này đã có trong công thức.** Tồn và ledger không đổi. | PASS | Manual 2026-09-12: user confirmed “US09-06 ok”. Automated WebView recipe editor also covers duplicate ingredient validation. |
| US09-07 | Sửa công thức và trả về chuẩn | 1) Trong danh sách công thức món, bấm **Sửa công thức Cà phê sữa UAT-US09**. 2) Bấm **Sửa** dòng `Sữa đặc`. 3) Đổi `30` thành `35`, bấm **Cập nhật**, bấm **Lưu công thức**. 4) Refresh, kiểm tra vẫn `35`. 5) Lặp lại để đổi `35` về `30` và lưu. | Chỉ dòng `Sữa đặc` thay đổi; `Cà phê bột` vẫn `15`. Refresh vẫn giữ giá trị đã lưu. Không tạo movement khi sửa công thức. Sau cleanup, công thức trở lại chuẩn `30/15`. | PASS (AUTOMATED) | 2026-09-12: WebView `Inventory_recipe_grouped_editor_duplicate_filters_and_pending_search_reset_are_consistent` updated a saved quantity from 10 to 25, reloaded and verified persistence, restored it to 10, reloaded and verified the cleanup value. |
| US09-08 | Tìm/lọc/phân trang công thức | 1) Tạo hoặc dùng ít nhất 11 công thức synthetic. 2) Gõ `Cà phê sữa` vào **Tìm công thức**. 3) Lọc theo loại target **Món mặc định** rồi **Biến thể của món**. 4) Lọc theo nguyên liệu `Sữa đặc UAT-US09`. 5) Bấm **Xóa bộ lọc**. 6) Thu hẹp viewport/mobile. | Mỗi trang tối đa 10 nhóm công thức; filter kết hợp đúng; xóa filter đưa ô tìm/lọc về mặc định và về trang 1; viewport hẹp không tràn ngang, nút vẫn bấm được. | PASS (AUTOMATED) | 2026-09-12: WebView recipe editor created 11 product/variant recipe groups, verified 10-item first page and page 2, ingredient filtering, filter reset to defaults/page 1, and no horizontal overflow at 390×844. |
| US09-09 | Xóa công thức synthetic | 1) Chọn một công thức synthetic không dùng cho đơn chuẩn. 2) Bấm **Xóa công thức ...**. 3) Ở dialog **Xóa toàn bộ công thức?**, bấm hủy/đóng trước. 4) Mở lại và xác nhận **Xóa công thức**. | Hủy không xóa. Xác nhận xóa toàn bộ nhóm công thức của target đó. Công thức chuẩn `Cà phê sữa UAT-US09` và option `Lớn UAT-US09` vẫn còn. Ledger lịch sử không đổi. | PASS (AUTOMATED PARTIAL) | 2026-09-12: WebView recipe editor covered delete confirmation. Manual still needed on chosen synthetic target. |
| US09-10 | Tự động trừ kho khi paid | 1) Ghi tồn trước: Sữa đặc `1000`, Cà phê bột `500`, số dòng ledger hiện tại. 2) Vào `/`. 3) Chọn `Cà phê sữa UAT-US09`. 4) Trong dialog cấu hình, chọn size `Lớn UAT-US09`, bấm **Thêm vào giỏ**. 5) Bấm **Tăng số lượng** để thành 2 hoặc thêm 2 line giống nhau; ghi rõ cách làm. 6) Bấm **Hoàn tất** → **Thanh toán** → chọn tiền mặt đủ số tiền → **Xác nhận thanh toán**. 7) Quay lại `/inventory`. | Tồn sau thanh toán xem ở `/inventory` → thẻ **Nguyên liệu (US-8)** → dòng từng nguyên liệu: Sữa đặc `920 ml`, Cà phê bột `470 g`. Sổ biến động có movement **Bán** cho từng nguyên liệu, delta `-80 ml` và `-30 g`, có tham chiếu/order code hoặc thời điểm khớp đơn. Đây là `40×2` từ công thức size L, không phải `30+10`. Không có movement dư. | PASS (AUTOMATED) | 2026-09-12: focused WebView tests verified paid default/variant sales deduct displayed stock and create sale-ledger evidence; Core `Default_and_three_large_variant_items_deduct_two_ingredient_recipes_exactly` verifies the complete two-ingredient default and product-variant calculation without additive fallback. |
| US09-11 | Không trừ khi chưa paid hoặc hủy giỏ | 1) Ghi tồn và ledger trước. 2) Vào `/`, thêm đơn chuẩn vào giỏ nhưng **không** bấm xác nhận thanh toán. 3) Xóa line hoặc bấm **Xóa toàn bộ giỏ hàng** / hủy draft theo UI. 4) Quay lại `/inventory`. | Không có movement **Bán** mới; tồn 2 nguyên liệu không đổi; không có đơn paid giả trong history/report. | PASS | Manual 2026-09-12: user confirmed “US09-11 ok”. |
| US09-12 | Nhân đúng số lượng và size | A) Bán `1 × Cà phê sữa UAT-US09` **không chọn size lớn**. B) Ghi tồn mới. C) Bán `3 × Cà phê sữa UAT-US09` **có size lớn**. D) Đối chiếu ledger sau mỗi đơn. E) Khi tồn còn ít hơn công thức cần dùng, thử bấm **Thêm vào giỏ**. | A) Không có công thức size riêng nên dùng công thức mặc định: trừ Sữa đặc `30`, Cà phê bột `15`. C) Size L có công thức riêng nên dùng công thức size L thay thế mặc định: trừ Sữa đặc `40×3 = 120`, Cà phê bột `15×3 = 45`. Khi US-8+US-9 bật và tồn không đủ, cấu hình thiếu tồn phải bị chặn ngay ở **Thêm vào giỏ**, không đợi tới thanh toán; chỉ bỏ qua nếu bật cho phép tồn âm. Decimal không làm tròn sai; mỗi đơn có movement riêng. | PASS (AUTOMATED) | 2026-09-12: Core `Default_and_three_large_variant_items_deduct_two_ingredient_recipes_exactly` verifies `1 × default` plus `3 × size L` for both milk and tea with four sale movements; focused WebView verifies variant replacement and immediate insufficient-stock blocking before checkout. |
| US09-13 | Restart/offline local | 1) Sau khi có công thức và ít nhất 1 đơn paid, đóng app hoàn toàn. 2) Tắt mạng nếu thuận tiện; không dùng provider thật. 3) Mở lại app, đăng nhập, vào `/inventory` và `/history`. | Công thức, tồn và ledger bán vẫn còn. Restart không tự tạo movement mới. App đọc dữ liệu local không cần Internet. History vẫn thấy đơn paid đã dùng để trừ kho. | PASS (AUTOMATED) | 2026-09-12: WebView `Recipe_sale_offline_restart_retry_history_and_gross_margin_snapshot_remain_consistent` restarted after a paid recipe sale, enabled Playwright browser-context offline mode, then verified login/open shift, inventory stock, one sale ledger movement, history and gross margin from local data. |
| US09-14 | Retry/double click không nhân đôi | Trong môi trường test, ở màn **Thanh toán**, thử double-click **Xác nhận thanh toán** hoặc mô phỏng retry an toàn. Sau đó quay lại `/inventory`. | Đơn chỉ paid một lần; mỗi nguyên liệu chỉ có một movement bán đúng delta; tồn không bị trừ hai lần. Nếu payment ở trạng thái unknown/pending thì không tự coi là success. | PASS (AUTOMATED) | 2026-09-12: WebView `Recipe_sale_offline_restart_retry_history_and_gross_margin_snapshot_remain_consistent` double-clicked **Xác nhận thanh toán** and verified stock was deducted once and only one **Bán** movement existed before and after restart. |
| US09-15 | Permission denial | 1) Đăng nhập tài khoản thiếu `SettingsManage`. 2) Kiểm tra sidebar không có **Kho** hoặc direct route `/inventory` bị denied. 3) Nếu có tài khoản thiếu `SalesAccess`, thử mở `/` và tạo order. | Tài khoản thiếu quyền không sửa được công thức/kho. Direct route hiển thị/chuyển đến **Access denied**. Tài khoản thiếu quyền bán không tạo được order/movement. | PASS (AUTOMATED) | 2026-09-12: `Cashier_has_no_privileged_navigation_and_direct_route_is_denied` verifies missing `SettingsManage` hides/denies `/inventory`; `Settings_manager_without_sales_access_cannot_open_sales_or_create_an_order` creates a settings-only role, verifies **Bán hàng** is hidden and `/` redirects to `/settings` without rendering the product search/order UI. |
| US09-16 | Báo cáo/audit sau bán | 1) Lấy order code của US09-10. 2) Mở `/history` và report liên quan nếu có. 3) Đối chiếu doanh thu, payment, ledger kho và giá vốn/lãi gộp. 4) Sau đó sửa công thức món từ `30` thành `35`, lưu, rồi xem lại đơn cũ. | History/report có đơn paid đúng doanh thu. Inventory ledger có movement bán đúng order. Giá vốn/lãi gộp dùng snapshot tại thời điểm paid; sửa công thức sau đó không viết lại đơn cũ hoặc movement cũ. | PASS (AUTOMATED) | 2026-09-12: WebView `Recipe_sale_offline_restart_retry_history_and_gross_margin_snapshot_remain_consistent` received 100 ml at 100 ₫/ml, sold a 60 ml recipe, and verified revenue 50.000 ₫, COGS 6.000 ₫ and gross profit 44.000 ₫ before and after changing the recipe to 80 ml; history, 40 ml stock and the single old sale movement stayed unchanged. The focused daily-report reconciliation also passed 2/2 for cash/split payment after restart. |

## Evidence tối thiểu cần chụp/ghi

- Settings: trạng thái US-8/US-9 trước và sau lưu.
- Inventory trước bán: tồn `Sữa đặc`/`Cà phê bột`, công thức món và công thức option.
- Checkout: order code, giỏ có số lượng/option đúng, trạng thái paid thành công.
- Inventory sau bán: tồn sau, ledger filter loại **Bán** hoặc theo nguyên liệu, delta đúng.
- Restart/offline: ảnh sau restart cho thấy không nhân đôi movement.

## Ảnh hưởng liên quan

US-09 ảnh hưởng trực tiếp tới bán hàng, order history, inventory ledger, giá vốn/lãi gộp, cảnh báo hết món và backup SQLite local. Khi công thức hoặc auto-deduct thay đổi, phải retest các flow downstream có dùng tồn/cost; không được coi PASS lịch sử là bằng chứng hiện tại nếu hành vi trừ kho đã đổi.

## Dọn dẹp

1. Đưa công thức món chính về số chuẩn `Sữa đặc 30`, `Cà phê bột 15`; option `Sữa đặc 10`.
2. Có thể xóa/lưu trữ công thức và nguyên liệu synthetic không còn dùng, nhưng không xóa movement ledger.
3. Khôi phục toggle US-8/US-9/US-11, hard block và tồn âm về trạng thái ban đầu.
4. Đóng ca test nếu đã mở; giữ evidence đã redaction.

## Automated test mapping

- WebView: `tests/Pos.E2E.Tests/WebViewFnbRoadmapTests.cs`.
- Relevant tests:
  - `Inventory_optional_cards_follow_feature_toggles_and_dependencies` — US-9 card hidden when disabled.
  - `Inventory_recipe_grouped_editor_duplicate_filters_and_pending_search_reset_are_consistent` — add/edit/delete/search/filter responsive recipe editor.
  - `Product_variant_recipe_replaces_default_recipe_and_deducts_stock_after_paid_order` — công thức riêng theo món + biến thể thay thế công thức mặc định và trừ kho sau paid.
  - `Recipe_sale_deducts_stock_and_next_insufficient_add_is_blocked_before_checkout` — paid trừ kho, ledger **Bán**, lần thêm tiếp theo thiếu tồn bị chặn trước checkout.
  - `Recipe_sale_offline_restart_retry_history_and_gross_margin_snapshot_remain_consistent` — offline/restart, double-click thanh toán, history, ledger và snapshot giá vốn/lãi gộp bất biến sau khi sửa công thức.
  - `WebViewReportTests.Report_reconciles_paid_totals_tax_product_employee_and_payment_lines_after_restart` — báo cáo doanh thu paid sau restart.
  - `Cashier_has_no_privileged_navigation_and_direct_route_is_denied` — `/inventory` permission denial coverage.
  - `Settings_manager_without_sales_access_cannot_open_sales_or_create_an_order` — tài khoản có Settings nhưng thiếu `SalesAccess` không mở được màn bán hoặc tạo đơn.
- Core: `Default_and_three_large_variant_items_deduct_two_ingredient_recipes_exactly` — đối chiếu một món mặc định và ba món size L với hai nguyên liệu.
- Chỉ tính WebView E2E là đã chạy khi dùng `POS_RUN_WEBVIEW_E2E=1`; skipped là **NOT RUN**.
- Focused evidence 2026-09-22 cho next-wave M3:
  - `TestResults/next-wave-m3-inventory-gap-audit-final-20260922.trx`: **17/17 passed**, gồm SQLite/in-memory combo component, inactive ingredient, known-zero/missing cost, sale snapshot, reversal và moving average.
  - `TestResults/next-wave-m3-corrections-core-20260922.trx`: **14/14 passed** cho correction/crash, gồm partial/full/void reversal và retry.
  - `TestResults/next-wave-m3-recipe-webview-final-20260922.trx`: **3/3 passed** với `POS_RUN_WEBVIEW_E2E=1` cho variant replacement, insufficient-stock block, paid retry/restart/offline/history/gross margin.
- Focused evidence 2026-09-12:
  - Recipe editor/paging + variant deduction + add-to-cart block + offline/restart/retry/audit/margin: **4/4 passed**.
  - `Settings_manager_without_sales_access_cannot_open_sales_or_create_an_order`: **1/1 passed**.
  - Core `InventoryTests`, including the default plus `3 × size L` two-ingredient matrix: **11/11 passed**.
  - `WebViewReportTests.Report_reconciles_paid_totals_tax_product_employee_and_payment_lines_after_restart`: **2/2 passed** (cash and split payment).

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Recipe quantity luôn dùng đúng đơn vị canonical đã khai báo trên nguyên liệu; app chưa có bảng quy đổi tự động `kg↔g` hoặc `l↔ml`, vì vậy không được trộn đơn vị trong import, phiếu kho và công thức. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.
