# Hướng dẫn tài khoản khách hàng Commercial

**Applies to:** Commercial Platform / License Portal development build · **Owner:** Customer Success / Training · **Last verified:** 2026-09-11 · **Evidence:** `tests/Pos.Commercial.Tests`, `dotnet build src/Pos.Commercial.Web/Pos.Commercial.Web.csproj`; pending PostgreSQL/Playwright evidence when Docker or an external PostgreSQL test host is available.

## Mục đích

Khách hàng tiềm năng có thể xem bảng giá Pos local-first, đăng nhập và đi tới portal nhận license. Website chỉ quản lý tài khoản mua hàng, thanh toán/license/reset thiết bị; không lưu doanh thu, đơn hàng, khách hàng hay dữ liệu vận hành POS của quán. Ứng dụng không nhận, không lưu mật khẩu khách hàng; email phải được nhà cung cấp xác minh trước khi tạo phiên Commercial.

## Các trang công khai

| Đường dẫn | Nội dung |
|---|---|
| `/` | Giới thiệu Pos local-first, 4 gói và so sánh module nhanh |
| `/pricing` | Giá mua một lần, giá support/update năm sau, bảng so sánh module và giới hạn chi nhánh/thiết bị |
| `/download` | Yêu cầu Windows/WebView2 và cách nhận bản cài kèm file `.bblicense` sau khi thanh toán được xác nhận |
| `/guides/install` | Các bước cài, kích hoạt license, nhập định danh cửa hàng, cấu hình backup và ca thử |
| `/guides/backup` | Chọn thư mục backup, bật lịch, khôi phục sang máy mới và đổi Device ID |
| `/contact` | Thông tin nên gửi cho hỗ trợ và những gì không được chia sẻ |

Trang `/portal` (cần đăng nhập) mô tả 3 bước chọn gói → thanh toán manual → nhận file/key `.bblicense`, và tình trạng triển khai trung thực khi backend license chưa nối.

## Luồng thao tác cho nhân viên hướng dẫn

1. Mở trang Commercial/License Portal và kiểm tra bảng giá local-first trên `/` hoặc `/pricing`.
2. Hướng dẫn khách xem `/download`, `/guides/install` và `/guides/backup` trước khi quyết định gói.
3. Chọn **Đăng nhập / mua license** hoặc đi tới `/account/register`; kiểm tra thông báo tiếng Việt rằng khách hàng sẽ chuyển sang nhà cung cấp danh tính và quay lại hành trình đang làm.
4. Chọn **Tiếp tục đăng ký an toàn**.
5. Khách hàng hoàn tất đăng ký/xác minh email tại nhà cung cấp danh tính.
6. Khi thành công, khách hàng quay lại trang tiếp tục phù hợp hoặc `/portal`, nơi giải thích 3 bước: chọn gói, thanh toán manual, nhận file/key `.bblicense`. Nếu có lỗi, trang **Chưa thể hoàn tất đăng ký** hiển thị mã tra cứu an toàn.

## Tình huống cần kiểm thử thủ công

- **Thành công:** email đã xác minh tạo đúng một tài khoản và quay lại hành trình nội bộ hợp lệ hoặc `/portal`.
- **Liên kết quay lại không hợp lệ:** URL bên ngoài hoặc khu vực chưa cho phép bị từ chối; không tạo phiên.
- **Email chưa xác minh:** hướng dẫn khách xác minh email rồi thử lại; không nói tài khoản có tồn tại hay không.
- **Nhà cung cấp gián đoạn:** thử lại sau; chỉ ghi nhận mã tra cứu, không yêu cầu mã đăng nhập/token.
- **Khả năng truy cập:** dùng bàn phím, trình đọc màn hình, reduced motion, 200% zoom và chiều rộng 320px trở lên.
- **Khởi động lại:** phiên là cookie opaque phía máy chủ; sau restart chỉ coi là hợp lệ nếu kho PostgreSQL và Data Protection key ring còn nguyên.
- **Dọn dẹp:** xóa dữ liệu test trong database test theo quy trình môi trường; không dùng email/PII thật.

## Lưu ý hỗ trợ

Không yêu cầu khách gửi mật khẩu, authorization code, token, ảnh màn hình có email đầy đủ hoặc dữ liệu nhà cung cấp. Chỉ thu thập mã tra cứu hiển thị và thời điểm lỗi qua kênh hỗ trợ được phê duyệt.
