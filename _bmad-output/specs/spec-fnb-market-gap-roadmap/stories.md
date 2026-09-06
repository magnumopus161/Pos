# User Stories — Roadmap tính năng còn thiếu cho POS cafe/FnB

## Priority summary

| Priority | User stories | Mục tiêu |
|---|---|---|
| P0 | US-1 → US-5 | Đạt chuẩn vận hành FnB cơ bản như KiotViet/Sapo/POS365/iPOS |
| P1 | US-6 → US-11 | Back-office, khách hàng, loyalty, kho và lãi gộp |
| P2 | US-12 → US-14 | Quản lý từ xa, self-order, kênh online |

---

## US-1 [P0] — Quản lý bàn và khu vực

**Là thu ngân/phục vụ,** tôi muốn xem sơ đồ bàn theo khu vực và trạng thái từng bàn, **để** biết bàn nào trống, đang phục vụ, chờ thanh toán hoặc cần dọn.

### Acceptance criteria

- Quản trị viên tạo/sửa/xóa khu vực và bàn khi có quyền cấu hình.
- Bàn có trạng thái tối thiểu: `Available`, `Occupied`, `AwaitingPayment`, `NeedsCleaning`, `Disabled`.
- Từ màn hình bán hàng có thể chọn bàn hoặc bán mang đi như hiện tại.
- Một unpaid order có thể gắn với một bàn; paid order đóng flow bàn theo cấu hình.
- Không làm chậm hoặc phá flow bán tại quầy/mang đi.
- Trạng thái bàn được lưu bền vững và phục hồi đúng sau restart.

## US-2 [P0] — Chuyển bàn, gộp bàn và tách bill

**Là nhân viên phục vụ,** tôi muốn chuyển bàn, gộp bàn và tách bill, **để** xử lý khách đổi chỗ, đi chung hoặc muốn thanh toán riêng.

### Acceptance criteria

- Có thể chuyển toàn bộ unpaid order từ bàn A sang bàn B trống hoặc bàn đang cho phép gộp.
- Có thể gộp nhiều unpaid orders thành một bill trước thanh toán.
- Có thể tách line item hoặc một phần số lượng sang bill mới.
- Discount, VAT, service data và totals được tính lại chính xác sau tách/gộp.
- Không cho tách/gộp/chuyển order đã `Paid`, `Voided` hoặc đang payment in progress.
- Mọi thao tác lưu audit: actor, time, source table/order, target table/order.

## US-3 [P0] — Gửi phiếu bar/bếp/pha chế

**Là thu ngân/phục vụ,** tôi muốn gửi món xuống bar/bếp sau khi khách gọi, **để** quầy pha chế nhận đúng món và tùy chọn.

### Acceptance criteria

- Line item có trạng thái chế biến: `New`, `Sent`, `InProgress`, `Ready`, `Served`, `Cancelled`.
- Có thể cấu hình station theo nhóm món: bar, bếp, quầy bánh, hoặc mặc định.
- Ticket snapshot chứa mã order/bàn, món, số lượng, tùy chọn món, ghi chú, thời gian và người gửi.
- Thêm/hủy/sửa món sau khi đã gửi tạo ticket bổ sung hoặc ticket hủy, không sửa mất lịch sử ticket cũ.
- Có thể in lại/gửi lại ticket với nhãn `IN LẠI` hoặc retry rõ ràng.
- Lỗi in/gửi ticket không làm mất order và có trạng thái phục hồi.

## US-4 [P0/P1] — In tem nhãn dán ly

**Là nhân viên pha chế,** tôi muốn mỗi ly có tem nhãn thể hiện món và tùy chọn, **để** tránh nhầm ly khi quán đông hoặc bán mang đi.

### Acceptance criteria

- Có cấu hình máy in tem riêng hoặc dùng profile printer được đánh dấu là label printer.
- Template nhãn chứa mã order, số thứ tự ly, tên món, size/topping/tùy chọn, ghi chú và thời gian.
- Có thể in nhãn theo từng item hoặc theo toàn bộ order.
- Có thể in lại nhãn từng item, không tạo payment/order mới.
- Nhãn không thay thế bill tài chính và không hiển thị như hóa đơn.
- Hỗ trợ tắt feature cho quán không dùng tem.

## US-5 [P0] — Báo cáo món bán chạy và hiệu suất ca

**Là chủ quán,** tôi muốn xem món/tùy chọn bán chạy, giờ cao điểm và hiệu suất theo ca, **để** tối ưu menu và nhân sự.

### Acceptance criteria

- Báo cáo lọc theo ngày, khoảng ngày, ca và nhân viên.
- Hiển thị top món theo số lượng, doanh thu và tỷ trọng doanh thu.
- Hiển thị top tùy chọn món/topping/combo nếu dữ liệu order có option snapshot.
- Hiển thị số order, average order value, payment mix và khuyến mãi đã dùng.
- Dữ liệu lấy từ order/payment đã commit, không lấy giá/tên hiện tại từ catalog để làm sai lịch sử.
- Có thể export CSV; PDF là optional.

## US-6 [P1] — Quản lý khách hàng

**Là thu ngân,** tôi muốn tìm hoặc tạo khách hàng bằng SĐT/tên khi checkout, **để** gắn giao dịch vào lịch sử mua của khách.

### Acceptance criteria

- CRUD khách hàng với tối thiểu: tên, SĐT, email optional, ngày sinh optional, ghi chú optional.
- Tìm nhanh bằng SĐT/tên từ checkout.
- Gắn khách hàng vào unpaid order và snapshot reference khi order paid.
- Xem lịch sử mua, tổng chi tiêu, số đơn và lần mua gần nhất.
- Dữ liệu cá nhân được phân quyền; danh sách/log che bớt SĐT/email khi phù hợp.
- Merge duplicate customer là optional nhưng schema không cản trở về sau.

## US-7 [P1] — Loyalty/tích điểm và hạng thành viên

**Là chủ quán,** tôi muốn khách tích và tiêu điểm sau mỗi lần mua, **để** tăng tần suất quay lại.

### Acceptance criteria

- Cấu hình quy tắc tích điểm theo số tiền hoặc số ly/món.
- Điểm chỉ phát sinh sau order `Paid` và dùng idempotency key để không cộng trùng.
- Có ledger điểm ghi earn/redeem/adjust/reversal với actor/time/order reference.
- Checkout hiển thị điểm khả dụng và cho đổi điểm nếu có quyền/cấu hình.
- Refund/void/reversal xử lý điểm tương ứng, không để điểm âm ngoài cấu hình cho phép.
- Hạng thành viên có thể dựa trên tổng chi tiêu hoặc điểm tích lũy trong kỳ.

## US-8 [P1] — Kho nguyên vật liệu

**Là quản lý cửa hàng,** tôi muốn quản lý tồn kho nguyên liệu, **để** biết còn bao nhiêu cafe, sữa, đường, ly, nắp và topping.

### Acceptance criteria

- CRUD nguyên liệu với đơn vị tính, nhóm, tồn tối thiểu và trạng thái active/inactive.
- Có phiếu nhập, xuất, điều chỉnh và kiểm kê.
- Mọi biến động kho ghi movement ledger, không sửa trực tiếp số tồn mà không có lý do.
- Tồn hiện tại tính được từ movements và/hoặc snapshot kiểm kê.
- Có phân quyền cho thao tác nhập/xuất/điều chỉnh.
- Không phụ thuộc internet để xem và cập nhật kho local.

## US-9 [P1] — Công thức món và tự động trừ kho

**Là chủ quán,** tôi muốn định nghĩa công thức cho món và tùy chọn, **để** mỗi đơn bán tự động trừ nguyên vật liệu chính xác.

### Acceptance criteria

- Mỗi product/option có thể gắn một hoặc nhiều nguyên liệu với định lượng.
- Order paid tạo stock movements idempotent theo snapshot công thức tại thời điểm bán.
- Void/refund tạo movement đảo, không xóa movement gốc.
- Sửa công thức chỉ áp dụng cho order mới, không thay đổi lịch sử.
- Khi nguyên liệu không đủ, hệ thống cảnh báo hoặc chặn bán theo cấu hình.
- Có test cho món có option/topping ảnh hưởng định lượng.

## US-10 [P1] — Nhà cung cấp, nhập hàng và giá vốn

**Là quản lý cửa hàng,** tôi muốn lưu nhà cung cấp và phiếu nhập hàng, **để** theo dõi nguồn mua và tính giá vốn.

### Acceptance criteria

- CRUD nhà cung cấp với tên, SĐT/email optional, địa chỉ optional, ghi chú.
- Phiếu nhập hàng chọn supplier, ngày nhập, nguyên liệu, số lượng, đơn giá và tổng tiền.
- Phiếu nhập làm tăng tồn kho bằng movement ledger.
- Có quyết định tính giá vốn: moving average hoặc FIFO; implementation phải nhất quán.
- Báo cáo giá vốn/lãi gộp chỉ hiển thị khi dữ liệu recipe và cost đủ tin cậy.
- Không cho xóa supplier đã có phiếu nhập nếu làm mất lịch sử; dùng inactive thay thế.

## US-11 [P1] — Cảnh báo tồn kho và hết món

**Là thu ngân,** tôi muốn biết món nào sắp hết hoặc không đủ nguyên liệu, **để** tránh nhận order không thể pha chế.

### Acceptance criteria

- Nguyên liệu có ngưỡng tồn tối thiểu và cảnh báo low stock.
- Product availability tính từ công thức và tồn hiện tại.
- Menu bán hàng hiển thị trạng thái `Sắp hết` hoặc `Hết món` khi áp dụng.
- Cấu hình cho phép cảnh báo mềm hoặc chặn bán cứng.
- Override bán khi hết nguyên liệu yêu cầu permission và audit.
- Cảnh báo không làm chậm đáng kể màn hình bán hàng.

## US-12 [P2] — Dashboard quản lý từ xa/cloud sync

**Là chủ quán,** tôi muốn xem doanh thu và cảnh báo từ xa, **để** quản lý cửa hàng khi không có mặt tại quầy.

### Acceptance criteria

- POS local vẫn bán được khi cloud mất kết nối.
- Có cơ chế sync eventual consistency bằng domain events/outbox.
- Dashboard hiển thị doanh thu hôm nay, ca đang mở, số đơn, top món và cảnh báo tồn kho.
- Sync không upload secret hoặc dữ liệu nhạy cảm không cần thiết.
- Có xử lý retry/backoff và hiển thị trạng thái đồng bộ.
- Conflict strategy được định nghĩa trước khi cho sửa dữ liệu từ cloud.

## US-13 [P2] — QR self-order tại bàn

**Là khách hàng,** tôi muốn quét QR tại bàn để tự gọi món, **để** gọi thêm nhanh mà không chờ nhân viên.

### Acceptance criteria

- QR gắn với bàn hoặc session hợp lệ, có expiry hoặc rotate policy.
- Khách xem menu public, chọn món/tùy chọn và gửi order request.
- Giá/discount/tax do server/POS tính, không tin dữ liệu giá từ client.
- Order self-order vào hàng chờ xác nhận hoặc gửi bar theo cấu hình.
- Nhân viên thấy nguồn order là QR và bàn tương ứng.
- Không yêu cầu cloud nếu triển khai LAN mode; cloud mode là optional.

## US-14 [P2] — Kênh delivery/online order

**Là quản lý cửa hàng,** tôi muốn đơn từ kênh online/delivery đi vào cùng hệ thống POS, **để** gom vận hành và báo cáo.

### Acceptance criteria

- Order có source/channel: counter, table, QR, delivery, manual.
- Có mapping món và tùy chọn từ kênh ngoài sang catalog nội bộ.
- Đơn online có trạng thái nhận, chế biến, hoàn tất/hủy.
- Payment online không bị trộn với payment tại quầy; báo cáo tách được theo channel.
- Lỗi mapping hoặc món hết hàng đưa vào hàng chờ xử lý, không tự tạo order sai.
- Adapter cụ thể cho Grab/ShopeeFood/etc. không nằm trong scope đầu tiên nếu chưa có API/hợp đồng.

---

## Parallelization plan

### Wave 1 — P0 nên làm trước

| Track | Stories | Owner có thể làm riêng | Dependency |
|---|---|---:|---|
| A | US-1 | Có | Không |
| B | US-2 | Có sau khi US-1 model chốt | US-1 |
| C | US-3 | Có | Printer/ticket snapshot contract |
| D | US-4 | Có cùng US-3 nếu thống nhất printer abstraction | Item option snapshot |
| E | US-5 | Có | Existing order/payment data |

**Song song an toàn:** `US-1`, `US-3`, `US-5` có thể bắt đầu cùng lúc. `US-4` nên bắt đầu sau khi US-3 chốt printer/profile. `US-2` bắt đầu sau khi US-1 chốt schema bàn/order.

### Wave 2 — P1

| Track | Stories | Owner có thể làm riêng | Dependency |
|---|---|---:|---|
| F | US-6 | Có | Không |
| G | US-7 | Có sau US-6 | US-6 + discounts/order paid event |
| H | US-8 | Có | Không |
| I | US-9 | Có sau US-8 | US-8 + option model |
| J | US-10 | Có sau hoặc cùng US-8 | US-8 movement ledger |
| K | US-11 | Có sau US-9 | US-8 + US-9 |

**Song song an toàn:** `US-6` và `US-8` làm đồng thời ít conflict. Sau đó `US-7` chạy theo customer, còn `US-9/US-10/US-11` chạy theo inventory.

### Wave 3 — P2

| Track | Stories | Dependency |
|---|---|---|
| L | US-12 | Domain events/outbox, security |
| M | US-13 | US-1 + US-3; optional US-12 |
| N | US-14 | Channel/source model, menu mapping, optional US-12 |

**Khuyến nghị:** chưa làm Wave 3 trước khi Wave 1 ổn định, vì cloud/self-order/delivery sẽ nhân đôi complexity của order lifecycle.
