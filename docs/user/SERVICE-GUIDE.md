
> **LAN cash prototype note — 2026-09-30:** On a LAN Client, cash checkout is available only after a bill is locked and shows `Đang thanh toán`. Enter the cash tendered; the server, not the client, calculates total and change. If the result is unknown, stop and use **Kiểm tra kết quả thanh toán** for the same intent; do not collect again or change the tender until a manager/server reconciliation is complete. Printing, drawer, QR, EDC, split and refund are not part of this LAN slice. Manual UAT remains RETEST REQUIRED.
> **2026-10-03 — Kiểm tra lại điều hướng multi-device:** Sau cập nhật router, QA cần kiểm tra chuyển nhanh trang hợp lệ/bị từ chối, đóng ca/thu hồi quyền từ Server, logout/login lại, Server mất kết nối và restart. Client không được mở nhầm trang nghiệp vụ local; nếu có lỗi Blazor, dừng thao tác, giữ nguyên profile/lệnh đang Unknown và gọi hỗ trợ, không tạo bill hoặc thu tiền lần hai để vượt lỗi. Hướng dẫn thao tác nghiệp vụ hiện có: **No impact**; chưa được đào tạo workflow prototype riêng thành sản phẩm hoàn tất. Manual US00/01/02/25/33/34 RETEST REQUIRED; [ma trận kiểm thử](../testing/LAN-INTERACTION-REGRESSION.md). Owner Product Operations/QA.

# Hướng dẫn Nhân viên phục vụ

## Điều hướng màn hình nhỏ — Development 2026-10-04

Dưới 768px, chọn tab ở thanh dưới để đổi nhanh chức năng. Chọn **Chức năng** để xem tất cả ô được phép, tài khoản/ca và **Đăng xuất**; không dùng hamburger/drawer nữa. Dưới 360px lưới có hai cột; từ 360px tới 767px có ba cột. Mở rộng từ 768px dùng thanh bên; màn hình Chức năng sẽ về trang được phép. Tài khoản ít quyền có ít tab; LAN Client hiện chỉ có Bán hàng và Chức năng, không phải toàn bộ parity nghiệp vụ Server đã hoàn tất.

Bản cập nhật kiểu chữ ngày 2026-10-10 (Manrope đi kèm, tiêu đề thống nhất 20px) không đổi quy trình món/bill/bếp/thu tiền, cấu hình, dữ liệu hay bản sao lưu. Không dùng đổi tab để vượt quyền hoặc lặp thao tác chưa rõ kết quả. Nếu tiêu đề/active tab lệch trang, giữ profile và báo hỗ trợ. Windows WebView và bộ physical Android tự động hiện tại đã kiểm thử (6 ca, 1 ca cần máy thứ hai, gồm FieldError/held-touch); UAT độc lập, TalkBack, bàn phím mềm, safe-area và đào tạo vẫn cần xác minh; US00/01/02/33/34 navigation **RETEST REQUIRED**. [Bằng chứng và hạn chế](../testing/MOBILE-NAVIGATION-E2E.md).

**Applies to:** current development build · **Schema:** 1 · **Owner:** Product Operations · **Last verified:** Chưa dry-run độc lập

## Khi nào dùng và quyền

Dành cho **Nhân viên phục vụ**. Quyền tối thiểu điển hình: `SalesAccess / WaiterAccess`; quản lý phải cấp theo nhiệm vụ, đăng xuất/đăng nhập lại sau khi đổi role. Action bị ẩn hoặc **Không có quyền truy cập** là fail-closed, không phải lỗi cần lách.

## Quy trình chuẩn

Mở bill theo bàn, ghi option/note, gửi bếp, theo dõi Ready/Served, chuyển bàn hoặc dùng mobile waiter đã pair.

1. Xác nhận đúng người dùng, cửa hàng, ngày nghiệp vụ và ca; không dùng chung tài khoản.
2. Đọc badge/trạng thái trước action. `Pending`, `Unknown`, `Hết món`, `Chưa cấu hình`, `Not certified` và `No-Go` cần xử lý theo nghĩa hiển thị.
3. Thực hiện action một lần, chờ kết quả, rồi xác minh cả UI và dữ liệu/report/audit liên quan.
4. Nếu app restart hoặc mạng mất, mở lại record hiện có; không tạo record thay thế trước khi xác định trạng thái cũ.
5. Cuối công việc, bàn giao trạng thái chưa xong và correlation/order/reference đã che PII.

## Không được làm

Không sửa bill đang thanh toán, không dùng token khách thay cho đăng nhập nhân viên, không bỏ qua revision conflict. Không gửi database, token, mật khẩu, SĐT/email thật, endpoint nội bộ hoặc ảnh chưa che cho bên ngoài. Không xóa ledger lịch sử để sửa chênh lệch.

## Lỗi thường gặp và xử lý an toàn

- **Validation:** sửa đúng field được báo; không refresh liên tục hoặc nhập dữ liệu thật để thử.
- **Pending/Unknown:** tra cứu provider/record hiện có; dừng thu hoặc phát hành lại cho tới khi có kết quả xác định.
- **Mất mạng/thiết bị:** kiểm tra nguồn/cáp/media/config đã duyệt, retry đúng một lần; local counter không liên quan vẫn hoạt động.
- **Conflict/record đã đổi:** tải lại, so sánh revision/trạng thái, áp dụng lại thay đổi có chủ đích.
- **Access denied:** liên hệ quản lý; không mượn tài khoản. Gửi support correlation ID và diagnostic đã redaction khi được yêu cầu.

## Bài thực hành và tiêu chí đạt

**Bài tập:** Tạo bill bàn, gửi bếp, xử lý một conflict và bàn giao đúng trạng thái không nhân đôi món.

Đạt khi học viên tự hoàn tất flow, giải thích các badge quan trọng, giữ nguyên miền không liên quan, biết stop condition/escalation và không để lộ PII/secret. Người đào tạo ghi kết quả vào [TRAINING-AND-HANDOVER.md](TRAINING-AND-HANDOVER.md).

## Offline, provider và thiết bị

Các flow local tiếp tục khi cloud/provider không dùng được trừ action vốn cần provider. Preview/loopback chỉ chứng minh software path; thiết bị và provider production cần sign-off. Cấu hình xem tại [CONFIGURATION.md](../deployment/CONFIGURATION.md), xử lý sự cố tại [RUNBOOKS.md](../support/RUNBOOKS.md).
