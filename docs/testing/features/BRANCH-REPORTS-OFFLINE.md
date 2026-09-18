# Manual feature test — Báo cáo chi nhánh offline (file-based multi-branch)

**Capability:** US-L11 — offline branch report export and HQ aggregation · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: guide mới thêm cùng tính năng báo cáo chi nhánh `.posreport`; checklist chưa có kết quả chạy thật.
>
> Không dùng cloud hoặc đồng bộ realtime. Chi nhánh xuất file, quản lý chuỗi tự chuyển và nhập file.

## Cách dùng checklist

1. Ghi app/commit, môi trường và ngày giờ.
2. Chạy từng case theo thứ tự; ghi `PASS`, `FAIL`, `BLOCKED` hoặc `NOT RUN`.
3. Khi `FAIL/BLOCKED`, ghi issue và evidence đã che dữ liệu ngay trên dòng đó.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Điều kiện tiên quyết

- Database UAT với ít nhất hai định danh chi nhánh khác nhau (hai profile/máy hoặc hai database test), mỗi chi nhánh có vài đơn đã thanh toán trong cùng kỳ.
- Tài khoản có `Reports.Orders` để xuất, và một tài khoản có thêm `Data.ImportManage` để tổng hợp.
- Trang **Cài đặt → Định danh cửa hàng local** đã nhập tổ chức/chi nhánh/thiết bị.
- Không dùng dữ liệu khách hàng thật; không đính file báo cáo thật lên kênh công khai.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước ngắn gọn | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| BR-01 | Happy path — export | Chi nhánh A: mở `/branch-reports`, chọn kỳ có đơn, chọn thư mục lưu, bấm **Xuất báo cáo kỳ**. | Tạo file `.posreport` trong thư mục đã chọn; tên file chứa store key và kỳ; UI báo đường dẫn; mở file thấy đủ định danh tổ chức/chi nhánh/thiết bị, doanh thu gộp/thuần, số đơn, VAT, thanh toán, sổ quỹ, top món. | NOT RUN | ____ |
| BR-02 | Happy path — aggregate | Quản lý: mở `/branch-reports`, chọn file chi nhánh A và B, bấm **Tổng hợp**. | Hiện tổng chi nhánh, doanh thu gộp/thuần, số đơn, VAT; bảng theo chi nhánh đúng số liệu từng file; top món toàn chuỗi cộng đúng. | NOT RUN | ____ |
| BR-03 | Boundary — kỳ và số lượng file | Chọn kỳ 1 ngày, kỳ dài, kỳ đảo ngược ngày, và chọn nhiều file cùng lúc. | Kỳ không hợp lệ bị chặn với thông báo rõ; kỳ hợp lệ xuất đúng; chọn nhiều file hoạt động và hiển thị danh sách đã chọn. | NOT RUN | ____ |
| BR-04 | Invalid — checksum | Sửa một số tiền trong file `.posreport` bằng trình soạn thảo rồi nhập lại cùng các file hợp lệ. | File bị sửa bị từ chối với lý do checksum không khớp; không ảnh hưởng số liệu của các file hợp lệ còn lại. | NOT RUN | ____ |
| BR-05 | Invalid — file/schema | Nhập file JSON sai định dạng, file thiếu trường, file rỗng, file > 8 MB và file không tồn tại. | Mỗi trường hợp bị từ chối với thông báo tiếng Việt tương ứng; UI liệt kê file lỗi và vẫn hiển thị tổng hợp từ các file hợp lệ. | NOT RUN | ____ |
| BR-06 | Duplicate handling | Nhập cùng một file hai lần trong một lần tổng hợp và nhập lại ở lần sau. | Export ID trùng bị bỏ qua, doanh thu không bị cộng hai lần; UI báo số file trùng đã bỏ qua. | NOT RUN | ____ |
| BR-07 | Permission denial | Đăng nhập tài khoản chỉ có `Reports.Orders`: mở `/branch-reports` và thử tổng hợp. | Trang mở được cho export; khu vực tổng hợp hiển thị yêu cầu quyền nhập liệu; gọi tổng hợp bị chặn. Tài khoản thiếu `Reports.Orders` không vào được `/branch-reports`. | NOT RUN | ____ |
| BR-08 | Restart/offline | Xuất file khi không có mạng, restart app, rồi nhập lại file. | Export/import vẫn hoạt động hoàn toàn offline; file còn nguyên sau restart; không có request cloud nào phát sinh. | NOT RUN | ____ |
| BR-09 | Downstream | Sau khi xuất/nhập, kiểm tra báo cáo doanh thu hôm nay, sổ quỹ và lịch sử giao dịch của từng chi nhánh. | Không có thay đổi ngoài dự kiến; không tạo order/ledger mới; backup/restore vẫn hoạt động. | NOT RUN | ____ |

## Ảnh hưởng liên quan

Báo cáo chi nhánh chỉ đọc dữ liệu đã thanh toán và sổ quỹ; không được sửa order, không tạo ledger. Nếu thấy tổng hợp lệch với báo cáo tại chi nhánh, dừng test, giữ file gốc kèm app/schema/commit và escalation.

## Dọn dẹp

Xóa file `.posreport` test khỏi thư mục dùng chung, xóa thư mục tạm import, đóng ca test và xác minh database integrity.

## Automated test mapping

- `tests/Pos.Core.Tests/BranchReportTests.cs`: round-trip, tamper detection, aggregation, duplicate export ID, missing/invalid file, cash summary, permission wrapper.
- `tests/Pos.App.Tests/DesignSystemContractTests.cs`: trang dùng `PosPageHeader`/page shell, `PosDatePicker`, `FileInput`, quyền và không có native date/select.
- `tests/Pos.App.Tests/AccessibilityAuditTests.cs`: static accessibility audit cho surface `branch reports`.

## Bằng chứng thủ công

| Test case fail/blocked | Screenshot/log đã redaction | Issue | Retest result |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

Người phê duyệt: ____ · Chữ ký: ____

## Giới hạn đã biết

- Báo cáo hiện tổng hợp một dòng VAT theo tỷ lệ suy ra từ tổng doanh thu; nếu quán dùng nhiều mức VAT trong cùng kỳ, cần bổ sung breakdown trước khi dùng cho kê khai.
- Không có đồng bộ realtime, không phát hiện chi nhánh thiếu file; quản lý chuỗi phải đối chiếu danh sách chi nhánh thủ công.
- Chưa có dry-run độc lập trên máy/profile/database sạch cho flow báo cáo chi nhánh.
