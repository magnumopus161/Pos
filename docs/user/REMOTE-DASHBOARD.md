# Dashboard quản lý từ xa và cloud sync (US-12)

**Áp dụng:** legacy/internal — ứng dụng dashboard đã bị xóa · **Owner:** Product/Operations · **Xác minh:** 2026-09-11

> **ĐÃ XÓA ỨNG DỤNG DASHBOARD — 2026-09-11:** `src/Pos.Cloud` và E2E `WebViewCloudSyncTests` đã bị xóa khỏi repo theo hướng local-first/no-cloud. Tài liệu này chỉ còn mô tả phần client legacy trong app, chỉ hiện khi đặt `POS_ENABLE_LEGACY_CLOUD_SETTINGS=1`, không thuộc gói bán và sẽ bị xóa cùng outbox cloud. Không triển khai, không bán và không quảng cáo dashboard cloud.

## Mục đích và giới hạn

Dashboard cho chủ quán xem từ xa doanh thu hôm nay, số đơn đã thanh toán, số ca đang mở, top món, cảnh báo tồn và thời điểm sync gần nhất. Cloud là bản chiếu **chỉ đọc**; POS local luôn là nguồn dữ liệu chính. Dashboard không cho sửa giá, món, đơn hàng, tồn kho hay cấu hình POS, vì vậy không có conflict ghi hai chiều.

Không có dữ liệu khách hàng, số điện thoại, email, ghi chú đơn, credential, payment secret hoặc raw order được upload. Bản đầu dùng SQLite và phù hợp một instance dịch vụ cloud; chưa chứng nhận triển khai nhiều node/high availability.

## Bật tính năng tại POS

1. Người có quyền `CloudSync.Manage` hoặc `Settings.Manage` mở **Cài đặt → Dashboard từ xa & cloud sync**.
2. Bật **Bật đồng bộ cloud**.
3. Nhập URL HTTPS của dịch vụ, mã cửa hàng, **tên biến môi trường** chứa ingest secret và chu kỳ 15–300 giây.
4. Chọn **Lưu cloud**, sau đó **Đồng bộ ngay** để kiểm tra.
5. Xác nhận badge **Đã đồng bộ**, hàng đợi bằng 0 và thời điểm thành công mới.

Không nhập secret thật vào UI. Khi tắt, app không tạo request cloud. Khi lỗi, sale/checkout/report vẫn hoạt động; hàng đợi SQLite thử lại nền theo backoff. Badge **Đang thử lại** không có nghĩa giao dịch bán thất bại.

## Sử dụng dashboard

Mở URL cloud, đăng nhập bằng tài khoản owner do deployment cấp, chọn mã cửa hàng và kiểm tra trạng thái: **Đang kết nối** (nhận trong 2 phút), **Dữ liệu chậm** (2–15 phút), hoặc **Mất kết nối / dữ liệu cũ**. Không dùng số liệu cũ làm căn cứ đóng ca; đối soát tài chính chính thức vẫn thực hiện trên POS local.

## Hướng dẫn test/UAT và đào tạo

Dùng database/profile thử và dữ liệu không chứa PII:

1. **Happy path:** bật loopback/test cloud, bán một món, trả tiền, sync; dashboard phải tăng doanh thu/số đơn một lần và hiển thị top món.
2. **Validation:** thử HTTP remote, mã cửa hàng ngắn, secret reference có khoảng trắng, chu kỳ 14/301; POS phải từ chối lưu và nêu cách sửa.
3. **Disabled/unavailable:** tắt cloud rồi bán; sau đó bật endpoint không tồn tại và bán tiếp. Cả hai sale phải được lưu local; lỗi chỉ hiện ở trạng thái sync.
4. **Permission:** vai trò không có quyền không được mở Cài đặt hoặc thay đổi cloud; đăng nhập dashboard sai không được xem dữ liệu.
5. **Restart/retry:** để endpoint lỗi, tạo hàng chờ, restart POS, bật lại dịch vụ và sync; hàng chờ phải còn và về 0 sau thành công, không nhân đôi doanh thu.
6. **Privacy:** kiểm tra request/test database cloud chỉ có aggregate allowlist; không dùng production secret trong capture/log.
7. **Responsive/accessibility:** kiểm tra dashboard ở 390px và desktop, bàn phím, focus, heading, độ tương phản, không tràn ngang.
8. **Cleanup:** tắt cloud test, xóa database cloud thử và thu hồi secret test.

Automated evidence: `tests/Pos.Core.Tests/CloudSyncTests.cs` and `tests/Pos.E2E.Tests/TestResults/us12-cloud-sync.trx`. Production hosting, independent security review, native network policy and operational monitoring remain deployment/UAT responsibilities under US-22/US-30.
