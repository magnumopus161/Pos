# Attendance and scheduling

**Applies to:** app 1.0.0, schema 1 · **Audience:** employees and shop managers · **Last reviewed:** 2026-12-12

## Employee clock-in

1. Open **Nhân sự** and press **Chấm vào**.
2. For a break press **Bắt đầu nghỉ**; press **Kết thúc nghỉ** when you are back.
3. Press **Chấm ra** at the end of the day — an open break must be ended first.
4. If the app restarts, reopen **Nhân sự**; the current working/break state is preserved.

Attendance never opens or closes a cashier shift: a sales shift and an attendance record are separate things.

## For the manager

- Pick a date range to see hours, lateness, order count and the revenue that falls inside the attendance window.
- **Xếp lịch:** choose the employee, start/end dates with the calendar and enter times as 24-hour `HH:mm`. An overnight shift
  needs the correct end date.
- If a schedule overlaps, read the warning and overwrite only with a valid reason.
- **Đổi ca:** pick two schedules belonging to two different employees and enter a reason. If another device already changed the
  data, reload first.
- **Sửa công:** open a completed record, adjust the date/time and enter a reason; the system increments the version and writes an
  audit row.
- **Xuất CSV** exports hours, lateness, orders and revenue only — it is not payroll. Open the file with a UTF-8 capable
  application and reconcile it against the shift and cash reports.
- **Retention:** operate only on a backed-up database. Choose a cutoff and a reason; only completed attendance before the cutoff
  is deleted, and an open record blocks the operation.

## Common errors

- **Đã chấm vào:** finish the open record; a second one is not created.
- **Không có lượt nghỉ đang mở:** reload the page and check the current state.
- **Dữ liệu đã thay đổi:** do not overwrite; reload, read the audit, then repeat the action.
- **Cannot save a schedule:** read the error under the flagged field (employee, date, time or reason), fix that field and retry.
- **Cannot save an attendance correction:** the reason must be 3–300 characters; check the in/out times and the reason field.
- **Overlapping schedule:** verify with the employee before using the overwrite action.
