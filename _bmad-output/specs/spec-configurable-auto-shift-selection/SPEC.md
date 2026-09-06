---
id: SPEC-configurable-auto-shift-selection
companions:
  - stories.md
sources:
  - src/Pos.Core/Authentication.cs
  - src/Pos.Data/SqliteAuthenticationStore.cs
  - src/Pos.App/Components/Pages/OpenShift.razor
  - src/Pos.App/Components/Pages/Settings.razor
  - src/Pos.App/Components/AppRouteView.razor
---

> **Canonical contract.** This SPEC and the files in `companions:` are the complete contract for implementing, testing, and validating configurable automatic shift selection.

# Tự động chọn ca theo giờ hiện tại và cấu hình ca làm việc

## Why

Cửa hàng có giờ ca khác nhau theo mô hình vận hành. Việc bắt thu ngân tự chọn `Ca sáng`, `Ca chiều`, `Ca tối` dễ gây sai sót, làm doanh thu và báo cáo ca bị gán nhầm. Hệ thống cần tự đề xuất/chọn đúng ca khi mở ứng dụng dựa trên giờ hiện tại, đồng thời cho quản trị viên cấu hình khung giờ ca phù hợp với cửa hàng.

## Current-state gap

Ứng dụng hiện yêu cầu người dùng mở ca trước khi vào màn hình bán hàng và ca đang là tập giá trị đóng (`Morning`, `Afternoon`, `Evening`). Màn hình mở ca cho phép chọn ca thủ công nhưng chưa có cấu hình giờ bắt đầu/kết thúc, chưa tự chọn ca theo đồng hồ hệ thống, chưa xử lý ca qua nửa đêm, chưa có quy tắc khi ngoài giờ ca hoặc cấu hình bị chồng lấn, và báo cáo/lọc ca vẫn phụ thuộc nhãn ca cố định.

## Capabilities

### CAP-1 — Cấu hình danh sách ca làm việc

- **intent:** Quản trị viên thiết lập các ca vận hành thực tế của cửa hàng.
- **success:** Màn hình quản trị/cài đặt cho phép xem, tạo, sửa, kích hoạt/tạm ngưng và sắp xếp các ca làm việc. Mỗi ca có ID bất biến, tên hiển thị tiếng Việt, mã ngắn duy nhất, giờ bắt đầu, giờ kết thúc, trạng thái hoạt động, thứ tự hiển thị và tùy chọn ghi chú.

### CAP-2 — Cấu hình giờ ca hợp lệ

- **intent:** Hệ thống chỉ nhận lịch ca rõ ràng để tự chọn an toàn.
- **success:** Giờ bắt đầu/kết thúc dùng giờ địa phương của máy POS, độ chính xác tới phút. Ca có thể qua nửa đêm, ví dụ `22:00–06:00`. Ca không được có thời lượng 0 phút, không vượt 24 giờ, và các ca đang hoạt động không được chồng lấn nhau trong cùng một lịch hiệu lực.

### CAP-3 — Tự chọn ca khi mở ca

- **intent:** Khi thu ngân đăng nhập/mở ứng dụng, ca phù hợp với giờ hiện tại được chọn sẵn.
- **success:** Khi người dùng tới màn hình mở ca và chưa có `WorkSession` mở, hệ thống đọc cấu hình ca đang hoạt động và tự chọn ca chứa `DateTimeOffset.Now` theo giờ địa phương. Trường ca hiển thị rõ `Đã tự chọn theo giờ hiện tại` và vẫn cho người có quyền phù hợp đổi thủ công nếu chính sách cho phép.

### CAP-4 — Không tự đổi ca đang mở

- **intent:** Ca đã mở là snapshot kế toán/audit và không bị thay đổi do đồng hồ chạy qua khung giờ khác.
- **success:** Sau khi `WorkSession` được tạo, ca, tên ca, mã ca, giờ mở, ngày kinh doanh và tiền đầu ca không tự thay đổi cho tới khi kết ca/đăng xuất. Mở lại app trong cùng tiến trình hoặc điều hướng không tự chuyển ca đang mở.

### CAP-5 — Xử lý ngoài giờ ca

- **intent:** Khi giờ hiện tại không thuộc ca nào, thu ngân không bị gán nhầm ca.
- **success:** Nếu không có ca hoạt động phù hợp, màn hình mở ca không chọn mặc định, hiển thị cảnh báo tiếng Việt `Không có ca phù hợp với giờ hiện tại`, và yêu cầu chọn thủ công hoặc liên hệ quản trị viên tùy chính sách cấu hình.

### CAP-6 — Xử lý ca qua nửa đêm và ngày kinh doanh

- **intent:** Ca đêm không làm sai ngày kinh doanh/báo cáo.
- **success:** Ca qua nửa đêm có quy tắc ngày kinh doanh rõ ràng: mặc định ngày kinh doanh là ngày bắt đầu ca. Ví dụ ca `22:00–06:00` mở lúc `01:00` ngày 07/09 được gán ngày kinh doanh 06/09, trừ khi cấu hình ca chỉ định chính sách khác.

### CAP-7 — Seed cấu hình mặc định an toàn

- **intent:** Cơ sở dữ liệu hiện tại tiếp tục chạy sau migration.
- **success:** Khi nâng cấp, hệ thống tạo cấu hình mặc định tương đương ca hiện có: `Ca sáng`, `Ca chiều`, `Ca tối` với mã ổn định và khung giờ không chồng lấn. Work session/order/báo cáo lịch sử vẫn đọc được với dữ liệu ca cũ.

### CAP-8 — Dùng snapshot ca trong bán hàng và báo cáo

- **intent:** Đổi tên/giờ ca sau này không làm thay đổi dữ liệu lịch sử.
- **success:** Khi mở ca, `WorkSession` lưu snapshot ID, mã, tên, giờ bắt đầu/kết thúc và ngày kinh doanh được tính. Đơn hàng, kết ca, lịch sử giao dịch và báo cáo doanh thu hiển thị theo snapshot ca của `WorkSession`, không tính lại theo cấu hình hiện tại.

### CAP-9 — Quyền quản trị ca làm việc

- **intent:** Chỉ người có quyền quản trị mới thay đổi cấu hình ca.
- **success:** Tạo/sửa/kích hoạt/tạm ngưng/sắp xếp ca yêu cầu quyền quản trị phù hợp, ưu tiên dùng `Settings.Manage` nếu chưa bổ sung claim chuyên biệt. UI ẩn điều khiển không đủ quyền nhưng service vẫn kiểm tra fail-closed.

## Auto-selection rules

- Dùng đồng hồ local của máy POS tại thời điểm hiển thị màn hình mở ca hoặc khi nhấn làm mới đề xuất.
- Chỉ xét ca `Active`.
- Một thời điểm chỉ được khớp tối đa một ca hoạt động; validation cấu hình phải ngăn chồng lấn.
- Biên thời gian là `[Start, End)`: bao gồm phút bắt đầu, loại trừ phút kết thúc.
- Với ca qua nửa đêm, khoảng thời gian hợp lệ là từ `Start` hôm trước tới `End` hôm sau.
- Nếu có thay đổi cấu hình trong khi người dùng đang ở màn hình mở ca, đề xuất chỉ đổi khi người dùng tải lại/làm mới, không âm thầm đổi trường đã sửa.
- Nếu người dùng chọn thủ công khác với ca tự đề xuất, UI phải đánh dấu rõ `Chọn thủ công` để tránh nhầm lẫn.

## Domain and persistence contract

Introduce or extend concepts equivalent to:

- `WorkShiftTemplate`: ID, code, display name, start time, end time, active flag, display order, business-date policy, created/updated metadata.
- `WorkShiftSelection`: selected template ID/code/name, source (`Automatic`/`Manual`), matched-at timestamp, local clock date/time, calculated business date.
- `WorkSession`: persist shift template snapshot fields while keeping backward compatibility with existing `WorkShift` values and historical rows.

Persistence requirements:

- Store shift templates in local SQLite and operate fully offline.
- Enforce unique normalized shift code and non-empty trimmed display name.
- Validate active-shift overlaps transactionally when saving a template.
- Keep a durable migration from the fixed enum shifts to configurable templates.
- Do not mutate existing orders, close-shift reports, or work-session history during migration.

## UI contract

- Continue using `Unpoly.Blazor.Shadcn`; do not introduce native controls where library components exist.
- Preserve compact, flat, no-shadow visual style.
- Shift configuration editor uses the same shared dialog/editor visual system as product add/edit dialogs.
- Opening shift screen keeps the existing opening-cash validation and adds a compact auto-selection status line.
- Vietnamese copy examples:
  - `Đã tự chọn Ca sáng theo giờ hiện tại 08:15.`
  - `Không có ca phù hợp với giờ hiện tại. Vui lòng chọn ca hoặc liên hệ quản trị viên.`
  - `Ca này qua ngày mới; ngày kinh doanh được tính là ngày bắt đầu ca.`

## Authorization

- Viewing configured shifts for shift opening is allowed to authenticated users who can open a shift.
- Managing shift templates requires `Settings.Manage` or a future dedicated `Shifts.Manage` permission.
- Manual override of the auto-selected shift may be allowed for normal cashiers only if store policy enables it; otherwise require a manager/admin permission.
- Authorization must be enforced in service/domain layer, not only Razor markup.

## Validation scenarios

1. Fresh database seeds default active shifts and auto-selects the expected shift for the current time.
2. Admin creates a custom `Ca trưa 10:00–14:00`; opening shift at 11:30 auto-selects `Ca trưa`.
3. Admin cannot save two active shifts that overlap.
4. Inactive shifts are ignored by auto-selection.
5. A shift crossing midnight maps `01:00` to the previous business date under the default policy.
6. If current time matches no active shift, no shift is selected and the user receives a Vietnamese warning.
7. Opening a work session snapshots shift template details; later renaming the shift does not change historical orders/reports.
8. A cashier without management permission cannot modify shift templates through UI or services.
9. Existing historical work sessions using fixed enum shifts remain readable after migration.

## Out of scope

- Cloud synchronization of shift templates.
- Employee scheduling/rosters and attendance tracking.
- Payroll calculation.
- Automatically closing an existing open shift when the clock enters another configured shift.

## Success signal

When a cashier opens the app and reaches the shift-opening gate, the correct configured shift is already selected based on the current local time. Administrators can maintain the store's shift schedule offline, and all sales/reporting data remains audit-safe through immutable work-session shift snapshots.
