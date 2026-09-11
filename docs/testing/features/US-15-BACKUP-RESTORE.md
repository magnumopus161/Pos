# US-15 — Sao lưu, phục hồi và xuất dữ liệu

**Capability:** US-15 — Sao lưu, phục hồi và xuất dữ liệu · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
>
> **RETEST REQUIRED — 2026-09-11:** backup manifest giờ kèm metadata tổ chức/chi nhánh/thiết bị; màn hình có cảnh báo backup tắt/chưa chạy/thất bại/quá hạn, preview metadata và xác nhận máy thay thế/clone khi package có Device ID; kết ca sẽ backup nếu lịch đã được cấu hình. Test lại tạo backup, cảnh báo stale/failure, backup sau kết ca, validate manifest, restore sang profile/máy mới, đổi Device ID trên máy thay thế và xác nhận đúng dữ liệu + đúng chi nhánh.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US15-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `/data-protection` cho sao lưu, phục hồi và xuất dữ liệu. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `SettingsManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng mã `UAT-US15-A`, khách `Khách thử 15`, số `0900000015`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước ngắn gọn | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US15-01 | Happy path | Đăng nhập đúng quyền, mở `/data-protection`, chọn thư mục ngoài ổ dữ liệu, bật lịch, chạy backup; mở/kết một ca synthetic. | UI báo thành công; kết ca tạo thêm package khi lịch đã cấu hình; backup có checksum/integrity và metadata tổ chức/chi nhánh/thiết bị; restore có safety backup và rollback. Sau refresh, dữ liệu và tổng liên quan khớp. | RETEST REQUIRED | ____ |
| US15-02 | Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. | NOT RUN | ____ |
| US15-03 | Disabled/unavailable | Tắt lịch backup, thử kết ca; sau đó bật lịch với thư mục không ghi được và thử lại trên dữ liệu synthetic. | Khi tắt lịch, kết ca không tạo package và trang an toàn dữ liệu cảnh báo rõ. Khi backup sau kết ca lỗi, ca vẫn đã kết đúng một lần, UI báo riêng lỗi backup và không báo thành công giả/không tự điều hướng che mất cảnh báo. | RETEST REQUIRED | ____ |
| US15-04 | Permission denial | Dùng tài khoản thiếu `SettingsManage`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. | NOT RUN | ____ |
| US15-05 | Restart/offline | Chọn backup có Device ID trên profile/máy mới; thử tiếp tục khi chưa tick xác nhận, sau đó xác nhận máy thay thế/clone, restore, restart và đổi Device ID/name. | Nút restore bị khóa trước xác nhận; dữ liệu local và metadata chi nhánh phục hồi; máy thay thế có Device ID riêng trước vận hành; pending/unknown không thành success; retry không nhân đôi. | RETEST REQUIRED | ____ |
| US15-06 | Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. | NOT RUN | ____ |

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **backup có checksum/integrity; restore có safety backup và rollback**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewCommercialSafetyTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.