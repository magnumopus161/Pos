# US-12 — Dashboard từ xa và cloud sync

**Capability:** US-12 — Dashboard từ xa và cloud sync · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
>
> **LEGACY/INTERNAL — 2026-09-11:** theo spec local-first no-cloud, cloud dashboard/cloud sync không còn nằm trong gói thương mại bán cho khách. UI cấu hình chỉ hiện khi đặt `POS_ENABLE_LEGACY_CLOUD_SETTINGS=1` để regression test nội bộ. Các case dưới đây là legacy/internal và không phải bằng chứng tính năng bán ra.
>
> **ĐÃ XÓA ỨNG DỤNG DASHBOARD — 2026-09-11:** `src/Pos.Cloud` và bộ E2E `WebViewCloudSyncTests` đã bị xóa khỏi repo. Không còn dịch vụ dashboard nào để triển khai; các biến `POS_CLOUD_DATA_DIR`, `POS_CLOUD_STORE_SECRETS_JSON`, `POS_CLOUD_DASHBOARD_USERNAME`/`POS_CLOUD_DASHBOARD_PASSWORD`, `POS_E2E_CLOUD_PATH` đã ngừng dùng. Phần client đồng bộ trong app vẫn tồn tại sau cờ legacy để tương thích cài đặt cũ và sẽ được xóa cùng outbox cloud trong một bản có migration schema. Mọi case cần `Pos.Cloud` bên dưới được đánh `BLOCKED` vì không còn thực hiện được.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US12-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công phần client legacy trên `/settings` khi bật `POS_ENABLE_LEGACY_CLOUD_SETTINGS=1`. Ứng dụng dashboard `Pos.Cloud` đã bị xóa khỏi repo ngày 2026-09-11, nên các case cần dashboard/dịch vụ cloud đều không còn thực hiện được. Ngoài phạm vi: gói thương mại local-first/no-cloud, thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `CloudSyncManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
- **Không còn khả dụng:** bất kỳ bước nào cần build/chạy `src/Pos.Cloud` hoặc trỏ `POS_E2E_CLOUD_PATH` — ứng dụng đó đã bị xóa.
- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng mã `UAT-US12-A`, khách `Khách thử 12`, số `0900000012`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước ngắn gọn | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US12-01 | Happy path | Đăng nhập đúng quyền, mở `/settings và Pos.Cloud`, tạo dữ liệu synthetic và hoàn tất flow chính. | UI báo thành công; outbox retry idempotent chỉ gửi aggregate allowlist, không PII. Sau refresh, dữ liệu và tổng liên quan khớp. | BLOCKED | 2026-09-11: `src/Pos.Cloud` đã bị xóa khỏi repo nên không còn dashboard/ingest service để chạy end-to-end. |
| US12-02 | Invalid/boundary | Bỏ trống field bắt buộc; thử giá trị âm, quá dài, sai format hoặc revision cũ tùy màn hình. | Validation tiếng Việt, không ghi một phần, baseline tài chính/tồn kho không đổi. | NOT RUN | ____ |
| US12-03 | Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. | NOT RUN | ____ |
| US12-04 | Permission denial | Dùng tài khoản thiếu `CloudSyncManage`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. | NOT RUN | ____ |
| US12-05 | Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local phục hồi; pending/unknown không thành success; retry không nhân đôi. | NOT RUN | ____ |
| US12-06 | Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. | BLOCKED | 2026-09-11: không còn service cloud để tạo lỗi/timeout có kiểm soát; chỉ còn test Core cho retry/idempotency. |

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **outbox retry idempotent chỉ gửi aggregate allowlist, không PII**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Dashboard E2E `WebViewCloudSyncTests` đã bị xóa ngày 2026-09-11 cùng `src/Pos.Cloud`; không còn automated E2E cho dashboard.
- Còn lại: `tests/Pos.Core.Tests/CloudSyncTests.cs` cho client legacy (retry, HMAC, privacy allowlist, replay) và `tests/Pos.App.Tests/DesignSystemContractTests.cs` khẳng định dashboard đã bị xóa và card cloud vẫn ẩn mặc định.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Ứng dụng dashboard `src/Pos.Cloud` và E2E tương ứng đã bị xóa ngày 2026-09-11, nên không còn đường triển khai/kiểm chứng dashboard; mọi tuyên bố cũ về dashboard là lịch sử, không phải hiện trạng. Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.