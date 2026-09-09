# US-29 — Chấm công, lịch làm và hiệu suất nhân sự

**Status:** Done  
**Applies to:** Beans & Bills schema/app build ngày 2026-09-09

## Phạm vi đã triển khai

- Attendance độc lập hoàn toàn với `WorkSession` thu ngân: chấm vào, bắt đầu/kết thúc nghỉ và chấm ra theo tài khoản đăng nhập; một người chỉ có một lượt đang mở.
- SQLite offline-first lưu giờ công, break, device ID, version và updated time. Khởi động lại giữ nguyên lượt đang làm/nghỉ.
- Sửa công yêu cầu `AttendanceManage`, lý do 3–300 ký tự và expected version; stale write bị từ chối và mọi sửa đổi có audit actor/thời gian/lý do.
- Lịch làm hỗ trợ thời điểm tuyệt đối và ca qua đêm tối đa 24 giờ. Tạo/cập nhật, ghi đè trùng và đổi ca đều được kiểm tra overlap, version và audit trong transaction.
- Báo cáo theo khoảng tối đa 366 ngày tách giờ làm, phút đi muộn, số đơn và doanh thu paid trong đúng attendance interval. Không tính hoặc suy diễn lương.
- CSV nhân sự yêu cầu riêng `WorkforceExport`. Retention chỉ xóa attendance đã hoàn tất trước cutoff; không xóa lượt đang mở và giữ audit tổng hợp.
- UI `/workforce` dùng component design system, có chấm công cá nhân, lịch, sửa công, đổi ca, báo cáo, export, retention, empty/error/status và audit.
- Permission riêng: `Workforce.Attendance.Clock`, `.View`, `.Manage`, `Workforce.Schedule.Manage`, `Workforce.Export`. Migration cấp Clock cho vai trò bán hàng; quyền quản lý cho full-admin/SettingsManage đủ điều kiện mà không mở rộng custom role khác.

## Chính sách offline và conflict trước multi-branch sync

- Thiết bị tạo stable UUID, lưu `DeviceId`, `Version`, `UpdatedAt`; mutation quản lý bắt buộc expected version.
- Trùng version nhưng khác nội dung là conflict, không dùng last-write-wins. Người quản lý phải tải lại, đối chiếu audit và áp dụng lại với lý do.
- Đổi ca cập nhật hai lịch trong một transaction; nếu một version đã đổi thì toàn bộ swap rollback.
- Khi bổ sung cloud/multi-branch, server phải dùng `(Id, Version, DeviceId)` và giữ conflict queue; không được tự hợp nhất attendance, correction hoặc overlap override.

## Bằng chứng

- `WorkforceTests`: clock/break/out, restart persistence, authorization, reasoned correction, stale version, overnight overlap, audited override, atomic swap, retention, export privacy và attribution giờ/muộn/đơn/doanh thu.
- Full Core: **304/304 passed**; full App: **79/79 passed**.
- `us29-workforce-quality-final.trx`: real Windows MAUI WebView clock → break → restart → resume → out, tạo lịch, sửa công có lý do, persistence sau restart và page-quality/axe ở 320/390/1024/1440: **5/5 passed**, không skip.
- `us29-navigation-final.trx`: **5/5 passed**, không skip. Pos.App/E2E build: **0 warning / 0 error**.

## Giới hạn

- Chưa có payroll/rate/overtime policy và UI không đưa ra số lương.
- Chưa có cloud sync; conflict contract ở trên là điều kiện bắt buộc cho triển khai multi-branch tương lai.
