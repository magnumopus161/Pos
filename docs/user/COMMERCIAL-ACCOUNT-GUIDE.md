# Hướng dẫn website license Pos

**Applies to:** `src/Pos.Portal.Web` (website độc lập) · **Owner:** Customer Success / Training · **Last verified:** 2026-09-11 · **Evidence:** `dotnet test tests/Pos.Portal.Web.Tests/Pos.Portal.Web.Tests.csproj`, `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --filter PortalPricingTests`, `dotnet build src/Pos.Portal.Web/Pos.Portal.Web.csproj`; checklist thủ công trong [LICENSE-PORTAL-WEBSITE.md](../testing/features/LICENSE-PORTAL-WEBSITE.md).

## Mục đích

Website để **xem bảng giá và mua license** cho Pos local-first. Khách tự tạo đơn, tự thanh toán và tự tải file `.bblicense`; người bán chỉ vào `/admin` khi cần đối soát. Dữ liệu bán hàng của quán luôn nằm trên máy của quán: website không nhận doanh thu, đơn hàng, menu, kho hay khách hàng của quán và không có cloud dashboard.

Website **không có tài khoản đăng nhập**. Khách chỉ cần mã đơn và số điện thoại đã dùng khi mua để tra cứu lại license.

## Các trang

| Đường dẫn | Nội dung |
|---|---|
| `/` | Giới thiệu Pos local-first, 4 gói và so sánh module nhanh |
| `/pricing` | Giá mua một lần, giá support/update năm sau, bảng so sánh module và giới hạn chi nhánh/thiết bị |
| `/download` | Yêu cầu Windows/WebView2 và cách nhận bản cài kèm file `.bblicense` |
| `/guides/install` | Các bước cài, kích hoạt license, nhập định danh cửa hàng, cấu hình backup và ca thử |
| `/guides/backup` | Chọn thư mục backup, bật lịch, khôi phục sang máy mới và đổi Device ID |
| `/contact` | Thông tin nên gửi cho hỗ trợ và những gì không được chia sẻ |
| `/portal` | Mua license: chọn gói → điền thông tin người mua → thanh toán → nhận mã đơn |
| `/don-hang` | Tra cứu đơn bằng mã đơn + số điện thoại, xem trạng thái và tải `.bblicense` |
| `/admin` | **Trang nội bộ người bán**: đối soát thanh toán, xác nhận đã nhận tiền, tải lại license, xem khóa ký công khai và địa chỉ webhook |
| `/health/live` | Kiểm tra host còn sống (dùng cho giám sát triển khai) |

## Luồng thao tác cho khách

1. Vào `/pricing` để chọn gói. Giá do website công bố trong `PortalPlanCatalog`; test `PortalPricingTests` chặn mọi lệch giá so với catalogue trong app.
2. Vào `/portal`, chọn gói và nhập tên người mua, số điện thoại, email (không bắt buộc) và tên quán/tổ chức. Tên quán được ghi vào license làm định danh tổ chức.
3. Bấm **Tiếp tục thanh toán**:
   - Có cổng thanh toán: mở trang thanh toán của ngân hàng/cổng, sau khi chuyển khoản thành công license được phát hành tự động.
   - Không có cổng thanh toán: hiện thông tin chuyển khoản và nội dung chuyển khoản là mã đơn; người bán xác nhận bằng tay ở `/admin`.
4. Lưu **mã đơn** (dạng `POS-XXXXXX`). Vào `/don-hang`, nhập mã đơn + số điện thoại để tải file `lic-POS-XXXXXX.bblicense`.
5. Trong app Pos, vào **Hỗ trợ**, chọn file `.bblicense` và bấm **Kích hoạt**; kiểm tra gói, hạn hỗ trợ/cập nhật và giới hạn chi nhánh/thiết bị hiển thị đúng.
6. Nhắc khách không nhập thông tin thẻ, mật khẩu ngân hàng, mã OTP hay token vào bất kỳ biểu mẫu nào — Pos không bao giờ hỏi những thông tin đó.

License là mua một lần: sau khi hết hạn hỗ trợ/cập nhật, app vẫn bán hàng bình thường.

## Luồng thao tác cho người bán

1. Mở `/admin`, nhập `POS_PORTAL_ADMIN_TOKEN`.
2. Xem danh sách đơn gần đây: mã đơn, gói, người mua, trạng thái, thời điểm tạo/thanh toán.
3. Khi khách đã chuyển khoản, bấm **Xác nhận đã nhận tiền**: license được phát hành ngay và khách tải được ở `/don-hang`.
4. Gửi lại link tải bằng nút **Tải license** trên dòng đơn (đường dẫn chứa token của đơn, chỉ gửi cho đúng người mua).
5. Dòng **Sai số tiền** nghĩa là cổng thanh toán báo số tiền khác giá niêm yết. Đối chiếu báo cáo của cổng thanh toán/ngân hàng rồi xử lý thủ công; không sửa số tiền của đơn.
6. Dùng khối **Khóa ký license** để lấy `POS_LICENSE_PUBLIC_KEY_PEM` cấu hình cho máy khách, và khối **Cấu hình cổng thanh toán** để lấy địa chỉ webhook khai báo với cổng thanh toán.
7. Chuyển máy/thay ổ: khách gửi License ID và Device ID cũ/mới qua kênh hỗ trợ đã cấp; xử lý reset thủ công ở giai đoạn này.

## Tình huống cần kiểm thử thủ công

- **Thành công:** khách xem giá, tạo đơn, thanh toán, tải `.bblicense` và import thành công; giá trên web trùng giá trong app.
- **Nhập liệu/biên:** để trống tên/số điện thoại/tên quán, số điện thoại quá ngắn hoặc quá dài, email sai định dạng — mỗi lỗi hiện ngay dưới đúng ô nhập, không có lỗi chung ở cuối form; gói đắt nhất và rẻ nhất hiển thị đúng module và giới hạn.
- **Không khả dụng:** khi host chưa cấu hình khóa ký/cổng thanh toán, bước mua bị chặn kèm lý do, các trang thông tin vẫn xem được; khi host dừng, trình duyệt chỉ báo lỗi kết nối và app Pos vẫn bán hàng bình thường.
- **Từ chối truy cập:** `/don-hang` chỉ trả thông tin khi đúng mã đơn **và** số điện thoại; `/license/...` chỉ trả file khi đúng token của đơn đã thanh toán; `/admin` đóng khi thiếu/sai mã quản trị.
- **Khởi động lại / offline:** sau khi khởi động lại host, đơn và license đã phát hành vẫn tra cứu và tải được.
- **Lỗi/thử lại:** thanh toán trùng hoặc webhook gửi lại không tạo license thứ hai; sai số tiền bị đánh dấu để xử lý tay; khách chưa nhận được file thì tra cứu `/don-hang` hoặc liên hệ hỗ trợ.
- **Khả năng truy cập:** dùng bàn phím, trình đọc màn hình, reduced motion, 200% zoom và chiều rộng 320px trở lên.
- **Dọn dẹp:** xoá file `.bblicense` và ảnh chụp có dữ liệu khách hàng thật khỏi máy test; không xoá database đơn hàng của website.

## Lưu ý hỗ trợ

Không yêu cầu khách gửi mật khẩu, mã OTP, token, số thẻ hoặc ảnh màn hình có dữ liệu khách hàng thật. Chỉ thu thập mã đơn, thời điểm chuyển khoản, gói muốn mua và định danh cửa hàng local (mã cửa hàng/Device ID) qua kênh hỗ trợ được phê duyệt. Việc vận hành host, khóa ký và đối soát với cổng thanh toán nằm trong [LICENSE-PORTAL-HOSTING.md](../deployment/LICENSE-PORTAL-HOSTING.md).

## Lịch sử

- **2026-09-11:** website trở thành một project độc lập `src/Pos.Portal.Web`; thêm đơn hàng, thanh toán tự động (PayOS) hoặc chuyển khoản có đối soát, phát hành `.bblicense` tự động và trang tra cứu `/don-hang`; `/admin` thay cho quy trình gửi file qua chat.
- Trước 2026-09-11 website là một phần của nền tảng Commercial có PostgreSQL và đăng nhập OIDC. Nền tảng đó đã bị xoá; xem [COMMERCIAL-PLATFORM.md](../deployment/COMMERCIAL-PLATFORM.md) nếu cần gỡ một triển khai cũ.
