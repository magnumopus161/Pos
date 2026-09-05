---
id: SPEC-close-shift-revenue-report
companions:
  - stories.md
sources:
  - src/Pos.Core/Authentication.cs
  - src/Pos.Core/Payment.cs
  - src/Pos.Core/Order.cs
  - src/Pos.Data/SqliteAuthenticationStore.cs
  - src/Pos.Data/SqliteOrderStore.cs
  - src/Pos.App/Components/Pages/OpenShift.razor
  - src/Pos.App/Components/Pages/TransactionHistory.razor
---

> **Canonical contract.** This SPEC and the files in `companions:` are the complete contract for implementing, testing, and validating close-shift and shift revenue reporting.

# Kết ca và xem báo cáo doanh thu

## Why

Nhân viên thường bỏ qua bước kết ca, nhưng đây là điểm chủ cửa hàng cần kiểm soát nhất để đối soát tiền mặt, chuyển khoản, thẻ và tổng doanh thu theo ca. Kết ca đúng cách giúp phát hiện nhập sai phương thức thanh toán, thiếu tiền két, giao dịch chưa hoàn tất hoặc thất thoát trước khi dữ liệu bị lẫn sang ca tiếp theo.

## Current-state gap

Ứng dụng hiện có mở ca (`WorkSession`) với ca, ngày kinh doanh và tiền mặt đầu ca, nhưng chưa có trạng thái đóng ca, thời điểm đóng, số tiền mặt thực tế, số tiền mặt hệ thống, chênh lệch, ghi chú lý do, báo cáo ca đã lưu, hoặc luồng bắt buộc kết ca. Lịch sử giao dịch có lọc theo ngày/ca/thu ngân, nhưng chưa cung cấp báo cáo doanh thu đã chốt cho từng ca và chưa khóa ca sau khi kết ca.

## Capabilities

### CAP-1 — Mở màn hình kết ca cho ca hiện tại

- **intent:** Thu ngân truy cập `Kết ca` / `Đóng ca` / `Close Shift` từ menu khi đang có ca mở.
- **success:** Màn hình hiển thị thông tin ca hiện tại gồm thu ngân, vai trò, ngày kinh doanh, tên ca, giờ mở ca, tiền mặt đầu ca và trạng thái chưa đóng. Nếu chưa đăng nhập hoặc chưa mở ca, không cho kết ca và điều hướng theo cổng đăng nhập/mở ca hiện có.

### CAP-2 — Tổng hợp doanh thu trong ca

- **intent:** Hệ thống tự tính số liệu doanh thu và thanh toán thuộc đúng ca đang đóng.
- **success:** Báo cáo hiển thị tối thiểu: tổng đơn hàng đã thanh toán, tổng doanh thu, tổng tiền mặt, tổng chuyển khoản/QR, tổng thẻ, tổng phương thức khác nếu có, số đơn hủy/hoàn tiền nếu dữ liệu đã hỗ trợ, và danh sách giao dịch trong ca để kiểm tra nhanh.

### CAP-3 — Tính tiền mặt hệ thống

- **intent:** Chủ cửa hàng biết số tiền mặt đáng lẽ có trong két cuối ca.
- **success:** `Tiền mặt hệ thống = Tiền mặt đầu ca + tổng thanh toán tiền mặt thành công - tiền hoàn/chi tiền mặt đã ghi nhận` trong phạm vi ca. Tiền thối không được cộng vào doanh thu hoặc tiền mặt hệ thống; chỉ số tiền mặt thực thu/payment amount được tính.

### CAP-4 — Nhập tiền mặt thực tế

- **intent:** Thu ngân đếm tiền trong két và nhập số tiền thực tế trước khi kết ca.
- **success:** Trường `Tiền mặt thực tế` bắt buộc, chỉ nhận số nguyên VND không âm và không vượt giới hạn hợp lý. Khi nhập, hệ thống tính ngay `Chênh lệch = Tiền mặt thực tế - Tiền mặt hệ thống` và hiển thị thiếu/thừa bằng màu/trạng thái rõ ràng.

### CAP-5 — Cảnh báo chênh lệch và kiểm tra giao dịch

- **intent:** Chênh lệch lớn không bị đóng ca một cách vô thức.
- **success:** Nếu chênh lệch khác 0 hoặc vượt ngưỡng cấu hình, giao diện yêu cầu thu ngân kiểm tra lại các giao dịch trong ca và nhập ghi chú lý do trước khi kết ca. Danh sách giao dịch cho phép mở chi tiết đơn, phương thức thanh toán, số tiền và mã tham chiếu để tìm đơn nhập sai.

### CAP-6 — Lưu báo cáo ca khi nhấn kết ca

- **intent:** Sau khi đối soát, hệ thống lưu một bản chốt ca bất biến vào lịch sử.
- **success:** Nhấn `Kết ca` tạo bản ghi close-shift gồm snapshot số liệu hệ thống, tiền mặt thực tế, chênh lệch, ghi chú, người đóng, thời điểm đóng và phiên bản tính toán. Lưu thành công mới chuyển ca sang `Closed`; lỗi lưu không được đăng xuất, xóa session hoặc hiển thị đã kết ca.

### CAP-7 — Khóa ca đã đóng và chuẩn bị ca mới

- **intent:** Dữ liệu bán hàng sau khi kết ca không lẫn vào ca đã chốt.
- **success:** Ca đã đóng không nhận thêm đơn hoặc thanh toán mới. Sau khi đóng ca thành công, phiên làm việc hiện tại không còn được dùng để bán hàng; người dùng phải mở ca mới để tiếp tục bán. Báo cáo đã đóng vẫn xem được dù cấu hình/phương thức thanh toán sau này thay đổi.

### CAP-8 — Xem lịch sử báo cáo doanh thu theo ca

- **intent:** Chủ cửa hàng xem lại báo cáo doanh thu từng ca để đối soát.
- **success:** Màn hình báo cáo/lịch sử cho phép lọc theo ngày kinh doanh, ca, thu ngân và trạng thái mở/đã đóng. Mỗi dòng ca hiển thị tổng doanh thu, tiền mặt hệ thống, tiền mặt thực tế, chênh lệch và trạng thái. Chi tiết ca hiển thị snapshot và danh sách giao dịch cấu thành.

### CAP-9 — Xuất/in báo cáo ca

- **intent:** Cửa hàng có thể lưu hoặc in báo cáo để kiểm quỹ thủ công.
- **success:** Báo cáo ca có thể xuất/in với thông tin cửa hàng, thu ngân, ngày/ca, giờ mở/đóng, tổng doanh thu theo phương thức, tiền mặt đầu ca, tiền mặt hệ thống, tiền mặt thực tế, chênh lệch, ghi chú và chữ ký/ô xác nhận nếu cần.

## Close-shift lifecycle

`Open -> ClosingDraft -> Closed`

- `Open`: ca đang bán hàng và nhận thanh toán.
- `ClosingDraft`: người dùng đang xem/nhập kết ca; số liệu có thể làm mới trước khi lưu.
- `Closed`: báo cáo ca đã được lưu bất biến; không được thêm giao dịch mới vào ca này.
- Chỉ một thao tác đóng thành công được phép cho mỗi `WorkSessionId`; thao tác nhấn lặp phải idempotent hoặc bị từ chối an toàn.

## Revenue calculation rules

- Chỉ tính giao dịch thuộc đúng `WorkSessionId` của ca.
- Chỉ cộng các order/payment line có trạng thái thành công/đã thanh toán theo nguồn dữ liệu thanh toán mới nhất.
- Đơn hủy không tính vào doanh thu; hoàn tiền chỉ trừ nếu mô hình hoàn tiền đã được triển khai và có dữ liệu tiền ra rõ ràng.
- Với đa phương thức, cộng từng payment line vào đúng nhóm: `Cash`, `Transfer/QR`, `Card`, `Other`.
- Tất cả số tiền là số nguyên VND không âm; không dùng binary floating point.
- Snapshot báo cáo đã đóng không được tính lại theo dữ liệu thay đổi sau này, trừ khi có quy trình điều chỉnh/audit riêng được đặc tả sau.

## Domain and persistence contract

Introduce or extend concepts equivalent to:

- `WorkSession`: thêm trạng thái `Open/Closed`, `ClosedAt`, `ClosedByUserId`, và liên kết tới close report mới nhất nếu cần.
- `CloseShiftReport`: ID, work session ID, business date, shift, cashier snapshot, opener/closer, opened/closed timestamps, opening cash, system cash, actual cash, cash difference, total order count, gross/net revenue, totals by payment method, cancelled/refunded counts, note, created timestamp, calculation version.
- `CloseShiftReportLine` or embedded snapshot: danh sách giao dịch/payment summary cấu thành báo cáo, gồm order code, paid time, total, payment method breakdown, cashier/work session and safe reference metadata.

Persistence requirements:

- Đóng ca và lưu báo cáo thực hiện trong một local SQLite transaction.
- Enforce uniqueness: mỗi work session chỉ có một close-shift report thành công.
- Không giữ SQLite transaction khi gọi in/xuất file hoặc thiết bị ngoài.
- Dùng optimistic concurrency hoặc kiểm tra trạng thái trong transaction để tránh hai cửa sổ cùng đóng một ca.
- Báo cáo ca phải đọc được sau migration và không phụ thuộc vào tên vai trò/phương thức hiện tại.

## Authorization

- Xem màn hình kết ca cho ca hiện tại yêu cầu đăng nhập, ca đang mở và quyền bán hàng phù hợp (`Sales.Checkout` hoặc quyền kết ca chuyên biệt nếu được bổ sung).
- Lưu kết ca cho chính ca đang mở của người dùng yêu cầu service-layer authorization; ẩn nút không đủ.
- Xem báo cáo doanh thu/lịch sử ca yêu cầu `Reports.Orders` hoặc quyền báo cáo doanh thu chuyên biệt nếu được bổ sung.
- Quản trị viên có thể xem báo cáo mọi ca; thu ngân chỉ xem/đóng ca của mình trừ khi vai trò được cấp quyền báo cáo rộng hơn.

## UI contract

- Continue using `Unpoly.Blazor.Shadcn`; do not use native HTML controls when a library component exists.
- Preserve the app-wide compact density and flat/no-shadow design.
- Dialog/page kết ca phải dùng cùng visual system với các editor dialog hiện có: nền trắng phẳng, khoảng cách header/body/footer nhất quán, tiêu đề display-font, typography nhỏ gọn, control sand-tinted, border/radius/action sizing nhất quán.
- Màn hình kết ca hiển thị các card số liệu nhỏ gọn: tổng đơn, doanh thu, tiền mặt, chuyển khoản/QR, thẻ, tiền mặt hệ thống, tiền mặt thực tế và chênh lệch.
- Chênh lệch bằng 0 hiển thị trạng thái an toàn; thiếu/thừa hiển thị rõ nhãn `Thiếu`/`Thừa` và số tiền.
- Khi có chênh lệch, ghi chú lý do nằm gần nút xác nhận và thông báo hướng dẫn kiểm tra giao dịch trong ca.
- Tất cả văn bản cashier-facing và owner-facing là tiếng Việt.

## Failure and recovery rules

- **Save failure:** không đánh dấu ca đã đóng, không xóa work session, không in/xuất báo cáo, và hiển thị lỗi có thể thử lại.
- **Double submit:** không tạo hai báo cáo cho cùng ca; nếu ca đã đóng, hiển thị báo cáo đã lưu.
- **New payment while closing:** số liệu phải được làm mới hoặc transaction đóng ca phải phát hiện thay đổi và yêu cầu xác nhận lại.
- **Print/export failure after close:** ca vẫn đã đóng; cho in/xuất lại từ snapshot đã lưu.
- **App restart during closing draft:** ca vẫn mở nếu chưa lưu báo cáo thành công.
- **Clock/date boundary:** ca thuộc `BusinessDate` đã mở, không tự đổi ngày vì đồng hồ qua nửa đêm.

## Constraints

- Must support Windows MAUI/WebView2 and local SQLite operation.
- Kết ca phải hoạt động offline với dữ liệu local.
- Không được đánh dấu ca đã đóng nếu còn payment attempt `Pending` hoặc `Unknown` thuộc ca mà chưa có hướng xử lý/loại trừ rõ ràng.
- Không được cho giao dịch mới ghi vào `WorkSessionId` đã đóng.
- Báo cáo tài chính giữ attribution của cashier, role, work session và thời điểm.

## Non-goals

- Đối soát ngân hàng liên ngân hàng, settlement dashboard hoặc kế toán tổng hợp.
- Quản lý thu/chi ngoài bán hàng, nộp tiền két nhiều lần trong ca hoặc cash drop nâng cao.
- Điều chỉnh báo cáo ca sau khi đã chốt bằng workflow phê duyệt riêng.
- Dự báo doanh thu, biểu đồ phân tích nâng cao hoặc dashboard nhiều chi nhánh.

## Acceptance scenarios

1. Thu ngân có ca mở vào `Kết ca`, hệ thống hiển thị tổng đơn, tổng doanh thu, tiền mặt, chuyển khoản/QR và thẻ của đúng ca.
2. Ca có tiền mặt đầu ca 500.000đ và thanh toán tiền mặt thành công 1.200.000đ; tiền mặt hệ thống là 1.700.000đ, không cộng tiền thối.
3. Nhập tiền mặt thực tế 1.700.000đ thì chênh lệch là 0đ và có thể kết ca không cần ghi chú.
4. Nhập tiền mặt thực tế 1.650.000đ thì hiển thị thiếu 50.000đ; nếu vượt ngưỡng, yêu cầu ghi chú trước khi kết ca.
5. Nhấn `Kết ca` lưu một báo cáo bất biến, chuyển ca sang đã đóng và yêu cầu mở ca mới trước khi bán tiếp.
6. Nhấn `Kết ca` hai lần không tạo hai báo cáo.
7. Nếu có giao dịch mới phát sinh trong khi màn hình kết ca đang mở, hệ thống yêu cầu làm mới/xác nhận lại trước khi đóng.
8. Chủ cửa hàng mở lịch sử báo cáo ca theo ngày và xem lại chi tiết ca đã đóng gồm snapshot doanh thu, tiền mặt thực tế và chênh lệch.
