# US-08 — Kho nguyên liệu

> **2026-10-10 LAN inventory integration — RETEST REQUIRED:** LAN draft checkout preflights recipe/stock policy before payment without deducting, then records stock movement atomically with settlement. Prior App 139/139 and native `LanCheckoutPreparation` 17/17 evidence ([historical TRX](../../../tests/Pos.E2E.Tests/TestResults/lan-checkout-preparation-current.trx)) predates authorization/remote-method changes and is not current acceptance. The pre-strict combined App regression 153/153 is historical for the final DTO/adapter; current strict Core/App regressions pass 19/19 and 68/68; the pre-Round48 strict-source native draft/preparation E2Es passed 47/47, 0 skipped and now need current-source retest after the Round48 E2E startup-guard change (see [LAN draft acceptance](../LAN-DRAFT-BILL.md)); the broader 54-case selection was 53/54 with one transient local-sale back-button timeout, which passed 1/1 in isolation, including inventory no-deduction-at-prepare/exactly-once settlement. Run manual US08-19 on a dedicated approved environment; do not change labels without explicit approval. See [LAN draft acceptance](../LAN-DRAFT-BILL.md).

**Capability:** US-08 — Kho nguyên liệu · **Route:** `/inventory` · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Chỉ đánh dấu `PASS` sau khi thực hiện đúng từng bước và ghi evidence. Dùng database/profile UAT riêng, không dùng dữ liệu cửa hàng thật.
>
> **2026-09-28 — entitlement side-effects RETEST REQUIRED (US08 sale/refund integration, plus US01/US02/US33):** `AuthorizedInventoryStore.RecordSaleAsync` and `ReverseSaleAsync` now check current signed Inventory module before calling SQLite, like manual inventory writes. On an isolated subscription without Inventory, test paid sale and refund/reversal with inventory toggle on: no unauthorized stock movement or duplicated ledger; check whether the parent sale/refund completes or clearly fails/reconciles, across restart. Repeat with Pro F&B Inventory enabled; verify single deduction/reversal, report/audit and permission denial. Automated focused wrapper boundary 2/2 only; no manual or WebView confirmation. No config/schema/backup/installer impact; updated binary requires restart.
>
> **2026-09-25 — US08-01/02 RETEST REQUIRED:** bỏ hai icon X rời trong nhóm nút tạo/sửa nhóm và nguyên liệu. So sánh chưa sửa/đang sửa, tạo/hủy sửa/lưu trên desktop và màn hẹp, bàn phím; không có icon riêng khi nút **Hủy sửa** ẩn. Static App contract 20/20; WebView quản lý nhóm qua 1/1 trước khi thêm assert icon, rerun có assert icon qua bước kiểm icon nhưng lỗi unhandled khi lưu nhóm (test 0/1), không tính cả test là PASS. Manual trên bản cài chưa xác nhận. Owner Product QA, dev/schema 1; không đổi kho/SQLite/config/backup; cập nhật desktop và restart.

## Cách dùng checklist

Thực hiện từng dòng theo thứ tự, ghi commit/profile/tester và evidence đã redaction. Dùng `PASS` chỉ sau khi retest độc lập hoặc khi case được chỉ định rõ là automated-only; dùng `RETEST REQUIRED`, `FAIL`, `BLOCKED` hoặc `NOT RUN` đúng với bằng chứng hiện có.

## Phạm vi

- **Happy path:** tạo/sửa nguyên liệu, điều chỉnh–xuất–kiểm kê, nhóm, nhà cung cấp, công thức và phân trang.
- **Invalid/boundary:** dữ liệu rỗng/sai, tồn âm, khoảng ngày và công thức trùng.
- **Disabled/unavailable:** module tắt, tính năng phụ tắt và control không khả dụng.
- **Permission denial:** tài khoản thiếu `SettingsManage` không được mở trang hoặc thao tác.
- **Restart/offline:** dữ liệu SQLite, trạng thái module, tồn và ledger phải bền vững khi restart; luồng không cần mạng.
- **Failure/retry/recovery:** nhấn lặp, refresh, retry và khôi phục entity không được nhân đôi dữ liệu.

## Thông tin lượt chạy

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Điều kiện tiên quyết

1. Đăng nhập tài khoản có quyền `SettingsManage` và mở ca nếu được yêu cầu.
2. Vào **Cài đặt → Tính năng tùy chọn**.
3. Bật **Bật kho nguyên liệu (US-8)** và tắt **Cho quản lý duyệt bán vượt tồn**, sau đó bấm **Lưu tính năng**.
4. Mở `/inventory`.
5. Nếu đã có nguyên liệu tên `Sữa tươi UAT-US08`, dùng profile UAT khác hoặc đổi hậu tố nhưng phải ghi lại tên thực tế.

## Dữ liệu kiểm thử

| Dữ liệu | Giá trị |
|---|---|
| Tên nguyên liệu | `Sữa tươi UAT-US08` |
| Đơn vị | `ml` |
| Nhóm | `Sữa` |
| Tồn tối thiểu | `200` |
| Phiếu tăng đầu kỳ | Điều chỉnh `1000`, lý do `Khởi tạo UAT-US08` |
| Phiếu xuất | Xuất `250`, lý do `Pha chế thử UAT-US08` |
| Tồn mong đợi | `750 ml` |

## Hiểu nhanh các thuật ngữ

- **Tồn tối thiểu**: chỉ là ngưỡng cảnh báo “sắp hết”, không phải số lượng đang có. Sửa từ `200` thành `300` ở US08-02 **không làm tồn kho thay đổi**.
- **Điều chỉnh**: cộng hoặc trừ một lượng chênh lệch đã biết. Ví dụ nhập `1000` nghĩa là cộng thêm 1000; nhập `-50` nghĩa là trừ 50. Dùng khi khởi tạo số dư hoặc sửa sai có lý do.
- **Xuất**: lấy nguyên liệu ra khỏi kho cho hao hụt, dùng thử hoặc mục đích không phát sinh tự động từ bán hàng. Nhập `250` thì hệ thống tự ghi delta `-250`.
- **Kiểm kê**: nhập **số lượng thực tế đang đếm được**, không nhập phần tăng/giảm. Nếu hệ thống đang là 750 và kiểm kê nhập 800, hệ thống tự ghi chênh lệch `+50` để tồn cuối là 800.
- **Ledger / Sổ biến động**: nhật ký bất biến của mọi lần tăng/giảm. Tồn hiện tại được tính bằng tổng các delta trong sổ này.

## Thay đổi cần retest: Nhóm nguyên liệu và bố cục một cột

Trang Kho hiện dùng bố cục **một cột**. “Nhóm” đã trở thành entity riêng: có tên, thứ tự, trạng thái lưu trữ/khôi phục và xóa có điều kiện. Dữ liệu nhóm dạng chuỗi cũ được tự động gom theo tên và liên kết sang `GroupId`; trường Nhóm của nguyên liệu dùng `PosCombobox`, không còn nhập tự do.

## Kịch bản kiểm thử

| ID | Mục đích | Các bước phải làm | Kết quả phải kiểm tra | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US08-01 | Tạo nguyên liệu | Tại thẻ **Nguyên liệu (US-8)** nhập lần lượt: tên `Sữa tươi UAT-US08`, đơn vị `ml`, nhóm `Sữa`, tồn tối thiểu `200`; bấm **Thêm**. | Toast **Đã lưu nguyên liệu.** xuất hiện; danh sách có đúng một dòng tên này; badge tồn là `0 ml`; dòng mô tả ghi nhóm `Sữa` và tối thiểu `200`. | RETEST REQUIRED | Manual 2026-09-12 là bằng chứng cũ. 2026-09-25 bỏ icon X đứng rời trước nút tạo/sửa nhóm và nguyên liệu; kiểm màn tạo ở desktop/màn hẹp, không có icon lẻ dù chưa vào chế độ sửa. |
| US08-02 | Sửa thông tin/ngưỡng cảnh báo (không sửa tồn) | Bấm **Sửa** tại nguyên liệu vừa tạo; đổi nhóm thành `Sữa UAT`, tồn tối thiểu thành `300`; bấm **Lưu**. Sau đó bấm **Sửa** lần nữa, đổi về nhóm `Sữa`, tồn tối thiểu `200` và lưu. | Cùng một dòng được cập nhật, không sinh nguyên liệu thứ hai; sau bước cuối hiển thị nhóm `Sữa`, tối thiểu `200`, tồn vẫn `0 ml`. Sau khi bấm **Sửa**, nút **Hủy sửa** phải đưa form về chế độ **Thêm** mà không lưu thay đổi. | RETEST REQUIRED | Manual 2026-09-12 là bằng chứng cũ. 2026-09-25 kiểm nút **Hủy sửa** chỉ có một icon bên trong, không có icon X đứng rời ở cả trạng thái tạo/sửa, desktop/màn hẹp và bàn phím. |
| US08-03 | Khởi tạo tồn bằng phiếu Điều chỉnh | Trong phần tạo phiếu: chọn `Sữa tươi UAT-US08`; loại **Điều chỉnh**; số lượng `1000`; lý do `Khởi tạo UAT-US08`; bấm **Lưu phiếu**. Lưu ý: **Tồn tối thiểu** là ngưỡng cảnh báo, không phải số lượng nhập tối thiểu; do đó điều chỉnh `+10` từ tồn `0` vẫn hợp lệ nhưng tồn `10` phải được nhận diện là dưới ngưỡng `200`. | Hiện toast **Đã lưu phiếu kho.**; tồn thành `1000 ml`; Sổ biến động có thêm đúng một dòng **Điều chỉnh · Sữa tươi UAT-US08 · +1000 · Khởi tạo UAT-US08**. | PASS | Manual 2026-09-12: user confirmed OK. |
| US08-04 | Xuất kho | Chọn cùng nguyên liệu; loại **Xuất**; số lượng `250`; lý do `Pha chế thử UAT-US08`; bấm **Lưu phiếu**. | Hiện **Đã lưu phiếu kho.**; tồn giảm từ `1000` còn `750 ml`; ledger có thêm đúng một dòng **Xuất … -250 … Pha chế thử UAT-US08**; phiếu `+1000` vẫn còn. | PASS | Manual 2026-09-12: user confirmed OK. |
| US08-05 | Kiểm kê | Chọn cùng nguyên liệu; loại **Kiểm kê**; nhập số lượng `800`; lý do `Kiểm kê UAT-US08`; bấm **Lưu phiếu**. | Hiện **Đã lưu phiếu kiểm kê và chênh lệch.**; tồn từ `750` thành `800 ml`; ledger ghi chênh lệch `+50`, không phải `+800`. | PASS | Manual 2026-09-12: user confirmed OK. |
| US08-06 | Validation nguyên liệu | Ghi lại tồn và số dòng ledger. Lần lượt thử: tên nguyên liệu rỗng; đơn vị rỗng; tồn tối thiểu `abc`; tồn tối thiểu `-1`. Bấm **Thêm/Lưu** sau mỗi lần và sửa dữ liệu trước lần tiếp theo. | Mỗi dữ liệu không hợp lệ bị từ chối bằng thông báo tiếng Việt; không thêm/sửa nguyên liệu; tồn và số dòng ledger không đổi. Nếu trường hợp nào vẫn lưu được thì đánh `FAIL` và ghi chính xác dữ liệu đã nhập. | PASS | Manual 2026-09-12: user confirmed OK. |
| US08-07 | Validation phiếu và chặn tồn âm | Ghi lại tồn hiện tại. Lần lượt thử: bỏ trống lý do; phiếu **Xuất** số lượng `-1`; phiếu **Xuất** số lượng `10000` khi **Cho quản lý duyệt bán vượt tồn** đang tắt. | Không phiếu nào được lưu; trường hợp thiếu lý do báo **Nhập lý do biến động kho.**; số lượng sai báo lỗi; xuất quá tồn bị từ chối; tồn và ledger không đổi. | PASS | Manual 2026-09-12: user confirmed OK after settings label change. |
| US08-08 | Tắt module | Vào Settings, tắt **Bật kho nguyên liệu (US-8)** và bấm **Lưu tính năng**; kiểm tra sidebar ngay khi toast xuất hiện; nhập trực tiếp `/inventory`; restart app rồi kiểm tra lại. Cuối cùng bật lại module. | Link **Kho** biến mất ngay sau khi lưu; direct route `/inventory` quay về màn bán hàng và không render UI kho; trạng thái tắt còn hiệu lực sau restart; dữ liệu kho không bị xóa và xuất hiện lại khi bật module. | PASS | Manual 2026-09-12: người yêu cầu xác nhận “US08-08 ok”. Automated rerun 2026-09-12: `Disabled_inventory_module_hides_navigation_and_direct_route_across_restart`, 5-test inventory group passed; `TestResults/us08-inventory-passing.trx`. |
| US08-09 | Permission denial | Đăng xuất; đăng nhập tài khoản không có `SettingsManage`; kiểm tra sidebar và nhập trực tiếp `/inventory`. | Không có navigation quản lý kho; direct route hiển thị/chuyển đến **Access denied**; không thấy form quản lý; kiểm tra lại bằng tài khoản quản trị cho thấy tồn và ledger không đổi. | PASS (AUTOMATED) | 2026-09-12: `Cashier_has_no_privileged_navigation_and_direct_route_is_denied("/inventory","Kho")` thuộc focused run 11/11 passed. |
| US08-10 | Restart và tính bền vững | Ghi tồn hiện tại và chụp hai/ba dòng ledger UAT; đóng hoàn toàn app; mở lại, đăng nhập, mở `/inventory`. | Nguyên liệu vẫn chỉ có một bản ghi; tồn đúng bằng giá trị trước restart; mỗi movement chỉ có một dòng; restart không tự tạo movement. Không cần ngắt mạng vì đây là luồng local. | PASS (AUTOMATED) | 2026-09-12: `Inventory_movement_double_submit_is_idempotent_and_retry_does_not_duplicate_stock` xác nhận nguyên liệu, tồn `100 g` và đúng một ledger row sau reload lẫn process restart; `TestResults/us08-inventory-passing.trx`. |
| US08-11 | Retry/không nhân đôi | Chạy bằng E2E: mô phỏng nhấn **Lưu phiếu** lặp, sau đó refresh và đối chiếu tồn với ledger. | Chỉ tạo đúng một movement; tồn không bị cộng hai lần; refresh vẫn giữ đúng một dòng. | PASS (AUTOMATED) | 2026-09-12: `Inventory_movement_double_submit_is_idempotent_and_retry_does_not_duplicate_stock` passed trong focused group 5/5; `TestResults/us08-inventory-passing.trx`. |
| US08-12 | Lưu trữ/khôi phục nguyên liệu | Bấm **Lưu trữ** ở `Sữa tươi UAT-US08`; chọn lọc **Đã lưu trữ**; bấm **Khôi phục**; quay về lọc **Đang dùng**. | Nút **Lưu trữ** dùng destructive variant và icon thư mục nhất quán; toast báo lưu trữ; dòng chuyển khỏi danh sách đang dùng nhưng hiện trong danh sách lưu trữ; nút **Khôi phục** có icon; ledger không mất; khôi phục đưa đúng dòng trở lại combobox và không nhân đôi. | PASS | Manual 2026-09-12: người yêu cầu xác nhận US08-12 OK. |
| US08-13 | Tìm/lọc/phân trang nguyên liệu | Tạo ít nhất 11 nguyên liệu thuộc 2 nhóm; gõ một phần tên khi không nhấn Enter; lọc nhóm, lọc sắp hết/đã lưu trữ; chuyển Sau/Trước; bấm Xóa bộ lọc. | Tìm kiếm chạy sau debounce; filter kết hợp đúng; mỗi trang tối đa 10 dòng; footer ghi đúng số đang hiển thị/tổng; đổi filter quay về trang 1. | PASS | Manual 2026-09-12: user confirmed OK. |
| US08-14 | Tìm/lọc/phân trang ledger | Có ít nhất 11 movement thuộc nhiều nguyên liệu và loại; tìm theo lý do/tên nguyên liệu; lọc loại phiếu và nguyên liệu; chuyển trang và xóa filter. | Chỉ render tối đa 10 movement/trang; tổng/filter đúng; movement bất biến, không bị sửa/xóa bởi thao tác lọc. | PASS | Manual 2026-09-12: user confirmed OK. Automated 2026-09-19: `Inventory_archive_restore_search_paging_persists` passed with 11 Adjust/Count movements, 10-row first page, second page, reason/type/ingredient filters and full reset to page 1. |
| US08-15 | Tìm/lọc/phân trang nhà cung cấp | Bật **Bật NCC & nhập hàng (US-10)** trước khi chạy. Xác nhận bộ lọc mặc định là **Tất cả**; tạo ít nhất 11 NCC; tìm theo tên/SĐT/email; lưu trữ một NCC; xác nhận bộ lọc không tự đổi; khôi phục và chuyển trang. | Khi US-10 tắt, toàn bộ thẻ NCC/nhập hàng bị ẩn. Khi bật US-10, tối đa 10 dòng/trang; sau lưu trữ UI giữ nguyên bộ lọc **Tất cả**, bản ghi hiện badge **Đã lưu trữ** và nút **Khôi phục** có icon; lịch sử nhập vẫn giữ; khôi phục đổi lại badge **Đang hoạt động** và đưa NCC trở lại ô chọn nhập hàng. | PASS (AUTOMATED) | 2026-09-12: retest after optional-card hiding; focused WebView supplier/archive test passed. |
| US08-16 | Soạn, sửa, xóa, tìm/lọc và phân trang công thức theo món | Bật **Bật công thức trừ kho (US-9)** trước khi chạy. Chọn một món/tùy chọn; thêm nhiều dòng nguyên liệu vào bản nháp; thử thêm trùng; lưu một lần; tại nhóm công thức bấm **Sửa**, đổi định lượng một nguyên liệu và cập nhật; bấm **Xóa**, hủy một lần rồi xác nhận xóa toàn bộ; kiểm tra tìm/lọc. | Khi US-9 tắt, toàn bộ thẻ công thức bị ẩn. Khi bật US-9, món chỉ cần chọn một lần; bản nháp được lưu cùng nhau; trùng báo tại trường; **Sửa** mở đúng món và cho cập nhật từng định lượng; **Xóa** có hộp xác nhận, tự đóng sau xác nhận và xóa toàn bộ nhóm cho đơn mới nhưng không đổi movement lịch sử; tối đa 10 nhóm/trang. | PASS (AUTOMATED) | 2026-09-12: retest after optional-card hiding; focused WebView recipe editor test passed. |
| US08-17 | Quản lý nhóm nguyên liệu | Tạo nhóm `Sữa UAT-US08`; thử tạo lại tên ` sữa uat-us08 `; chọn nhóm cho nguyên liệu; sửa thứ tự; lưu trữ nhóm; kiểm tra combobox; khôi phục; thử xóa khi còn nguyên liệu tham chiếu. | Tên chuẩn hóa không được trùng; nguyên liệu lưu bằng GroupId; nhóm lưu trữ không còn trong combobox nhưng tên lịch sử vẫn hiển thị; nút **Khôi phục** của nhóm có icon và hoạt động; không thể xóa nhóm đang có nguyên liệu; dữ liệu còn đúng sau restart. | PASS | Manual 2026-09-12: user confirmed “US08-17 ok” after the ingredient-group **Khôi phục** icon fix. |
| US08-18 | Bố cục Kho một cột | Mở `/inventory` ở desktop và viewport hẹp với US-10/US-9/US-11 lần lượt tắt và bật. | Mỗi card đang bật chiếm một hàng; card của module đang tắt bị ẩn; không còn lưới hai cột ở desktop; không tràn ngang hoặc chồng control ở viewport hẹp. | PASS | Manual 2026-09-12: user confirmed “US08-18 ok” after optional-card hiding and one-column layout retest. |
| US08-19 | LAN draft stock preflight và paid deduction | Trên hai register cùng Server, bật Inventory+Recipe; tạo công thức cho món có đủ nguyên liệu, save draft, prepare rồi settle cash. Lặp trên bill thứ hai khi tồn không đủ; restart sau settlement và replay receipt. | Prepare không trừ kho; successful settlement ghi đúng một Sale movement cho từng công thức/order và replay không trừ lần hai. Thiếu/inactive recipe từ chối prepare trước session, bill/stock giữ nguyên. Manager-approved shortage từ Client vẫn bị từ chối; kiểm report/audit sau paid order. | RETEST REQUIRED | Pre-strict App inventory/preparation coverage was included in the 153/153 result; final strict-source Core/App selection passes 19/19 and 68/68; the pre-Round48 strict-source native draft/preparation E2Es passed 47/47, 0 skipped and now need current-source retest after the Round48 E2E startup-guard change (see [LAN draft acceptance](../LAN-DRAFT-BILL.md)); the broader 54-case selection was 53/54 with one transient local-sale back-button timeout, which passed 1/1 in isolation. Earlier results predate authorization/remote-method changes and are historical. Manual two-device UAT/report review remains not run. |

## Công thức tính để đối chiếu

- Sau US08-03: `0 + 1000 = 1000 ml`.
- Sau US08-04: `1000 - 250 = 750 ml`.
- US08-05 kiểm kê lên `800 ml` phải tạo delta `800 - 750 = +50`.
- Tồn hiện tại phải bằng tổng `QuantityDelta` của toàn bộ movement thuộc nguyên liệu.

## Dọn dẹp

- Không xóa trực tiếp movement ledger.
- Có thể lưu trữ nguyên liệu synthetic sau khi hoàn tất evidence.
- Bật lại cấu hình module/tồn âm đúng trạng thái ban đầu.
- Đóng ca UAT nếu lượt test đã mở ca riêng.

## Automated test mapping

Các case sau không dùng xác nhận thủ công thay thế:

- `US08-08`: module-disabled navigation/direct route/restart.
- `US08-09`: permission denial/direct route.
- `US08-10`: restart/persistence.
- `US08-11`: failure/retry/idempotency.

Chạy với `POS_RUN_WEBVIEW_E2E=1`; skipped là **NOT RUN**, không phải PASS. Ghi tên test, tổng passed/failed và đường dẫn `.trx` vào evidence trước khi đổi trạng thái.

## Ảnh hưởng liên quan

- **Bán hàng/cảnh báo món:** tồn và công thức có thể đổi badge hết món và khả năng bán theo cấu hình.
- **Báo cáo/giá vốn:** phiếu nhập và movement ảnh hưởng giá vốn bình quân, lãi gộp và audit ledger.
- **Backup/update:** dữ liệu nằm trong SQLite local và phải được bao gồm trong quy trình backup; migration nhóm nguyên liệu cần kiểm tra trên dữ liệu nâng cấp.
- **Triển khai/cấu hình:** không có environment variable mới; các feature toggle hiện hữu vẫn áp dụng và không yêu cầu dịch vụ mạng.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch. Tài liệu này không phải chứng nhận production. Nếu hành vi thực tế khác kết quả mong đợi, đánh `FAIL`, giữ database UAT và ghi issue thay vì điều chỉnh dữ liệu để làm case pass.
