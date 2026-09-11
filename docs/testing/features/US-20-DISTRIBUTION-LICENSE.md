# US-20 — Installer, update, rollback và license

**Capability:** US-20 — Installer, update, rollback và license · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: hướng dẫn đã được backfill; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
>
> **Cập nhật 2026-09-11 (nguồn license):** `.bblicense` nay do website license `src/Pos.Portal.Web` phát hành tự động sau khi thanh toán được xác nhận (PayOS webhook hoặc người bán xác nhận ở `/admin`), ký bằng khóa P-256 của người bán. App không đổi định dạng file: chỉ cần `POS_LICENSE_PUBLIC_KEY_PEM` đúng với khóa công khai hiển thị ở `/admin`. Khi test lại, lấy file license từ `/don-hang` (mã đơn + số điện thoại) thay vì file gửi tay; hướng dẫn host/khóa nằm trong [LICENSE-PORTAL-HOSTING.md](../../deployment/LICENSE-PORTAL-HOSTING.md).
>
> **RETEST REQUIRED — 2026-09-11:** license entitlement được mở rộng cho mô hình local-first/no-cloud: customer/organization, modules, store/device limits, supportUntil và perpetual; `/support` giờ hiển thị gói bản quyền, thời hạn hỗ trợ/cập nhật, giới hạn chi nhánh/thiết bị và số module đã cấp. Test lại import license cũ, license mua đứt hết support vẫn bán được, subscription hết hạn/grace bị chặn đúng, hiển thị đúng gói/thời hạn, và backup/support vẫn truy cập khi hết hạn.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US20-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `/support` cho installer, update, rollback và license. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); dùng tài khoản Windows kiểm thử sạch, không có package `BeansAndBills.POS` và không có `%LOCALAPPDATA%\BeansAndBills\POS`. Không chạy rehearsal trên profile cửa hàng thật.
- Hai tài khoản synthetic: một có quyền `SupportDiagnostics / SettingsManage`, một không có quyền; mở ca nếu màn hình yêu cầu.
- Bật/tắt module theo đúng scenario; provider/thiết bị chỉ dùng sandbox, preview, loopback hoặc model đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng mã `UAT-US20-A`, khách `Khách thử 20`, số `0900000020`, số tiền nhỏ và ngày test. Không dùng credential/token thật. Chụp baseline số order, cash, stock, loyalty, invoice và audit trước khi chạy.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước ngắn gọn | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US20-01 | Happy path | Chạy `scripts/test-windows-upgrade.ps1` với old/new MSIX đã ký và full candidate SHA; sau đó đăng nhập đúng quyền và mở `/support`. | Evidence xác nhận profile sạch, đúng SHA/signer/identity/version, old app đã tạo schema thật, candidate báo database/routing ready, backup trước migration giữ sentinel, database/asset còn nguyên và uninstall giữ dữ liệu; UI hiển thị đúng version/channel, gói bản quyền, trạng thái, ngày hết hạn hỗ trợ/cập nhật, giới hạn chi nhánh/thiết bị và số module đã cấp. | RETEST REQUIRED | ____ |
| US20-02 | Invalid/boundary | Thử manifest cùng build, build thấp hơn, checksum sai, package không ký, sai publisher/identity/version hoặc candidate SHA rút gọn. | Tất cả fail closed trước khi cung cấp package để cài; không ghi đè package đã xác minh và không đổi dữ liệu cửa hàng. | NOT RUN | ____ |
| US20-03 | Disabled/unavailable | Tắt feature hoặc ngắt sandbox/loopback có kiểm soát rồi thử lại. | Unavailable rõ ràng, fail closed, không báo thành công giả; counter offline không liên quan vẫn dùng được. | NOT RUN | ____ |
| US20-04 | Permission denial | Dùng tài khoản thiếu `SupportDiagnostics / SettingsManage`; thử navigation và direct route/action. | Link/action bị ẩn hoặc Access denied; không I/O nhạy cảm và không mutation. | NOT RUN | ____ |
| US20-05 | Restart/offline | Lưu trạng thái hợp lệ, restart app/profile; với online flow thì ngắt mạng rồi nối lại. | Dữ liệu local và cached signed entitlement phục hồi; license mua đứt không bị khóa khi hết support; pending/unknown không thành success; retry không nhân đôi. | RETEST REQUIRED | ____ |
| US20-06 | Failure/retry/recovery | Gây lỗi an toàn trước commit hoặc timeout, ghi thông báo rồi retry cùng dữ liệu/key. | Recovery rõ; kết quả đúng một lần, không double cash/order/stock/point/invoice. Escalate trạng thái không xác định. | NOT RUN | ____ |

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **MSIX ký số, stable data, manifest/license ký; update bị chặn khi payment unresolved**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewDistributionTests` với `POS_RUN_WEBVIEW_E2E=1`.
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