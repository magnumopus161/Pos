# QR cửa hàng — khách tự gọi món

- Áp dụng: Pos.App working tree 2026-09-14, schema không đổi trong thay đổi giao diện Razor SSR.
- Owner: quản lý cửa hàng / đào tạo vận hành.
- Last verified: 2026-09-14; người dùng xác nhận US13-01/02 đạt, và post-split WebView/Chromium E2E đạt 9/9 cho toàn bộ mapping.
- Evidence: [US-13](../testing/features/US-13-TABLE-QR-SELF-ORDER.md).

## Dành cho quản lý

1. Máy POS và điện thoại phải ở cùng mạng Wi-Fi/LAN có thể truy cập nhau.
2. Trong **Cài đặt → Tính năng tùy chọn**, bật **QR tự gọi món**. App tự dùng địa chỉ LAN mặc định; port/URL riêng chỉ do quản trị triển khai cấu hình theo `CONFIGURATION.md`.
3. Trong **QR tự gọi món**, chọn **Tạo QR cửa hàng → Phát hành QR**. Không cần chọn bàn, không đặt thời hạn.
4. Lưu/in QR và đặt ở vị trí khách dễ quét. Khách tự chọn **Khu vực · Bàn**.
5. Giữ màn hình **QR tự gọi món** mở: yêu cầu mới tự xuất hiện ngay sau khi khách gửi thành công, không cần bấm **Làm mới danh sách**. Kiểm tra bàn/món rồi **Xác nhận** đưa vào bill. Đây chưa phải thanh toán.
6. Khi trạng thái thành **Đã vào bill**, bấm **Mở bill đang mở**, chọn đúng mã `QR-…`, rồi **Mở bill bán hàng** để thêm món hoặc chuyển sang thanh toán. Nếu cấu hình tự gửi bar/bếp, món đã được gửi; vẫn mở bill này khi cần thêm món hoặc thanh toán.
7. Khi QR thất lạc, chọn **Thu hồi** và phát hành QR mới. QR đã thu hồi không mở thực đơn được.

## Dành cho khách

1. Kết nối Wi-Fi cửa hàng và quét QR, không cần cài app hay đăng nhập.
2. Chọn **Khu vực · Bàn** bằng ô tìm kiếm; bàn ngưng hoạt động không được chọn.
3. Tìm món hoặc lọc danh mục, chạm thẻ món; trong dialog, vuốt/cuộn phần giữa để xem đủ Size, Lượng đá, Topping, số lượng và ghi chú rồi **Thêm vào giỏ**. Header và nút thêm món luôn nằm ngoài vùng cuộn.
4. Kiểm tra giỏ; xóa dòng chọn sai rồi thêm lại nếu cần sửa.
5. Bấm **Gửi yêu cầu**. Chỉ coi là thành công khi thấy mã `QR-…` và hướng dẫn chờ nhân viên; không bấm gửi lại.
6. Nhân viên kiểm tra và đưa yêu cầu vào bill, quán phục vụ món tại bàn, sau đó khách thanh toán với nhân viên tại bàn hoặc quầy. Trang web QR không phải màn hình thanh toán.
7. Nếu mất phản hồi, giữ nguyên trang/giỏ và bấm gửi lại. Hệ thống dùng lại mã chống trùng; không đổi bàn/món trong khi chưa biết kết quả.

Giá/tổng chính thức do máy POS tính lại. Không trả tiền trên trang khách. Khi tải lại trang, giỏ chưa gửi không được lưu; nếu mất kết nối sau gửi, hỏi nhân viên trước khi tạo yêu cầu mới.

## Giới hạn và xử lý sự cố

- Không mở được: kiểm tra POS đang chạy, đúng Wi-Fi/IP, firewall và Wi-Fi không chặn thiết bị truy cập nhau.
- QR không hợp lệ: hỏi nhân viên lấy QR đang hoạt động.
- Báo lỗi ngay dưới bàn/số lượng/option: sửa đúng trường rồi gửi lại.
- Yêu cầu không tự xuất hiện: bấm **Làm mới danh sách** một lần để phục hồi, kiểm tra LAN host/app còn chạy và ghi diagnostic đã redaction; không sửa SQLite thủ công.
- Giao diện dùng chung khung bán hàng/thẻ món/nút option với POS và thư viện Shadcn. Nếu option hoặc ô số lượng phía dưới không thấy, cuộn phần giữa dialog; không cuộn được là lỗi cần ghi nhận, không phải dữ liệu bị thiếu. Giỏ/configurator khách còn adapter riêng; ảnh món và combo chưa đạt parity toàn bộ với app.
- Có fallback chọn món khi trình duyệt chưa hỗ trợ dialog native (như Safari trước 15.4). Kiểm thử mô phỏng không thay thế iPhone thật: Safari và Wi-Fi/firewall phải UAT lại trước triển khai.
