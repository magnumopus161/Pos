# User Stories — In hóa đơn và hoàn tất giao dịch

## US-1 — Hoàn tất giao dịch và tự động in bill

**Là thu ngân,** tôi muốn bill được gửi tự động ngay sau khi thanh toán thành công, **để** giao hóa đơn nhanh mà không cần thao tác bổ sung.

### Acceptance criteria

- Chỉ payment/order đã commit bền vững mới tạo completion event và auto-print job.
- Một order completion tạo tối đa một logical auto-print job bằng idempotency key.
- Với printer khỏe, mục tiêu payment commit đến khi in là 2–5 giây ở p95 trên thiết bị mục tiêu.
- Print failure không rollback `Paid`, không charge lại và không làm mất order.
- Cart chỉ clear sau payment commit; print/invoice là hậu kỳ phục hồi độc lập.
- Kết quả hiển thị riêng trạng thái thanh toán, in bill và HĐĐT.

## US-2 — Bill nhiệt đầy đủ và bất biến

**Là khách hàng,** tôi muốn bill thể hiện đúng cửa hàng, món và cách thanh toán, **để** có chứng từ kiểm tra giao dịch.

### Acceptance criteria

- Snapshot gồm tên/địa chỉ/MST/hotline cửa hàng; mã/thời gian đơn; thu ngân; món, option, combo, ghi chú; số lượng, đơn giá, thành tiền; VAT và tổng.
- Hiển thị từng payment line; tiền mặt có tiền khách đưa/tiền thối; không in secret hoặc dữ liệu thẻ nhạy cảm.
- Footer/lời cảm ơn và QR liên hệ là cấu hình tùy chọn.
- QR liên hệ khác trường và khác nhãn với QR tra cứu HĐĐT.
- Re-render/reprint dùng snapshot tại thời điểm bán; sửa catalog/seller settings không đổi bill cũ.
- Template hỗ trợ giấy 58 và 80 mm, không cắt mất số tiền.

## US-3 — Cấu hình và kiểm tra máy in

**Là quản trị viên,** tôi muốn cấu hình XP-Q805KL hoặc máy ESC/POS tương đương, **để** POS gửi bill đến đúng thiết bị.

### Acceptance criteria

- `Cài đặt > Máy in & hóa đơn` dùng được Windows spooler/RAW, TCP 9100, USB/COM hoặc file preview.
- Cấu hình queue/device/host/port, giấy, encoding, copies, feed/cut, timeout và tự in.
- `In thử` trả trạng thái thành công/thất bại và hướng dẫn driver/kết nối.
- File preview được ghi rõ là development/test, không báo sẵn sàng production.
- Không hard-code XP-Q805KL; profile được xác nhận bằng test print thực tế.
- Cấu hình/test yêu cầu `Settings.Manage` ở cả UI và service.

## US-4 — Phục hồi máy in hết giấy hoặc kẹt giấy

**Là thu ngân,** tôi muốn thấy lỗi in và thử lại an toàn, **để** tiếp tục phục vụ khi máy in gặp sự cố giữa ca.

### Acceptance criteria

- Print job lưu `Queued/Sending/Printed/Failed/Unknown`, attempt, timestamp và safe error.
- Lỗi chắc chắn chưa gửi có thể retry giới hạn; outcome `Unknown` không tự in lại vô hạn.
- Cảnh báo nói rõ đơn đã thanh toán và hướng dẫn kiểm tra giấy, kẹt giấy, nguồn/kết nối.
- App restart khôi phục job chưa terminal mà không tạo auto-print duplicate.
- Không giữ SQLite transaction trong lúc gọi spooler/network/device.
- Lệnh két dùng adapter riêng và không mặc định gắn vào mọi payload in.

## US-5 — In lại hóa đơn từ lịch sử

**Là thu ngân,** tôi muốn tìm đơn vừa thanh toán và in lại, **để** xử lý bill bị hỏng hoặc máy hết giấy.

### Acceptance criteria

- `Lịch sử giao dịch`/chi tiết đơn có `In lại hóa đơn` cho tài khoản có `Receipts.Reprint`.
- Reprint tạo job mới liên kết job gốc, dùng snapshot cũ và không gọi payment provider.
- Bill ghi `BẢN IN LẠI` và số lần in lại.
- Nút bị khóa khi job đang gửi để tránh double-click.
- Thành công/thất bại hiển thị bền vững; toast chỉ bổ sung thông báo thành công.
- Audit lưu order, actor, work session, timestamp và reason `Reprint`.

## US-6 — Thu thập yêu cầu và thông tin HĐĐT

**Là thu ngân,** tôi muốn hỏi và nhập thông tin xuất hóa đơn sau thanh toán, **để** khách nhận HĐĐT đúng thông tin.

### Acceptance criteria

- Buyer flow không chặn auto-print bill nhiệt.
- Form nhận tên đơn vị/người mua, MST, địa chỉ, email và/hoặc số điện thoại tùy provider.
- Validation hiển thị ngay dưới field và không gửi khi dữ liệu bắt buộc sai.
- Mode `Optional`: khách từ chối thì lưu quyết định và không tạo request.
- Mode `Mandatory`: không cung cấp buyer info vẫn tạo request theo quy tắc buyer mặc định/provider; không cho bỏ phát hành chỉ vì khách chọn Không.
- Dữ liệu buyer được snapshot, mask trong danh sách/log và chỉ tài khoản có quyền được xem.

## US-7 — Phát hành HĐĐT idempotent

**Là chủ cửa hàng,** tôi muốn POS phát hành HĐĐT qua provider đã cấu hình, **để** tích hợp quy trình máy tính tiền với hệ thống hóa đơn.

### Acceptance criteria

- `Invoices.Issue` và active work session là bắt buộc cho yêu cầu thủ công; auto mode chạy qua completion service được bảo vệ.
- Một order completion có tối đa một logical invoice request/idempotency key.
- Request snapshot seller, buyer, items, tax, total và payment; mismatch bị chặn trước provider call.
- Adapter hỗ trợ issue và status query; MISA có thể là một adapter, không hard-code.
- Chỉ response xác thực và khớp merchant/reference/amount mới chuyển `Issued`.
- Lưu provider reference, mẫu/ký hiệu/số, thời điểm, trạng thái cơ quan thuế, trạng thái ký nếu áp dụng, mã hoặc lookup URL/QR.
- Không coi chữ ký số trên từng HĐĐT khởi tạo từ máy tính tiền là bắt buộc mặc định; signing mode theo loại hóa đơn/provider thực tế.
- Không lưu credential/private key/secret plaintext trong SQLite hoặc log.

## US-8 — Phục hồi HĐĐT khi mất mạng/provider lỗi

**Là thu ngân hoặc quản trị viên,** tôi muốn kiểm tra lại một yêu cầu chưa rõ, **để** không phát hành trùng hóa đơn.

### Acceptance criteria

- Lifecycle gồm `Queued`, `Submitting`, `Issued`, `Failed`, `Unknown` và chuyển trạng thái monotonic.
- Timeout sau submit là `Unknown`; không tạo request mới trước khi query cùng idempotency/reference.
- Transactional outbox lưu request trước external call; không giữ DB transaction trong lúc gọi provider.
- Restart phục hồi request chưa terminal và tiếp tục query/retry an toàn.
- Provider trả duplicate thì reconcile invoice hiện hữu, không issue lần hai.
- Payment vẫn `Paid` khi provider offline; UI không tuyên bố đã phát hành hoặc đã gửi cơ quan thuế khi chưa có xác nhận.

## US-9 — Gửi và tra cứu HĐĐT cho khách

**Là khách hàng,** tôi muốn nhận HĐĐT qua email/SMS hoặc QR tra cứu, **để** không phải chờ tại quầy.

### Acceptance criteria

- Chỉ gửi sau khi invoice là `Issued` hoặc theo trạng thái provider cho phép.
- Delivery lưu channel, masked destination, status, attempts và timestamp.
- Delivery fail không đổi invoice khỏi `Issued`; `Gửi lại` dùng cùng invoice, không issue mới.
- Nếu provider trả lookup URL/QR hợp lệ, POS hiển thị/in được mà không lộ token ngoài phạm vi cho phép.
- Email/SMS đang gửi không giữ khách tại quầy; trạng thái xem lại được trong lịch sử.
- Contact QR và invoice lookup QR không bị tráo.

## US-10 — Quản lý HĐĐT và tuân thủ vận hành

**Là quản trị viên,** tôi muốn cấu hình, theo dõi và xử lý HĐĐT, **để** vận hành theo nghĩa vụ đã được cơ sở xác nhận.

### Acceptance criteria

- Settings cấu hình `Disabled/Optional/Mandatory`, provider, seller identity, secret reference, signing mode khi áp dụng, mẫu/ký hiệu và delivery.
- Health check phải đạt trước khi báo production issuance sẵn sàng; mode Mandatory lỗi cấu hình có cảnh báo nổi bật.
- `Invoices.Manage` bảo vệ cấu hình kỹ thuật, xem lỗi và nghiệp vụ điều chỉnh/thay thế/hủy được provider hỗ trợ.
- Invoice đã phát hành không bị sửa/xóa; điều chỉnh/thay thế/hủy tạo record liên kết và audit.
- Audit lưu actor, order, action, state transition, reference và safe result; không lưu raw PII/secret.
- UI không tự kết luận nghĩa vụ thuế từ doanh thu; chủ cơ sở xác nhận mode với provider/chuyên gia thuế.
- Nghiệm thu production phải kiểm tra API sandbox, ký số nếu áp dụng, truyền/tiếp nhận cơ quan thuế và tài liệu pháp lý/provider hiện hành.
