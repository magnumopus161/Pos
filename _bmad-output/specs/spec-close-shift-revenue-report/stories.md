# User Stories — Kết ca và xem báo cáo doanh thu

## US-1 — Truy cập màn hình kết ca của ca hiện tại

**Là thu ngân,** tôi muốn mở màn hình `Kết ca`, **để** kiểm tra số liệu ca trước khi bàn giao tiền.

### Acceptance criteria

- Chỉ người đã đăng nhập và có ca mở mới vào được màn hình kết ca.
- Màn hình hiển thị thu ngân, ngày kinh doanh, tên ca, giờ mở ca và tiền mặt đầu ca.
- Nếu chưa mở ca, hệ thống điều hướng tới quy trình mở ca hiện có.
- Ca đã đóng không thể mở lại như ca đang bán hàng.

## US-2 — Xem tổng doanh thu theo phương thức trong ca

**Là thu ngân,** tôi muốn hệ thống tự tổng hợp doanh thu trong ca, **để** không phải cộng tay từ từng hóa đơn.

### Acceptance criteria

- Chỉ tính giao dịch thuộc đúng `WorkSessionId` của ca.
- Hiển thị tổng đơn đã thanh toán và tổng doanh thu.
- Hiển thị tổng tiền mặt, chuyển khoản/QR, thẻ và phương thức khác nếu có.
- Không tính đơn hủy vào doanh thu.
- Với đơn đa phương thức, mỗi payment line được cộng vào đúng nhóm phương thức.

## US-3 — Tính tiền mặt hệ thống cuối ca

**Là chủ cửa hàng,** tôi muốn biết tiền mặt hệ thống phải có trong két, **để** đối chiếu với tiền đếm thực tế.

### Acceptance criteria

- Tiền mặt hệ thống = tiền mặt đầu ca + tiền mặt thực thu trong ca - tiền hoàn/chi tiền mặt đã ghi nhận.
- Tiền thối không được cộng vào doanh thu hoặc tiền mặt hệ thống.
- Số liệu dùng số nguyên VND và định dạng tiền Việt Nam.
- Giao diện giải thích ngắn gọn công thức hoặc thành phần tiền mặt để thu ngân hiểu cách đối soát.

## US-4 — Nhập tiền mặt thực tế và xem chênh lệch

**Là thu ngân,** tôi muốn nhập số tiền mặt thực tế trong két, **để** hệ thống tính thiếu/thừa ngay lập tức.

### Acceptance criteria

- `Tiền mặt thực tế` là trường bắt buộc.
- Chỉ nhận số nguyên VND không âm và giới hạn nhập hợp lý.
- Hệ thống tính `Chênh lệch = Tiền mặt thực tế - Tiền mặt hệ thống` khi người dùng nhập.
- Chênh lệch 0 hiển thị trạng thái khớp.
- Chênh lệch âm hiển thị `Thiếu`; chênh lệch dương hiển thị `Thừa`.

## US-5 — Xử lý chênh lệch lớn trước khi kết ca

**Là chủ cửa hàng,** tôi muốn chênh lệch lớn phải được kiểm tra và ghi lý do, **để** giảm thất thoát và sai sót nhập liệu.

### Acceptance criteria

- Khi chênh lệch khác 0 hoặc vượt ngưỡng cấu hình, giao diện cảnh báo rõ ràng.
- Nếu vượt ngưỡng yêu cầu, nút kết ca bị chặn cho tới khi nhập ghi chú lý do.
- Màn hình hiển thị danh sách giao dịch trong ca để kiểm tra nhanh.
- Có thể mở chi tiết giao dịch để xem mã đơn, tổng tiền, phương thức thanh toán và tham chiếu an toàn.
- Ghi chú được lưu trong báo cáo ca.

## US-6 — Lưu báo cáo và đóng ca

**Là thu ngân,** tôi muốn nhấn `Kết ca` để lưu báo cáo ca, **để** hoàn tất bàn giao cuối ca.

### Acceptance criteria

- Nhấn `Kết ca` lưu snapshot doanh thu, tiền mặt hệ thống, tiền mặt thực tế, chênh lệch, ghi chú, người đóng và thời điểm đóng.
- Lưu báo cáo và chuyển ca sang `Closed` trong một transaction local.
- Mỗi ca chỉ có một báo cáo đóng ca thành công.
- Nhấn lặp không tạo báo cáo trùng.
- Lỗi lưu không được đánh dấu ca đã đóng và cho phép thử lại.

## US-7 — Chặn bán hàng trên ca đã đóng

**Là chủ cửa hàng,** tôi muốn ca đã kết không nhận thêm giao dịch, **để** doanh thu không bị lẫn sang ca cũ.

### Acceptance criteria

- Sau khi đóng ca thành công, session hiện tại không còn đủ điều kiện bán hàng/thanh toán.
- Người dùng phải mở ca mới để tiếp tục bán.
- Service lưu đơn/thanh toán từ chối `WorkSessionId` đã đóng.
- Nếu màn hình kết ca đang mở và có giao dịch mới phát sinh, hệ thống yêu cầu làm mới/xác nhận lại số liệu trước khi đóng.

## US-8 — Xem lịch sử báo cáo doanh thu theo ca

**Là chủ cửa hàng,** tôi muốn xem lại các báo cáo ca theo ngày, ca và thu ngân, **để** đối soát doanh thu sau này.

### Acceptance criteria

- Màn hình báo cáo/lịch sử cho phép lọc theo ngày kinh doanh, ca, thu ngân và trạng thái mở/đã đóng.
- Mỗi dòng ca hiển thị tổng doanh thu, tiền mặt hệ thống, tiền mặt thực tế, chênh lệch và trạng thái.
- Chi tiết ca hiển thị snapshot số liệu và danh sách giao dịch cấu thành.
- Báo cáo đã đóng không bị tính lại khi dữ liệu cấu hình hoặc tên phương thức thay đổi sau này.
- Xem báo cáo yêu cầu quyền báo cáo ở UI và service.

## US-9 — Xuất hoặc in báo cáo ca

**Là chủ cửa hàng,** tôi muốn xuất/in báo cáo ca, **để** lưu hồ sơ kiểm quỹ hoặc bàn giao giấy.

### Acceptance criteria

- Báo cáo xuất/in chứa cửa hàng, thu ngân, ngày/ca, giờ mở/đóng và người đóng.
- Báo cáo chứa tổng doanh thu theo phương thức, tiền mặt đầu ca, tiền mặt hệ thống, tiền mặt thực tế, chênh lệch và ghi chú.
- In/xuất dùng snapshot đã lưu, không tính lại từ đơn hiện tại.
- Lỗi in/xuất sau khi đóng ca không đảo ngược trạng thái đã đóng.
- Có thể in/xuất lại báo cáo đã đóng.
