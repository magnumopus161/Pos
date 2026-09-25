# US-10 — Nhà cung cấp, nhập hàng và giá vốn

> **2026-09-25 E2E rerun:** InventoryRegression 4/4; InventoryExtendedRegression đầu 2/3 (recipe fail do test điều hướng khi route chưa render); thêm wait chuyển `/access-denied` và Settings switch, full rerun 3/3 (`us-retest-inventory-extended-complete-20260925.trx`). Đây không biến lượt đầu thành PASS. [TRX và follow-up](RETEST-E2E-20260925.md). Manual US10 RETEST REQUIRED.

> **2026-09-25 entitlement/write update — US10 RETEST REQUIRED:** Signed subscription interface gating now affects inventory ingredient/supplier/recipe/stock writes; test Mini/Lite/Standard/Pro, invalid/expired periods, interface bypass, restart and recovery. Compensation operations (release/reverse/consume already-funded reservations) intentionally remain possible to avoid lost customer funds. Core module-write boundary 2/2; Windows MAUI legacy pricing/inventory/loyalty 3/3 (`subscription-writes-legacy-flows.trx`) and signed tiers + QR + coupon 3/3 (`subscription-write-payos-regression.trx`). This is not a comprehensive raw SQLite or current signed-tier E2E. Owner Product QA; dev/schema 1; pilot OFF; no new config/secret/schema, back up before desktop rebuild/restart.


**Capability:** US-10 — Nhà cung cấp, nhập hàng và giá vốn · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-09-20 — user confirmed repaired US10-06 zero-cost receipt

> Đây là hướng dẫn UAT thủ công cho màn hình hiện hành. Không dùng dữ liệu nhà cung cấp thật. Automated test không thay thế xác nhận thủ công.

## Cách dùng checklist

Điền thông tin lượt chạy, thực hiện các case theo thứ tự và ghi trạng thái/evidence trong bảng kết quả.

## Thông tin lượt chạy

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`. Khi fail, ghi issue và evidence ngay trong bảng kết quả cuối tài liệu.

## Phạm vi

Kiểm tra tại `/inventory`:

- tạo, tìm, sửa, lưu trữ và khôi phục nhà cung cấp (NCC);
- chọn NCC khi nhập hàng;
- tăng tồn và tạo movement nhập kho;
- tính giá vốn bình quân liên hoàn;
- validation, quyền truy cập, feature toggle, chống ghi lặp và persistence.

Không kiểm tra thanh toán NCC, công nợ phải trả hoặc kết nối nhà cung cấp bên ngoài vì các chức năng đó không thuộc US-10 hiện tại.

## Điều kiện tiên quyết

1. Dùng profile/database UAT riêng và đã backup.
2. Có một tài khoản quản lý chứa quyền `SettingsManage`.
3. Có một tài khoản không chứa quyền `SettingsManage`.
4. Bật module Kho và Nhập hàng trong **Cài đặt → Tính năng tùy chọn**.
5. Không cần Internet, provider, sandbox hoặc thiết bị phần cứng.
6. Nếu dữ liệu dưới đây đã tồn tại, thêm hậu tố giờ chạy, ví dụ `-1430`, cho toàn bộ tên trong cùng lượt test.

## Dữ liệu kiểm thử

| Dữ liệu | Giá trị |
|---|---|
| Nhóm nguyên liệu | `UAT-US10` |
| Nguyên liệu | `Sữa UAT-US10` |
| Đơn vị | `ml` |
| Tồn tối thiểu | `5` |
| Tồn đầu | `0` |
| Nhà cung cấp | `NCC UAT-US10` |
| SĐT | `0900000010` |
| Email | `uat-us10@example.invalid` |
| Địa chỉ | `10 Đường UAT` |
| Ghi chú | `Dữ liệu kiểm thử US-10` |

Nếu nguyên liệu mới không có tồn bằng `0`, dừng và dùng tên khác. Không tiếp tục với dữ liệu cũ vì kết quả giá vốn sẽ sai.

## Công thức đối chiếu

Giá vốn bình quân sau phiếu nhập:

`(tồn cũ × giá vốn cũ + số lượng nhập × đơn giá nhập) / tồn mới`

Dữ liệu chuẩn của hướng dẫn này:

- Phiếu 1: `10 ml × 20.000 = 200.000`; tồn `10`; giá vốn `20.000`.
- Phiếu 2: `5 ml × 26.000 = 130.000`; tồn `15`; giá vốn `(200.000 + 130.000) / 15 = 22.000`.
- Phiếu giá 0: `1 ml × 0 = 0`; tồn `16`; giá vốn `330.000 / 16 = 20.625`.

## Kịch bản kiểm thử

| ID | Nhóm | Phạm vi kiểm tra | Điều kiện đạt | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US10-01 | Happy path | Tạo và tìm NCC theo tên, SĐT, email. | NCC lưu đúng và xuất hiện trong combobox nhập hàng. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK. Automated 2026-09-19: `Purchasing_supplier_and_moving_average_cost` passed direct searches by supplier name, updated phone and email prefix before purchase selection. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US10-02 | Happy path | Sửa NCC và refresh. | Cập nhật đúng bản ghi, không tạo trùng. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US10-03 | Happy path | Nhập kho lần đầu. | Tồn `10`, giá vốn `20.000`, một movement `+10`. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US10-04 | Happy path | Nhập lần hai. | Tồn `15`, giá vốn bình quân `22.000`, một movement `+5`. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US10-05 | Invalid/boundary | Thiếu lựa chọn; SL/đơn giá rỗng, chữ, 0 hoặc âm. | Từ chối dữ liệu sai, không thay đổi kho. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US10-06 | Invalid/boundary | Nhập một đơn vị với đơn giá bằng 0. | Tồn `16`, giá vốn `20.625`. | RETEST REQUIRED | Manual 2026-09-20: user confirmed repaired zero-cost receipt behavior OK. Automated evidence remains `Purchasing_supplier_and_moving_average_cost` plus passing in-memory/SQLite costing tests. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US10-07 | Failure/retry/recovery | Double-click nút Nhập. | Chỉ tạo một movement và tăng tồn một lần. | RETEST REQUIRED | Automated 2026-09-12: focused WebView inventory idempotency passed. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US10-08 | Happy path | Lưu trữ và khôi phục NCC. | Lịch sử giữ nguyên; NCC bị loại khỏi rồi trở lại combobox. | RETEST REQUIRED | Automated 2026-09-12: focused WebView supplier archive/restore passed. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US10-09 | Disabled/unavailable | Tắt module nhập hàng. | Thẻ US-10 bị ẩn; không ghi mới; dữ liệu cũ vẫn còn. | RETEST REQUIRED | Automated 2026-09-12: `Inventory_optional_cards_follow_feature_toggles_and_dependencies` passed; card US-10 is hidden when purchasing is off. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US10-10 | Permission denial | Truy cập bằng tài khoản thiếu quyền. | Route/action bị chặn, không mutation. | RETEST REQUIRED | Automated 2026-09-12: `WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied` passed for `/inventory`. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US10-11 | Restart/offline | Refresh và restart khi không có mạng. | NCC, tồn, giá vốn và ledger được phục hồi, không nhân đôi. | RETEST REQUIRED | Automated 2026-09-12: focused WebView restart/persistence coverage passed; physical offline toggle not manually rerun. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |

Các mục dưới đây là thủ tục bắt buộc; bảng trên chỉ dùng ghi trạng thái, không thay thế các bước chi tiết.

### US10-01 — Happy path: tạo và tìm nhà cung cấp

### Các bước

1. Đăng nhập bằng tài khoản có `SettingsManage`.
2. Mở `/inventory` và cuộn tới card **Nhà cung cấp & nhập hàng (US-10)**.
3. Nhập lần lượt:
   - **Nhà cung cấp:** `NCC UAT-US10`;
   - **SĐT:** `0900000010`;
   - **Email:** `uat-us10@example.invalid`;
   - **Địa chỉ:** `10 Đường UAT`;
   - **Ghi chú:** `Dữ liệu kiểm thử US-10`.
4. Bấm **Thêm NCC** đúng.
5. Tìm theo `UAT-US10`, sau đó theo `0900000010`, rồi theo `uat-us10@`.
6. Xóa bộ lọc và mở combobox **NCC** của form nhập hàng.

### Kết quả mong đợi

- Có thông báo thêm thành công.
- Danh sách có đúng một dòng `NCC UAT-US10` với badge **Đang hoạt động**.
- Mỗi từ khóa ở bước 5 đều trả về đúng một NCC này.
- NCC xuất hiện trong combobox nhập hàng.
- Các giá trị SĐT, email và địa chỉ hiển thị đúng; không bị thay bằng dữ liệu của NCC khác.

## US10-02 — Sửa nhà cung cấp

### Các bước

1. Bấm **Sửa** tại `NCC UAT-US10`.
2. Đổi địa chỉ thành `11 Đường UAT` và ghi chú thành `Đã sửa US-10`.
3. Bấm **Lưu NCC**.
4. Refresh lại trang rồi tìm lại NCC.

### Kết quả mong đợi

- Không tạo thêm NCC thứ hai.
- Địa chỉ mới còn đúng sau refresh.
- Tên, SĐT và email không bị thay đổi ngoài ý muốn.
- NCC vẫn ở trạng thái **Đang hoạt động** và vẫn có trong combobox nhập hàng.

## US10-03 — Nhập kho lần đầu

### Chuẩn bị

- Tạo nhóm `UAT-US10` và nguyên liệu `Sữa UAT-US10`, đơn vị `ml`, tồn tối thiểu `5`.
- Xác nhận thẻ nguyên liệu đang hiển thị tồn `0 ml`.

### Các bước

1. Trong form nhập hàng, chọn NCC `NCC UAT-US10`.
2. Chọn nguyên liệu `Sữa UAT-US10`.
3. Nhập **SL** `10`.
4. Nhập **Đơn giá** `20000`.
5. Xác nhận dòng **Thành tiền** hiển thị `200.000`.
6. Bấm **Nhập** đúng một lần.
7. Lọc sổ biến động theo `Sữa UAT-US10`.

### Kết quả mong đợi

- Có thông báo **Đã nhập hàng và tăng tồn kho**.
- Tồn là `10 ml`; giá vốn TB là `20.000`.
- Ledger có đúng một movement **Nhập**, số lượng `+10`, lý do **Phiếu nhập hàng**.
- Không có movement xuất, bán, điều chỉnh hoặc kiểm kê phát sinh từ thao tác này.

## US10-04 — Nhập lần hai và tính giá vốn bình quân

### Các bước

1. Giữ nguyên NCC và nguyên liệu.
2. Nhập **SL** `5`, **Đơn giá** `26000`.
3. Xác nhận thành tiền `130.000` rồi bấm **Nhập** một lần.
4. Kiểm tra lại thẻ nguyên liệu và ledger đã lọc.

### Kết quả mong đợi

- Tồn tăng từ `10` lên `15 ml`.
- Giá vốn TB đổi từ `20.000` thành `22.000`.
- Ledger có thêm đúng một movement **Nhập +5**.
- Movement `+10` của US10-03 vẫn còn và không bị sửa.

## US10-05 — Invalid/boundary: thiếu lựa chọn và giá trị không hợp lệ

### Chuẩn bị

Ghi lại baseline: tồn `15 ml`, giá vốn `22.000` và số movement của nguyên liệu.

### Các bước

Thử từng trường hợp độc lập; sau mỗi lần bấm **Nhập**, kiểm tra lại baseline:

1. Không chọn NCC; chọn nguyên liệu; SL `1`; đơn giá `10000`.
2. Chọn NCC; không chọn nguyên liệu; SL `1`; đơn giá `10000`.
3. Chọn đủ hai lựa chọn; để trống SL.
4. Nhập SL `0`.
5. Nhập SL `-1`.
6. Nhập chữ vào SL.
7. Nhập SL `1`; để trống đơn giá.
8. Nhập đơn giá `-1`.
9. Nhập chữ vào đơn giá.

### Kết quả mong đợi

- Mỗi trường hợp đều bị từ chối bằng thông báo tiếng Việt phù hợp.
- Không trường hợp nào báo nhập hàng thành công.
- Tồn vẫn `15`, giá vốn vẫn `22.000`, số movement không đổi.
- Không có bản ghi một phần khi chỉ một số trường hợp lệ.

## US10-06 — Boundary: đơn giá bằng 0

### Các bước

1. Chọn NCC và nguyên liệu chuẩn.
2. Nhập SL `1`, đơn giá `0`.
3. Bấm **Nhập** một lần.

### Kết quả mong đợi

- Đơn giá `0` được chấp nhận theo hợp đồng hiện tại.
- Tạo đúng một movement **Nhập +1**.
- Tồn đổi từ `15` thành `16 ml`.
- Giá vốn TB đổi thành `20.625`.

Nếu sản phẩm quyết định không cho phép nhập hàng miễn phí, case này phải đổi thành `RETEST REQUIRED` cùng với thay đổi hợp đồng và validation; không tự sửa kỳ vọng trong lúc chạy UAT.

## US10-07 — Failure/retry/recovery: chống ghi nhận hai lần

### Chuẩn bị

1. Ghi tồn, giá vốn và số movement ngay trước thao tác.
2. Chọn NCC/nguyên liệu, SL `2`, đơn giá `10000`.

### Các bước

1. Double-click nút **Nhập** thật nhanh.
2. Đợi UI tải xong; không bấm thêm.
3. Kiểm tra tồn và ledger.

### Kết quả mong đợi

- Chỉ có một lần nhập hợp lệ.
- Tồn chỉ tăng đúng `2` so với baseline.
- Ledger chỉ thêm một movement `+2`.
- Nếu tồn tăng `4` hoặc có hai movement, đánh `FAIL`, lưu ảnh và issue về idempotency/double-submit.

## US10-08 — Lưu trữ, lịch sử và khôi phục NCC

### Các bước

1. Đặt bộ lọc trạng thái NCC là **Tất cả**.
2. Bấm **Lưu trữ** tại `NCC UAT-US10`.
3. Kiểm tra bộ lọc, dòng NCC, combobox nhập hàng và ledger của `Sữa UAT-US10`.
4. Bấm **Khôi phục** tại NCC.
5. Mở lại combobox NCC.

### Kết quả mong đợi

- Lưu trữ không tự đổi bộ lọc **Tất cả**.
- Dòng NCC vẫn trên màn hình và badge đổi thành **Đã lưu trữ**.
- NCC đã lưu trữ không còn trong combobox cho phiếu nhập mới.
- Tồn, giá vốn và mọi movement cũ không mất hoặc bị viết lại.
- Nút **Khôi phục** có icon hiển thị, không phải SVG rỗng.
- Sau khôi phục, badge là **Đang hoạt động** và NCC trở lại combobox.

## US10-09 — Disabled/unavailable: tắt module nhập hàng

### Các bước

1. Ghi lại baseline tồn và số movement.
2. Vào **Cài đặt → Tính năng tùy chọn**.
3. Tắt module **Nhập hàng/Nhà cung cấp** (`PurchasingEnabled`) và lưu.
4. Quay lại `/inventory`.
5. Xác nhận thẻ **Nhà cung cấp & nhập hàng (US-10)** không còn hiển thị nên không có action thêm NCC/nhập hàng để thao tác.
6. Bật lại module và quay lại Kho.

### Kết quả mong đợi

- Khi module tắt, toàn bộ thẻ **Nhà cung cấp & nhập hàng (US-10)** bị ẩn khỏi màn Kho.
- Không có action **Thêm NCC/Lưu NCC/Nhập**, không có thông báo thành công giả; tồn và ledger không đổi.
- Dữ liệu NCC và movement cũ vẫn được giữ.
- Sau khi bật lại, thẻ US-10 và dữ liệu cũ xuất hiện lại mà không cần tạo lại dữ liệu.

## US10-10 — Permission denial

### Các bước

1. Đăng xuất khỏi tài khoản quản lý.
2. Đăng nhập tài khoản không có `SettingsManage`.
3. Kiểm tra sidebar và mở trực tiếp `/inventory`.
4. Quay lại bằng tài khoản quản lý và kiểm tra dữ liệu.

### Kết quả mong đợi

- Tài khoản thiếu quyền không thể truy cập chức năng quản lý Kho.
- Mục điều hướng bị ẩn hoặc direct route hiển thị **Access denied**.
- Không thể thêm/sửa NCC hoặc tạo phiếu nhập.
- Sau khi đăng nhập lại bằng quản lý, tồn, giá vốn và ledger không đổi.

## US10-11 — Restart/offline: dữ liệu tồn tại bền vững

### Chuẩn bị

Ghi lại:

- trạng thái NCC;
- tồn và giá vốn hiện tại;
- số movement đã lọc theo `Sữa UAT-US10`;
- mã/thời gian từng movement nhập.

### Các bước

1. Refresh `/inventory` và đối chiếu baseline.
2. Đóng hẳn ứng dụng.
3. Ngắt mạng máy test.
4. Mở lại ứng dụng, đăng nhập và vào `/inventory`.
5. Tìm NCC và lọc ledger theo nguyên liệu.

### Kết quả mong đợi

- NCC, tồn, giá vốn và movement giống baseline trước khi đóng app.
- Không có movement mới chỉ vì refresh/restart.
- Mỗi phiếu nhập xuất hiện đúng một lần.
- Chức năng đọc dữ liệu local không phụ thuộc Internet.

## Ảnh hưởng liên quan

Sau khi hoàn tất, xác nhận:

- chỉ tồn, giá vốn và ledger của `Sữa UAT-US10` thay đổi;
- không có order bán hàng mới do các phiếu nhập;
- doanh thu, cash ledger, loyalty và hóa đơn không đổi;
- lưu trữ NCC không làm mất lịch sử nhập;
- các movement đã tạo không có action sửa/xóa.

Evidence tối thiểu:

1. NCC đang hoạt động và đã lưu trữ.
2. Thành tiền của hai phiếu chuẩn.
3. Tồn/giá vốn `10/20.000`, rồi `15/22.000`.
4. Ledger có movement `+10` và `+5`.
5. Kết quả double-click.
6. Dữ liệu sau restart.

## Dọn dẹp

1. Bật lại `PurchasingEnabled` và các toggle Kho về baseline.
2. Khôi phục NCC nếu case dừng giữa chừng, sau đó có thể lưu trữ NCC synthetic.
3. Có thể lưu trữ nguyên liệu synthetic để không xuất hiện trong lựa chọn vận hành.
4. Không xóa hoặc chỉnh sửa movement ledger.
5. Kết ca test nếu đã mở; giữ evidence đã loại bỏ thông tin nhạy cảm.

## Bảng kết quả

| ID | Trạng thái | Evidence / Issue |
|---|---|---|
| US10-01 | PASS | Manual 2026-09-12 plus automated 2026-09-19 supplier name/phone/email search in `Purchasing_supplier_and_moving_average_cost`. |
| US10-02 | PASS | Manual 2026-09-12: user confirmed OK. |
| US10-03 | PASS | Manual 2026-09-12: user confirmed OK. |
| US10-04 | PASS | Manual 2026-09-12: user confirmed OK. |
| US10-05 | PASS | Manual 2026-09-12: user confirmed OK. |
| US10-06 | PASS | Manual 2026-09-20: user confirmed repaired zero-cost receipt behavior OK; automated E2E/Core evidence also passes. |
| US10-07 | PASS | Automated 2026-09-12: focused WebView inventory idempotency passed. |
| US10-08 | PASS | Automated 2026-09-12: focused WebView supplier archive/restore passed. |
| US10-09 | PASS | Automated 2026-09-12: `Inventory_optional_cards_follow_feature_toggles_and_dependencies` passed; card US-10 is hidden when purchasing is off. |
| US10-10 | PASS | Automated 2026-09-12: `WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied` passed for `/inventory`. |
| US10-11 | PASS | Automated 2026-09-12: focused WebView restart/persistence coverage passed; physical offline toggle not manually rerun. |

## Automated test mapping

- Core: `tests/Pos.Core.Tests/InventoryTests.cs` — movement, moving-average cost và idempotency.
- WebView: `tests/Pos.E2E.Tests/WebViewFnbRoadmapTests.cs`.
- Evidence 2026-09-12: focused WebView runs with `POS_RUN_WEBVIEW_E2E=1` passed for optional-card hiding (`Inventory_optional_cards_follow_feature_toggles_and_dependencies`, **1/1**), supplier/archive and disabled inventory route coverage (**2/2**), receive idempotency (**1/1**), plus recipe/stock-alert coverage (**2/2**).
- Permission evidence 2026-09-12: `POS_RUN_WEBVIEW_E2E=1 dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj -c Debug --no-restore --filter "FullyQualifiedName~WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied" -p:BuildTailwind=false` — **11/11 passed**.
- Chỉ tính WebView E2E là đã chạy khi dùng `POS_RUN_WEBVIEW_E2E=1`; skipped là **NOT RUN**.
- Automated test không thay thế manual UAT về nội dung, bố cục và thao tác người dùng.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch. US-10 hiện không bao gồm công nợ NCC, thanh toán NCC, hóa đơn mua hàng hoặc tích hợp NCC online.
