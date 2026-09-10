# Hướng dẫn tài khoản khách hàng Commercial

**Applies to:** Commercial Platform Story 1.1 development build · **Owner:** Customer Success / Training · **Last verified:** 2026-09-10 · **Evidence:** `tests/Pos.Commercial.Tests`, pending PostgreSQL/Playwright evidence when Docker or an external PostgreSQL test host is available.

## Mục đích

Khách hàng tiềm năng có thể tạo tài khoản Beans & Bills Commercial bằng nhà cung cấp đăng nhập OIDC đã cấu hình. Ứng dụng không nhận, không lưu mật khẩu khách hàng; email phải được nhà cung cấp xác minh trước khi tạo phiên Commercial.

## Luồng thao tác cho nhân viên hướng dẫn

1. Mở trang Commercial và chọn **Tạo tài khoản** hoặc đi tới `/account/register` từ hành trình Fit Assessment, Offer hoặc Trial.
2. Kiểm tra thông báo tiếng Việt: khách hàng sẽ chuyển sang nhà cung cấp danh tính và quay lại hành trình đang làm.
3. Chọn **Tiếp tục đăng ký an toàn**.
4. Khách hàng hoàn tất đăng ký/xác minh email tại nhà cung cấp danh tính.
5. Khi thành công, khách hàng quay lại trang tiếp tục phù hợp. Nếu có lỗi, trang **Chưa thể hoàn tất đăng ký** hiển thị mã tra cứu an toàn.

## Tình huống cần kiểm thử thủ công

- **Thành công:** email đã xác minh tạo đúng một tài khoản và quay lại hành trình nội bộ hợp lệ.
- **Liên kết quay lại không hợp lệ:** URL bên ngoài hoặc khu vực chưa cho phép bị từ chối; không tạo phiên.
- **Email chưa xác minh:** hướng dẫn khách xác minh email rồi thử lại; không nói tài khoản có tồn tại hay không.
- **Nhà cung cấp gián đoạn:** thử lại sau; chỉ ghi nhận mã tra cứu, không yêu cầu mã đăng nhập/token.
- **Khả năng truy cập:** dùng bàn phím, trình đọc màn hình, reduced motion, 200% zoom và chiều rộng 320px trở lên.
- **Khởi động lại:** phiên là cookie opaque phía máy chủ; sau restart chỉ coi là hợp lệ nếu kho PostgreSQL và Data Protection key ring còn nguyên.
- **Dọn dẹp:** xóa dữ liệu test trong database test theo quy trình môi trường; không dùng email/PII thật.

## Lưu ý hỗ trợ

Không yêu cầu khách gửi mật khẩu, authorization code, token, ảnh màn hình có email đầy đủ hoặc dữ liệu nhà cung cấp. Chỉ thu thập mã tra cứu hiển thị và thời điểm lỗi qua kênh hỗ trợ được phê duyệt.
