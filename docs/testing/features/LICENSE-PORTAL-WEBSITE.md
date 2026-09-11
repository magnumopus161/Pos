# Manual feature test — License & Purchase Portal website (local-first)

**Capability:** US-L6/US-L7 — public pricing/download/guide pages + customer license portal · **Applies to:** current development build · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: guide này mới được thêm cùng thay đổi portal local-first; checklist bên dưới chưa có kết quả chạy thật.
>
> Portal đã đổi định vị: website chỉ bán license và hướng dẫn cài/backup. Không lưu dữ liệu bán hàng POS, không có dashboard doanh thu.

## Cách dùng checklist

1. Ghi app/commit, môi trường và ngày giờ vào bảng bên dưới.
2. Chạy từng case theo thứ tự; ghi `PASS`, `FAIL`, `BLOCKED` hoặc `NOT RUN`.
3. Khi `FAIL/BLOCKED`, ghi issue và evidence đã che dữ liệu ngay trên dòng đó.

| Build/commit | Môi trường | Database test | Tester | Ngày giờ |
|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ |

## Phạm vi

Các route công khai `/`, `/pricing`, `/download`, `/guides/install`, `/guides/backup`, `/contact` và route yêu cầu đăng nhập `/portal` của `src/Pos.Commercial.Web`. Ngoài phạm vi: đăng ký/xác minh tài khoản (xem `COMMERCIAL-ACCOUNT-REGISTRATION.md`), thanh toán tự động, backend cấp license.

## Điều kiện tiên quyết

- Chạy Commercial Web với database/identity test; không dùng dữ liệu khách hàng thật.
- Trình duyệt hỗ trợ kiểm tra 320px, 390px, 1024px và 1440px; có công cụ axe hoặc tương đương.
- Tài khoản test đã xác minh để mở `/portal`, và một phiên ẩn danh để kiểm tra redirect.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước ngắn gọn | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| LICWEB-01 | Happy path | Mở lần lượt `/`, `/pricing`, `/download`, `/guides/install`, `/guides/backup`, `/contact` ở 1440px. | Mỗi trang có `h1` duy nhất, nội dung local-first rõ, điều hướng tới các trang còn lại; `/pricing` hiển thị đúng 4 gói Mini/Lite/Standard/Pro F&B kèm giá mua một lần và giá support/update năm sau. | NOT RUN | ____ |
| LICWEB-02 | Happy path | Mở `/pricing` và đối chiếu bảng so sánh module với `LicensePlans`. | Mỗi module có/không đúng theo gói; dòng "Cloud dashboard / cloud POS" ghi **Không bắt buộc** cho mọi gói; không có module nào chứa chữ "cloud" trong gói bán. | NOT RUN | ____ |
| LICWEB-03 | Happy path | Đăng nhập tài khoản test rồi mở `/portal`. | Trang mô tả 3 bước chọn gói → thanh toán → nhận `.bblicense`; nêu rõ portal không lưu dữ liệu bán hàng; không hiển thị dữ liệu của tài khoản khác. | NOT RUN | ____ |
| LICWEB-04 | Invalid/boundary | Thu nhỏ về 320px và 390px từng trang; phóng 200% ở 1024px. | Không cuộn ngang; bảng so sánh cuộn trong khung của nó; nút và liên kết vẫn bấm được. | NOT RUN | ____ |
| LICWEB-05 | Disabled/unavailable | Mở `/portal` khi chưa cấu hình backend license hoặc thanh toán. | Trang hiển thị trạng thái triển khai trung thực, không báo đã thanh toán/cấp license; không có nút giả thành công. | NOT RUN | ____ |
| LICWEB-06 | Permission denial | Mở `/portal` trong phiên ẩn danh hoặc phiên chưa xác minh email. | Chuyển tới yêu cầu đăng nhập/xác minh; không render nội dung license hay thông tin tài khoản. | NOT RUN | ____ |
| LICWEB-07 | Failure/recovery | Gây lỗi đăng ký/đăng nhập với provider test (sai state/code) rồi thử lại. | Trang lỗi hiển thị hướng dẫn chung và mã tra cứu an toàn; không lộ token/secret; thử lại không tạo phiên trùng. | NOT RUN | ____ |
| LICWEB-08 | Nội dung an toàn | Tìm trong HTML/asset các chuỗi secret, endpoint nội bộ, localhost, số điện thoại/email thật. | Không có secret, token, endpoint nội bộ hoặc PII thật; chỉ có hướng dẫn liên hệ qua kênh được cấp. | NOT RUN | ____ |
| LICWEB-09 | Accessibility | Điều hướng bằng bàn phím toàn bộ header/nav và các trang; chạy axe. | Thứ tự tab hợp lý, có landmark/skip tới nội dung, không có vi phạm serious/critical; bảng so sánh có caption và header `th` đúng. | NOT RUN | ____ |
| LICWEB-10 | Downstream | Sau khi chạy các case trên, mở lại POS desktop và kiểm tra đăng nhập, ca, đơn gần nhất, báo cáo và backup. | Không có thay đổi ngoài dự kiến; portal không ghi vào database POS; backup/restore desktop vẫn hoạt động. | NOT RUN | ____ |

## Ảnh hưởng liên quan

Portal chỉ được ghi account/order/payment/license/device-reset trong database commercial. Nếu phát hiện bất kỳ dữ liệu POS (đơn, menu, kho, khách hàng) xuất hiện trong portal hoặc log, dừng test, ghi issue và escalation.

## Dọn dẹp

Đăng xuất mọi phiên test, xóa tài khoản/order test theo quy trình, xóa ảnh chụp chứa dữ liệu test và khôi phục cấu hình provider test.

## Automated test mapping

- `tests/Pos.Commercial.Tests/LicensePortalContractTests.cs`: route coverage, library-only form controls, no secret/endpoint strings.
- `tests/Pos.Commercial.Tests/ArchitectureTests.cs`: website chỉ tái sử dụng `Pos.Core` license catalogue, không phụ thuộc `Pos.Data`/`Pos.Cloud`.
- `tests/Pos.Commercial.E2E.Tests/RegistrationJourneyTests.cs`: registration/portal journey với PostgreSQL/Testcontainers.
- `tests/Pos.Core.Tests/DistributionTests.cs`: giá gói, module và policy license dùng bởi trang bảng giá.

## Bằng chứng thủ công

| Test case fail/blocked | Screenshot/log đã redaction | Issue | Retest result |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

Người phê duyệt: ____ · Chữ ký: ____

## Giới hạn đã biết

- Backend cấp license, thanh toán tự động và reset thiết bị vẫn xử lý thủ công; guide này không chứng nhận flow thương mại production.
- Automated contract test chỉ kiểm tra nội dung tĩnh; cần người độc lập xác nhận hiển thị, bàn phím và screen reader.
- Không suy rộng từ preview/loopback hoặc môi trường test sang production.
