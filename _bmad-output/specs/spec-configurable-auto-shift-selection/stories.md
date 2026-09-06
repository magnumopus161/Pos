# User Stories — Tự động chọn ca theo giờ hiện tại và cấu hình ca làm việc

## US-1 — Tự chọn ca khi thu ngân mở ca

**Là thu ngân,** tôi muốn hệ thống tự chọn ca phù hợp với giờ hiện tại, **để** tránh chọn nhầm ca khi bắt đầu bán hàng.

### Acceptance criteria

- Khi người dùng đã đăng nhập và chưa có ca mở, màn hình mở ca tự chọn ca hoạt động chứa giờ hiện tại.
- Hiển thị tên ca được chọn và thông báo `Đã tự chọn ... theo giờ hiện tại`.
- Người dùng vẫn phải nhập tiền mặt đầu ca hợp lệ trước khi mở ca.
- Sau khi mở ca thành công, ca không tự đổi khi thời gian chuyển sang khung giờ khác.

## US-2 — Quản trị viên cấu hình ca làm việc

**Là quản trị viên,** tôi muốn tạo và chỉnh sửa các ca làm việc, **để** hệ thống phù hợp lịch vận hành của cửa hàng.

### Acceptance criteria

- Có màn hình/danh mục cấu hình ca trong khu vực quản trị/cài đặt.
- Mỗi ca gồm mã duy nhất, tên hiển thị, giờ bắt đầu, giờ kết thúc, trạng thái hoạt động và thứ tự hiển thị.
- Tên ca bắt buộc, được trim, và hiển thị bằng tiếng Việt.
- Chỉ người có quyền quản trị phù hợp mới lưu thay đổi.

## US-3 — Ngăn cấu hình ca chồng lấn

**Là chủ cửa hàng,** tôi muốn hệ thống chặn các khung giờ ca chồng nhau, **để** tự chọn ca luôn rõ ràng.

### Acceptance criteria

- Không cho lưu ca hoạt động có khoảng giờ trùng với ca hoạt động khác.
- Cho phép ca qua nửa đêm, ví dụ `22:00–06:00`.
- Không cho lưu ca có thời lượng 0 phút hoặc lớn hơn 24 giờ.
- Lỗi validation hiển thị tiếng Việt và không lưu dữ liệu một phần.

## US-4 — Xử lý thời điểm ngoài ca

**Là thu ngân,** tôi muốn biết khi giờ hiện tại không thuộc ca nào, **để** không mở nhầm ca.

### Acceptance criteria

- Nếu không có ca hoạt động phù hợp, trường ca không được tự chọn.
- Hiển thị cảnh báo `Không có ca phù hợp với giờ hiện tại`.
- Nếu chính sách cho phép, người dùng có thể chọn thủ công; nếu không, yêu cầu quản trị viên xử lý cấu hình.
- Không được tự chọn ca gần nhất hoặc ca đầu danh sách khi không khớp giờ.

## US-5 — Ca qua nửa đêm dùng đúng ngày kinh doanh

**Là kế toán/chủ cửa hàng,** tôi muốn ca đêm được gán đúng ngày kinh doanh, **để** báo cáo doanh thu không bị tách sai ngày.

### Acceptance criteria

- Ca qua nửa đêm được nhận diện trong cấu hình.
- Mặc định, thời điểm sau nửa đêm nhưng thuộc ca đêm vẫn dùng ngày kinh doanh của ngày bắt đầu ca.
- UI mở ca giải thích ngắn gọn khi ngày kinh doanh khác ngày hiện tại.
- Báo cáo/lịch sử lọc theo ngày kinh doanh đã snapshot lúc mở ca.

## US-6 — Snapshot ca không đổi theo cấu hình mới

**Là chủ cửa hàng,** tôi muốn đơn hàng và báo cáo cũ giữ nguyên tên/giờ ca lúc bán, **để** dữ liệu audit không thay đổi sau khi sửa cấu hình.

### Acceptance criteria

- Khi mở ca, work session lưu snapshot mã/tên/khung giờ ca và ngày kinh doanh.
- Đơn hàng và báo cáo kết ca hiển thị theo snapshot của work session.
- Đổi tên, đổi giờ hoặc tạm ngưng ca sau này không làm thay đổi dữ liệu lịch sử.
- Các work session cũ dùng `Ca sáng/Ca chiều/Ca tối` vẫn đọc và lọc được sau migration.

## US-7 — Seed ca mặc định khi nâng cấp

**Là người dùng hiện tại,** tôi muốn app nâng cấp mà không cần cấu hình lại ngay, **để** tiếp tục bán hàng bình thường.

### Acceptance criteria

- Migration tạo các ca mặc định tương đương `Ca sáng`, `Ca chiều`, `Ca tối` nếu chưa có cấu hình.
- Các ca mặc định có mã ổn định, đang hoạt động và không chồng lấn.
- Không xóa hoặc sửa work session/order/report hiện có.
- Sau nâng cấp, mở ca vẫn hoạt động offline.
