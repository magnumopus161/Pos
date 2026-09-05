# User Stories — Xử lý thanh toán đa phương thức

## US-1 — Mở checkout từ đơn đã xác nhận

**Là thu ngân,** tôi muốn chuyển đơn đã kiểm tra sang màn hình thanh toán, **để** chọn cách khách sẽ trả tiền mà không làm thay đổi tổng đơn.

### Acceptance criteria

- Checkout yêu cầu `Sales.Checkout` và một ca làm việc đang mở.
- Tổng tiền và nội dung đơn được snapshot khi bắt đầu payment session.
- Màn hình hiển thị tổng phải trả, đã trả và còn lại.
- Đơn chưa là `Paid` khi chỉ mới mở checkout hoặc chọn phương thức.
- Không sửa nội dung/tổng đơn khi đã có attempt đang `Pending`, `Unknown`, hoặc `Succeeded`.

## US-2 — Thanh toán tiền mặt và tính tiền thối

**Là thu ngân,** tôi muốn nhập tiền khách đưa và thấy tiền thối ngay, **để** trả lại chính xác trước khi hoàn tất.

### Acceptance criteria

- Chỉ nhận số nguyên VND không âm và có giới hạn nhập hợp lý.
- Tiền khách đưa thiếu thì nút xác nhận bị vô hiệu và có thông báo rõ ràng.
- Với tổng 145.000đ và tiền đưa 200.000đ, tiền thối là 55.000đ.
- Xác nhận lưu allocated amount, tendered và change thành một cash payment line thành công.
- Tiền thối không được cộng vào doanh thu.

## US-3 — Tự động và thủ công mở két tiền

**Là thu ngân,** tôi muốn két tự mở sau khoản thanh toán có tiền mặt, **để** lấy tiền thối nhanh chóng.

### Acceptance criteria

- Két chỉ tự mở sau khi order/payment đã lưu thành công và tùy chọn tự mở đang bật.
- Không tự mở cho đơn không có thành phần tiền mặt.
- Lỗi mở két không đảo ngược khoản thanh toán và hiển thị cảnh báo phục hồi.
- `Mở két thủ công` yêu cầu `CashDrawer.Open` và ghi audit event.
- Quản trị viên có thể cấu hình adapter/cổng, bật tự mở và thử mở két trong `Cài đặt > Két tiền`.

## US-4 — Thanh toán QR động

**Là thu ngân,** tôi muốn hiển thị QR đúng số tiền và nhận xác nhận giao dịch, **để** không phải tự đoán khách đã chuyển thành công hay chưa.

### Acceptance criteria

- Chỉ hiển thị provider đã được bật và cấu hình hợp lệ.
- QR chứa đúng merchant/account, VND amount, order reference và expiry.
- QR attempt có idempotency key và provider reference duy nhất.
- Hiển thị trạng thái đang chờ, thành công, thất bại, hết hạn và không rõ.
- Chỉ callback hoặc status query hợp lệ, đã xác thực và khớp amount/reference mới chuyển sang thành công.
- Callback lặp hoặc nhấn lặp không tạo khoản thu thứ hai.
- Timeout không chắc chắn chuyển `Unknown`, hiển thị cảnh báo không thanh toán lại và cho kiểm tra cùng reference.
- Có thể khôi phục attempt đang chờ/không rõ sau khi khởi động lại ứng dụng.

## US-5 — Thanh toán thẻ EDC tích hợp

**Là thu ngân,** tôi muốn POS gửi số tiền sang EDC và nhận kết quả, **để** giảm nhập sai số tiền.

### Acceptance criteria

- POS gửi đúng remaining amount và order reference qua adapter.
- UI hiển thị hướng dẫn chạm/cắm/quẹt thẻ và trạng thái xử lý.
- Approval hoàn tất payment line; decline/cancel không hoàn tất đơn.
- Timeout có khả năng đã thu tiền chuyển `Unknown` và phải truy vấn lại, không tự gửi lệnh mới.
- Chỉ lưu masked PAN, scheme, terminal ID, approval code và reference an toàn; không lưu PAN/PIN/CVV/track data.

## US-6 — Ghi nhận máy EDC độc lập

**Là thu ngân tại cửa hàng dùng EDC không tích hợp,** tôi muốn POS hướng dẫn và ghi nhận kết quả thủ công, **để** lịch sử đơn vẫn phản ánh đúng phương thức thanh toán.

### Acceptance criteria

- Giao diện ghi rõ POS không tự gửi số tiền sang EDC.
- Hiển thị số tiền để thu ngân nhập thủ công trên terminal.
- Chỉ ghi nhận sau khi thu ngân xác nhận terminal báo thành công.
- Lưu `ConfirmationSource = Manual`, người xác nhận, thời điểm và reference/approval code nếu nhập.
- Không mô tả thao tác thủ công là xác nhận tự động.

## US-7 — Chia thanh toán tiền mặt và QR

**Là thu ngân,** tôi muốn nhận một phần tiền mặt và phần còn lại qua QR, **để** đáp ứng khách không trả toàn bộ bằng một phương thức.

### Acceptance criteria

- Cash allocation phải lớn hơn 0 và nhỏ hơn remaining total khi chọn chia thanh toán.
- POS hiển thị cash allocation, tiền khách đưa/tiền thối nếu dùng, và phần QR còn lại.
- QR được tạo đúng bằng `total - succeeded cash amount`.
- Đơn chỉ `Paid` khi cả cash line và QR line đều `Succeeded` và tổng đúng bằng total.
- Không cho overpayment; change nằm riêng khỏi payment amount.
- Thay đổi cash allocation sau khi tạo QR phải hủy/finalize attempt cũ trước khi tạo QR mới.

## US-8 — Chống thu trùng và phục hồi sự cố

**Là chủ cửa hàng,** tôi muốn mọi thao tác thanh toán có tính idempotent và phục hồi được, **để** mất mạng hoặc nhấn lặp không làm khách bị thu hai lần.

### Acceptance criteria

- Idempotency key và provider transaction ID có unique constraint phù hợp.
- Trạng thái provider terminal không bị lùi và callback lặp không tạo mutation tài chính mới.
- Nút gửi bị khóa khi request đang xử lý.
- Không giữ SQLite transaction trong lúc gọi mạng/thiết bị ngoài.
- Save failure không mở két, không in, không clear cart và không báo thành công.
- Print/drawer failure sau save giữ nguyên trạng thái paid và không charge lại.
- Payment session `Pending`/`Unknown` được phục hồi sau restart.

## US-9 — Hóa đơn và lịch sử đa phương thức

**Là thu ngân hoặc quản lý,** tôi muốn xem chi tiết các khoản thanh toán của đơn, **để** kiểm tra tiền mặt, QR, thẻ và giao dịch kết hợp.

### Acceptance criteria

- Hóa đơn snapshot từng payment line, amount, phương thức/provider, reference an toàn, tendered và change.
- Danh sách lịch sử hiển thị nhãn tổng hợp `Tiền mặt`, `QR`, `Thẻ`, hoặc `Kết hợp`.
- Chi tiết đơn hiển thị trạng thái và dữ liệu kiểm toán của từng line/attempt.
- Reprint dùng snapshot đã lưu và không tạo payment attempt mới.
- Đơn cũ được migration thành một synthetic succeeded payment line mà không tính lại tiền lịch sử.

## US-10 — Cấu hình phương thức và tích hợp

**Là quản trị viên,** tôi muốn bật/tắt và cấu hình provider/thiết bị, **để** checkout chỉ cung cấp phương thức thật sự dùng được tại cửa hàng.

### Acceptance criteria

- `Cài đặt > Thanh toán` cấu hình phương thức, QR provider/account và EDC mode.
- `Cài đặt > Két tiền` cấu hình adapter/cổng, tự mở và test.
- Thao tác cấu hình yêu cầu `Settings.Manage` ở UI và service.
- Credential/secret không lưu plaintext trong SQLite hoặc log.
- Phương thức cấu hình thiếu hoặc adapter không khả dụng không được hiển thị như một luồng tự động đang hoạt động.
- Cash và EDC độc lập vẫn dùng offline; QR động/integrated confirmation hiển thị rõ yêu cầu mạng.
