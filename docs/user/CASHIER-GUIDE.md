# Hướng dẫn Thu ngân

**Applies to:** current development build · **Schema:** 1 · **Owner:** Product Operations · **Last verified:** Chưa dry-run độc lập

## Sau bản cập nhật thư viện giao diện (2026-09-28)

Không đổi thao tác thu ngân hoặc cấu hình. Bản build Windows mới lấy thư viện giao diện từ nguồn vendor của dự án, vẫn dùng CSS Tailwind v4. Sau khi cập nhật và mở lại ứng dụng, kiểm tra tìm món/danh mục, thêm vào giỏ, chọn bàn, nhãn và trạng thái nút bị khóa trước khi bán; nếu hiển thị sai thì ngừng thao tác, giữ nguyên dữ liệu và báo quản lý để kiểm tra bộ DLL/CSS/JS cùng phiên bản. Không lặp thanh toán khi chưa xác minh trạng thái đơn. Kiểm thử WebView tự động 3/3 chỉ bao phủ giỏ hàng, nhãn cài đặt, chọn bàn và khởi động lại; kiểm thử thủ công/thiết bị cài đặt chưa chạy. Owner Product Operations, schema 1; xác minh độc lập: chưa.

## Khi nào dùng và quyền

Dành cho **Thu ngân**. Quyền tối thiểu điển hình: `SalesAccess / SalesCheckout`; quản lý phải cấp theo nhiệm vụ, đăng xuất/đăng nhập lại sau khi đổi role. Action bị ẩn hoặc **Không có quyền truy cập** là fail-closed, không phải lỗi cần lách.

## Quy trình chuẩn

Đăng nhập, mở ca, chọn món/khách/bàn, áp dụng ưu đãi được phép, thanh toán, in lại có đánh dấu và đóng ca.

1. Xác nhận đúng người dùng, cửa hàng, ngày nghiệp vụ và ca; không dùng chung tài khoản.
2. Đọc badge/trạng thái trước action. `Pending`, `Unknown`, `Hết món`, `Chưa cấu hình`, `Not certified` và `No-Go` cần xử lý theo nghĩa hiển thị.
3. Thực hiện action một lần, chờ kết quả, rồi xác minh cả UI và dữ liệu/report/audit liên quan.
4. Nếu app restart hoặc mạng mất, mở lại record hiện có; không tạo record thay thế trước khi xác định trạng thái cũ.
5. Cuối công việc, bàn giao trạng thái chưa xong và correlation/order/reference đã che PII.

## Không được làm

Không thu lại khi QR/provider là Pending hoặc Unknown; không void/refund hay override khi thiếu quyền. Không gửi database, token, mật khẩu, SĐT/email thật, endpoint nội bộ hoặc ảnh chưa che cho bên ngoài. Không xóa ledger lịch sử để sửa chênh lệch.

## Lỗi thường gặp và xử lý an toàn

- **Validation:** sửa đúng field được báo; không refresh liên tục hoặc nhập dữ liệu thật để thử.
- **Pending/Unknown:** tra cứu provider/record hiện có; dừng thu hoặc phát hành lại cho tới khi có kết quả xác định.
- **Mất mạng/thiết bị:** kiểm tra nguồn/cáp/media/config đã duyệt, retry đúng một lần; local counter không liên quan vẫn hoạt động.
- **Conflict/record đã đổi:** tải lại, so sánh revision/trạng thái, áp dụng lại thay đổi có chủ đích.
- **Access denied:** liên hệ quản lý; không mượn tài khoản. Gửi support correlation ID và diagnostic đã redaction khi được yêu cầu.

## Bài thực hành và tiêu chí đạt

**Bài tập:** Hoàn tất một đơn tiền mặt và một đơn QR sandbox; xử lý validation và recovery mà số tiền, receipt và báo cáo khớp.

Đạt khi học viên tự hoàn tất flow, giải thích các badge quan trọng, giữ nguyên miền không liên quan, biết stop condition/escalation và không để lộ PII/secret. Người đào tạo ghi kết quả vào [TRAINING-AND-HANDOVER.md](TRAINING-AND-HANDOVER.md).

## Offline, provider và thiết bị

Các flow local tiếp tục khi cloud/provider không dùng được trừ action vốn cần provider. Preview/loopback chỉ chứng minh software path; thiết bị và provider production cần sign-off. Cấu hình xem tại [CONFIGURATION.md](../deployment/CONFIGURATION.md), xử lý sự cố tại [RUNBOOKS.md](../support/RUNBOOKS.md).
