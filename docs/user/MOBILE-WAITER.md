# Mobile waiter over trusted LAN (US-28)

## Purpose

Authorized floor staff can use a phone or tablet on the shop LAN to view tables and the current sellable menu and update an unpaid table bill. Counter sales continue locally when the waiter network is unavailable.

**Impact review 2026-10-10:** Strict draft JSON rejects unsupported fields only; the cashier/waiter screens, supported product/option choices, permissions and operator steps are unchanged. No configuration, database schema, migration or backup impact.

## Kết nối trong mạng nội bộ

Thiết bị phục vụ sẵn sàng tự động, không có công tắc LAN riêng trong **Cài đặt**:

1. Mở **Thiết bị phục vụ LAN** (`/waiter-devices`); không cần bật module QR tự gọi món.
2. Mở địa chỉ HTTP hiển thị trên trang từ điện thoại cùng mạng nội bộ.
3. Nếu cần port hoặc địa chỉ riêng, quản trị hệ thống cấu hình theo `CONFIGURATION.md` rồi khởi động lại app.

Chỉ cho phép inbound TCP port từ LAN riêng tin cậy và không port-forward ra Internet. `POS_WAITER_ENABLED=0` chỉ dành cho chính sách triển khai/test cần tắt cưỡng bức; khi không đặt, mobile waiter được bật. US28 không yêu cầu chứng chỉ HTTPS.

## Roles and pairing

1. Trong **Tài khoản**, chỉ cấp cả hai quyền **Truy cập bán hàng** và **Thiết bị phục vụ LAN** cho đúng vai trò được dùng để phát hành QR ghép nối.
2. Trong **Thiết bị phục vụ LAN** (`/waiter-devices`), chọn **Ghép thiết bị** và **Phát hành QR**.
3. Trên điện thoại cùng mạng LAN, quét QR, đặt tên thiết bị dễ nhận biết rồi bấm **Ghép thiết bị này**. Không nhập mã tám chữ số, tài khoản hoặc mật khẩu trên điện thoại.
4. QR/pairing code không hết hạn theo thời gian nhưng chỉ ghép được một thiết bị. Thiết bị đã ghép tiếp tục hoạt động cho đến khi quản lý bấm **Thu hồi** hoặc tài khoản/vai trò mất quyền. POS chỉ lưu hash của mã/token; bearer token nằm trong session storage của trình duyệt.

## Operation and recovery

Chọn bàn, tìm/lọc món rồi chạm vào thẻ món như màn hình **Tự gọi món QR**. Trong hộp thoại, chọn tùy chọn, số lượng và ghi chú, sau đó bấm **Thêm vào bill**. Kiểm tra giỏ bên phải rồi bấm **Lưu bill**. Lưu thành công sẽ xóa giỏ trên điện thoại và đưa màn hình về **Chọn bàn** để tránh sửa/gửi lặp bill vừa lưu; chọn lại bàn nếu cần chỉnh tiếp. Khi đang xem một bàn và không có chỉnh sửa chưa lưu hoặc dialog đang mở, waiter tự đồng bộ bill/bàn/menu từ POS khoảng mỗi 2 giây; màn **Bill đang mở** trong app cũng tự cập nhật khi waiter lưu. Tổng bill lấy từ POS nên gồm khuyến mãi, phí phục vụ và VAT; số revision kỹ thuật không hiển thị cho nhân viên. Bill cũ hoặc đã khóa thanh toán không bị ghi đè; tải lại, kiểm tra và gửi một intent mới.

If Wi-Fi drops, the screen reports that the outcome is unknown. Use the same **Lưu bill** action after connectivity returns: the client retains the pending idempotency key so POS returns the original result instead of creating a second revision. Never assume success while the offline warning is visible.

To remove access immediately, use **Thu hồi** beside the device in **Thiết bị phục vụ LAN**, or deactivate the employee/role/remove either required permission. Device, employee and bill-revision actions remain in the local waiter audit. Review private-LAN firewall scope according to the shop security procedure.
