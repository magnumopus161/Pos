# Chấm công và lịch làm

**Áp dụng:** Beans & Bills, 2026-09-09  
**Đối tượng:** nhân viên, quản lý cửa hàng

## Nhân viên chấm công

1. Mở **Nhân sự** và chọn **Chấm vào**.
2. Khi nghỉ, chọn **Bắt đầu nghỉ**; khi quay lại chọn **Kết thúc nghỉ**.
3. Chọn **Chấm ra** khi kết thúc làm việc. Phải kết thúc lượt nghỉ trước.
4. Nếu ứng dụng khởi động lại, mở lại **Nhân sự** để tiếp tục đúng trạng thái đang làm/đang nghỉ.

Attendance không mở hoặc đóng ca thu ngân. Ca bán hàng và chấm công là hai nghiệp vụ riêng.

## Quản lý

- Chọn khoảng ngày để xem giờ làm, đi muộn, số đơn và doanh thu nằm trong giờ attendance.
- **Xếp lịch:** chọn nhân viên, ngày/giờ bắt đầu và kết thúc. Ca qua đêm phải chọn ngày kết thúc kế tiếp.
- Nếu lịch trùng, kiểm tra cảnh báo rồi chỉ ghi đè khi có lý do hợp lệ.
- **Đổi ca:** chọn hai lịch thuộc hai nhân viên khác nhau và nhập lý do. Nếu dữ liệu đã đổi trên thiết bị khác, tải lại trước khi làm tiếp.
- **Sửa công:** mở dòng đã hoàn tất, chỉnh ngày/giờ và nhập lý do. Hệ thống tăng version và ghi audit.
- **Xuất CSV** chỉ xuất giờ, đi muộn, đơn và doanh thu; không phải bảng lương.
- **Retention:** chọn cutoff và lý do. Chỉ attendance đã hoàn tất trước cutoff bị xóa; audit tổng hợp được giữ.

## Lỗi thường gặp

- **Đã chấm vào:** phải hoàn tất lượt đang mở, không tạo lượt thứ hai.
- **Không có lượt nghỉ đang mở:** tải lại trang và kiểm tra trạng thái hiện tại.
- **Dữ liệu đã thay đổi:** không ghi đè; tải lại, đối chiếu audit rồi thao tác lại.
- **Lịch bị trùng:** xác minh với nhân viên trước khi dùng nút ghi đè.
- **Không có quyền:** quản trị viên cần cấp đúng claim Workforce; đăng xuất/đăng nhập lại sau khi đổi vai trò.

Dữ liệu hoạt động offline trong cơ sở dữ liệu cửa hàng. Không gửi file CSV nhân sự cho người không có thẩm quyền.
