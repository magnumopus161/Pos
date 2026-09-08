# Hóa đơn điện tử SePay

## Cấu hình lần đầu

1. Trong SePay eInvoice, tạo/lấy `client_id`, `client_secret`, provider account và mẫu số/ký hiệu đang hoạt động.
2. Cấu hình credential trên máy POS bằng biến môi trường, ví dụ `SEPAY_EINVOICE_CLIENT_ID` và `SEPAY_EINVOICE_CLIENT_SECRET`. Không nhập giá trị bí mật vào giao diện.
3. Vào **Cài đặt → Máy in & hóa đơn**.
4. Chọn chế độ **Tùy chọn** hoặc **Bắt buộc**, provider **SePay eInvoice**, đúng môi trường sandbox/production.
5. Nhập tên biến môi trường, provider account ID, mẫu số và ký hiệu.
6. Bấm **Kiểm tra HĐĐT**. Chỉ lưu/bật production khi kết quả xác nhận account, mẫu và ký hiệu hoạt động.

Thay đổi bất kỳ trường SePay/MST nào sẽ làm dấu kiểm tra cũ không còn hợp lệ; hãy kiểm tra lại trước khi phát hành.

## Phát hành và xử lý lỗi

- Từ chi tiết đơn đã thanh toán, nhập đúng thông tin người mua rồi chọn **Phát hành HĐĐT**.
- `Provider đang xử lý`: chờ rồi chọn **Kiểm tra lại HĐĐT**; không tạo một hóa đơn mới.
- `Chưa rõ`: mạng/provider có thể đã nhận yêu cầu. Chọn kiểm tra lại; POS dùng tracking/reference cũ trước khi gửi create khác.
- `Lỗi`: đọc thông báo, sửa cấu hình/dữ liệu rồi xử lý tại **Hóa đơn điện tử**.
- Sau khi phát hành, có thể mở PDF/XML HTTPS và kiểm tra delivery email.

## Đối soát

Vào **Hóa đơn điện tử** (cần quyền `Invoices.Manage`):

- So khớp đơn đã thanh toán với request/record provider trong khoảng tối đa 31 ngày.
- Xử lý các đơn chưa yêu cầu, đang xử lý, lỗi hoặc chưa rõ.
- Xử lý hàng chờ phát sinh từ void/hoàn tiền bằng **Điều chỉnh** hoặc **Thay thế** sau khi kế toán xác nhận nghiệp vụ phù hợp.
- Không dùng xóa draft để “hủy” hóa đơn đã phát hành. Mọi xử lý sai sót giữ reference/tracking và audit người thao tác.

## Giới hạn và an toàn

- `Sandbox` luôn được ghi rõ là **không phải hóa đơn hợp pháp**.
- SePay API v1 công khai cho phép kiểm tra email log nhưng không có API gửi lại chủ động hoặc SMS; POS không giả báo gửi thành công.
- Không chụp màn hình/log credential hoặc PII người mua. Diagnostic bundle chỉ chứa reference cấu hình, không chứa secret thật.
- Trước go-live phải nghiệm thu production tenant, trạng thái cơ quan thuế, PDF/XML, email, điều chỉnh và thay thế với SePay/kế toán.
