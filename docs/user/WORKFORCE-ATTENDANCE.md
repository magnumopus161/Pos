# Chấm công và lịch làm

**Áp dụng:** Beans & Bills, 2026-09-15
**Đối tượng:** nhân viên, quản lý cửa hàng

## Nhân viên chấm công

1. Mở **Nhân sự** và chọn **Chấm vào**.
2. Khi nghỉ, chọn **Bắt đầu nghỉ**; khi quay lại chọn **Kết thúc nghỉ**.
3. Chọn **Chấm ra** khi kết thúc làm việc. Phải kết thúc lượt nghỉ trước.
4. Nếu ứng dụng khởi động lại, mở lại **Nhân sự** để tiếp tục đúng trạng thái đang làm/đang nghỉ.

Attendance không mở hoặc đóng ca thu ngân. Ca bán hàng và chấm công là hai nghiệp vụ riêng.

## Quản lý

- Chọn khoảng ngày để xem giờ làm, đi muộn, số đơn và doanh thu nằm trong giờ attendance.
- **Xếp lịch:** chọn nhân viên, ngày bắt đầu/kết thúc bằng lịch và nhập giờ theo định dạng 24 giờ `HH:mm`. Ca qua đêm phải chọn ngày kết thúc kế tiếp.
- Nếu lịch trùng, kiểm tra cảnh báo rồi chỉ ghi đè khi có lý do hợp lệ.
- **Đổi ca:** chọn hai lịch thuộc hai nhân viên khác nhau và nhập lý do. Nếu dữ liệu đã đổi trên thiết bị khác, tải lại trước khi làm tiếp.
- **Sửa công:** mở dòng đã hoàn tất, chỉnh ngày/giờ và nhập lý do. Hệ thống tăng version và ghi audit.
- **Xuất CSV** chỉ xuất giờ, đi muộn, đơn và doanh thu; không phải bảng lương. Mở file bằng ứng dụng hỗ trợ UTF-8 và đối chiếu dòng nhân viên với card báo cáo trước khi sử dụng.
- **Retention:** chỉ thao tác trên database đã backup. Chọn cutoff và lý do; chỉ attendance đã hoàn tất trước cutoff bị xóa, lượt đang mở không bị xóa và audit tổng hợp được giữ.

## Lỗi thường gặp

- **Đã chấm vào:** phải hoàn tất lượt đang mở, không tạo lượt thứ hai.
- **Không có lượt nghỉ đang mở:** tải lại trang và kiểm tra trạng thái hiện tại.
- **Dữ liệu đã thay đổi:** không ghi đè; tải lại, đối chiếu audit rồi thao tác lại.
- **Không lưu được lịch:** xem lỗi ngay dưới trường được đánh dấu (nhân viên, ngày, giờ hoặc lý do), sửa trường đó rồi bấm **Lưu lịch** lại. Lý do phải từ 3 đến 300 ký tự; thời điểm kết thúc phải sau thời điểm bắt đầu và ca không quá 24 giờ.
- **Không lưu được sửa công:** xem lỗi ngay dưới ngày/giờ vào, ngày/giờ ra hoặc lý do. Lý do phải từ 3 đến 300 ký tự; thời điểm ra phải sau thời điểm vào và khoảng chấm công không quá 36 giờ. Nếu dữ liệu đã đổi ở phiên khác, dialog hiển thị cảnh báo yêu cầu tải lại; không ghi đè âm thầm.
- **Lịch bị trùng:** xác minh với nhân viên trước khi dùng nút ghi đè.
- **Không có quyền:** quản trị viên cần cấp đúng claim Workforce; đăng xuất/đăng nhập lại sau khi đổi vai trò.

Dữ liệu hoạt động offline trong cơ sở dữ liệu cửa hàng. Không gửi file CSV nhân sự cho người không có thẩm quyền.

## Ảnh hưởng triển khai và hỗ trợ

Không thay đổi cấu hình, schema, backup/restore, quyền, quy trình triển khai hay support runbook. Thay đổi ngày 2026-09-15 chỉ đồng bộ giao diện nhập giờ giữa Nhân sự, Đặt bàn và Bảng giá. Luồng chấm vào/nghỉ/restart/kết thúc nghỉ/chấm ra đã được kiểm tra lại tự động sau thay đổi; kiểm tra trực quan native DPI vẫn thuộc UAT phát hành.
