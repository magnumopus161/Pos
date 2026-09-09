# QR tự gọi món tại bàn

## Dành cho quản lý

1. Bảo đảm máy POS và Wi-Fi khách dùng cùng mạng LAN được phép.
2. Mở **QR tự gọi món**.
3. Chọn **Tạo QR cho bàn**, thời hạn và luồng xử lý.
4. Chọn **Nhân viên xác nhận** nếu muốn kiểm tra từng yêu cầu; chọn **Tự gửi bar/bếp** chỉ khi routing quầy đã được cấu hình và vận hành ổn định.
5. In QR vừa tạo và đặt đúng bàn. QR chỉ hiển thị một lần.
6. Khi QR thất lạc, chọn **Thu hồi** hoặc tạo QR mới cho bàn; QR cũ hết hiệu lực ngay.

## Dành cho khách

1. Quét QR tại bàn bằng điện thoại đang kết nối Wi-Fi cửa hàng.
2. Chọn số lượng, tùy chọn và ghi chú.
3. Chọn **Gửi yêu cầu gọi món** một lần.
4. Giữ mã `QR-…` để nhân viên hỗ trợ nếu cần.

Giá hiển thị và tổng thanh toán được máy POS tính. Dữ liệu giá do điện thoại tự sửa sẽ không được chấp nhận vì API không nhận trường giá từ client.

## Xử lý sự cố

- **QR hết hạn/không hợp lệ:** quản lý rotate QR tại trang QR tự gọi món.
- **Điện thoại không mở được menu:** kiểm tra cùng Wi-Fi, IP LAN, firewall private network và trạng thái LAN host.
- **Yêu cầu chưa vào bếp:** kiểm tra request đang chờ nhân viên xác nhận hay routing tự động; sau đó kiểm tra cấu hình quầy.
- **Khách bấm gửi nhiều lần:** cùng idempotency key chỉ tạo một request; không thao tác trực tiếp SQLite.
