# US-11 — Cảnh báo và chặn hết món

**Capability:** US-11 — Cảnh báo và chặn hết món · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US11-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `/ và /inventory` cho cảnh báo và chặn hết món. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `SalesAccess / Inventory.Override`, một không có quyền; mở ca nếu màn hình yêu cầu.
- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic riêng cho lượt chạy:

- Nguyên liệu `Bột US11`, đơn vị `g`, tồn tối thiểu `10`.
- Món `Bánh US11`, giá bán nhỏ; công thức dùng `2 g` Bột US11/món.
- Món `Nước lọc US11` không có công thức để kiểm tra trạng thái **Chưa gắn công thức**.
- Tạo hai tài khoản bán hàng: `cashier-us11` có `SalesAccess` nhưng không có `Inventory.Override`; `manager-us11` có cả `SalesAccess` và `Inventory.Override`.
- Bật `InventoryEnabled`, `StockAlertsEnabled` và `HardBlockOutOfStock`; ban đầu tắt `AllowNegativeStock`.
- Dùng phiếu **Kiểm kê** với lý do `UAT-US11 mức <n>` để đặt tồn lần lượt về `20`, `10` và `1`; không tạo dữ liệu bằng cách sửa database.

Trước khi chạy, ghi baseline tồn Bột US11, số movement, số đơn đã thanh toán và cấu hình bốn toggle trên.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước cụ thể | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US11-01 | Happy path — Đủ hàng | Kiểm kê Bột US11 về `20`; mở lại `/inventory`, xem card **Cảnh báo & giá vốn**; đăng nhập `cashier-us11` và mở màn hình bán hàng `/`. | Bánh US11 có trạng thái **Đủ hàng** trong Kho; trên màn hình bán hàng không có badge **Sắp hết/Hết món**; có thể thêm món vào giỏ. Chỉ thêm vào giỏ chưa làm giảm tồn. | NOT RUN | ____ |
| US11-02 | Ngưỡng sắp hết | Hủy giỏ thử nếu có; kiểm kê tồn về đúng `10` (bằng tồn tối thiểu); refresh `/inventory` rồi `/`. | Nguyên liệu được coi là thấp khi `OnHand <= MinimumStock`; Bánh US11 hiện **Sắp hết** ở cả card cảnh báo và badge màn hình bán hàng nhưng vẫn thêm được vào giỏ. | NOT RUN | ____ |
| US11-03 | Hết món theo công thức | Kiểm kê tồn về `1`, thấp hơn định lượng công thức `2`; refresh hai màn hình; thử bấm Bánh US11 và **Thêm vào giỏ**. | Bánh US11 hiện **Hết món** vì không đủ cho một suất; không bị nhầm thành **Sắp hết**. Bước **Thêm vào giỏ** bị chặn ngay, hiển thị lỗi thiếu tồn trong dialog, không đợi tới thanh toán. Bột vẫn hiển thị tồn `1 g`; chưa phát sinh movement bán hàng. | RETEST REQUIRED | 2026-09-12: behavior updated to validate configured product stock at add-to-cart time; needs manual/WebView retest. |
| US11-04 | Invalid/boundary — Ngưỡng và công thức | Sửa tồn tối thiểu lần lượt thành `0` rồi `-1`; thử lưu công thức Bánh US11 với định lượng `0` và âm. Sau mỗi lỗi, tải lại dữ liệu. | Tồn tối thiểu `0` được lưu; giá trị âm bị từ chối. Định lượng công thức `0` hoặc âm bị từ chối. Không có bản ghi một phần; công thức hợp lệ `2 g` và tồn hiện tại không bị đổi sau lỗi. | NOT RUN | ____ |
| US11-05 | Món không theo dõi kho | Mở `/inventory` và tìm `Nước lọc US11`; sau đó mở màn hình bán hàng và thêm món này vào giỏ. | Kho hiển thị **Chưa gắn công thức**; màn hình bán hàng không gắn badge **Sắp hết/Hết món** và không chặn món. Không tạo movement kho khi chỉ thêm hoặc bán món không có công thức. | NOT RUN | ____ |
| US11-06 | Permission denial — Không được bán vượt tồn | Đặt tồn Bột US11 về `1`; bật `HardBlockOutOfStock` và `AllowNegativeStock`; đăng nhập `cashier-us11` không có `Inventory.Override`; thử thêm Bánh US11 vào giỏ. | Món vẫn bị chặn ngay tại **Thêm vào giỏ** dù cửa hàng cho phép tồn âm, vì tài khoản thiếu `Inventory.Override`; không có dòng giỏ, order hay movement mới. | RETEST REQUIRED | 2026-09-12: add-to-cart stock validation was tightened; needs retest with cashier lacking override. |
| US11-07 | Override có quyền | Giữ tồn `1`, hai toggle trên đều bật; đăng nhập `manager-us11`; thêm một Bánh US11, hoàn tất thanh toán bằng phương thức test/local. | Có cảnh báo đã dùng quyền bán vượt tồn trong dialog cấu hình hoặc trước khi thêm giỏ; thanh toán tạo đúng một movement **Bán -2**, tồn thành `-1`; movement liên kết order và actor thực hiện override. Không phát sinh movement lần hai khi xem lại hóa đơn/lịch sử. | RETEST REQUIRED | 2026-09-12: override path now passes through add-to-cart stock validation; needs retest. |
| US11-08 | Failure/retry/recovery — Không trừ kho hai lần | Ghi số movement và tồn sau US11-07; mở lại đơn vừa thanh toán/lịch sử, refresh route và thử thao tác hoàn tất lại nếu UI còn cho phép. | Đơn đã thanh toán không thể hoàn tất lần hai; tồn vẫn `-1`; movement **Bán** của order chỉ có một. Nếu có hai movement cùng order, đánh **FAIL** và lưu mã order. | NOT RUN | ____ |
| US11-09 | Disabled/unavailable — Tắt cảnh báo | Tắt `StockAlertsEnabled`, giữ `HardBlockOutOfStock` và tồn thiếu; refresh màn hình bán hàng. Sau đó bật lại cảnh báo. | Badge **Sắp hết/Hết món** bị ẩn khi cảnh báo tắt. Việc tắt hiển thị không tự đổi tồn, công thức hay ledger; hard block vẫn tuân theo cấu hình riêng. Bật lại thì badge đúng trạng thái xuất hiện. | NOT RUN | ____ |
| US11-10 | Hard block tắt | Với tồn thiếu và tài khoản `cashier-us11`, tắt `HardBlockOutOfStock`; giữ `AllowNegativeStock` theo baseline; thử thêm Bánh US11 vào giỏ nhưng không thanh toán. | Món không còn bị chặn ở bước thêm giỏ; badge cảnh báo vẫn hiển thị nếu `StockAlertsEnabled` đang bật. Hủy giỏ để không làm thay đổi tồn. Nếu tiếp tục thanh toán khi không cho tồn âm, final checkout/RecordSale vẫn phải chặn an toàn. | RETEST REQUIRED | 2026-09-12: add-to-cart check now depends on HardBlockOutOfStock; retest expected UX and final guard. |
| US11-11 | Restart/offline — Lưu trạng thái | Ghi tồn, số movement và trạng thái cảnh báo; đóng hẳn ứng dụng, mở lại khi không có mạng, đăng nhập và kiểm tra `/inventory` cùng `/`. | Công thức, tồn và movement local còn nguyên; trạng thái món được tính lại đúng; không tự tạo movement/order khi restart. Luồng này không phụ thuộc sandbox hay Internet. | NOT RUN | ____ |

## Ảnh hưởng liên quan

- Badge chỉ phản ánh tồn hiện tại, tồn tối thiểu và công thức; không được tự thay đổi tồn.
- Tồn chỉ giảm khi đơn được thanh toán thành công, không giảm lúc xem món hoặc thêm vào giỏ.
- Khi `HardBlockOutOfStock` bật, màn bán hàng phải kiểm tra tồn ngay lúc **Thêm vào giỏ** theo cấu hình món đã chọn, đặc biệt là công thức theo biến thể/size; final checkout vẫn là chốt chặn cuối để tránh race/retry.
- Một order chỉ tạo movement bán hàng một lần; movement override phải truy được order và actor.
- Món không có công thức là **Chưa gắn công thức**, không được tự coi là hết món.
- Evidence tối thiểu: ảnh ba trạng thái **Đủ hàng/Sắp hết/Hết món**, ảnh món bị chặn, mã order override và movement đã lọc theo Bột US11.

## Dọn dẹp

- Hủy mọi giỏ chưa thanh toán; không xóa hoặc sửa movement bất biến của đơn đã thanh toán.
- Khôi phục `InventoryEnabled`, `StockAlertsEnabled`, `HardBlockOutOfStock` và `AllowNegativeStock` về baseline đã ghi.
- Khôi phục quyền hai tài khoản test; lưu trữ món/nguyên liệu synthetic nếu cần loại khỏi vận hành.
- Kiểm tra order, cash và ledger: chỉ US11-07 được phép tạo một order thanh toán và một movement bán hàng.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewFnbRoadmapTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.