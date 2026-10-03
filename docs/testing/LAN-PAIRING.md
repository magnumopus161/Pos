# LAN device pairing — discovery, OTP and QR

Owner: Development / Product QA · 2026-10-03 · Protocol 2 · **IN DEVELOPMENT / RETEST REQUIRED**

## Operator flow (Vietnamese UI)

1. **Server:** đăng nhập quản trị → Cài đặt → *Ghép máy Client* → **Tạo mã ghép máy**. Mã 6 số và QR chỉ hiển thị trên máy chủ, hết hạn sau 2 phút và chỉ dùng được một lần.
2. **Client:** mở ứng dụng lần đầu → màn hình riêng **Kết nối cửa hàng** (không có ô tên đăng nhập/mật khẩu). Ứng dụng tự tìm máy chủ trong cùng mạng; chọn đúng máy chủ rồi nhập mã 6 số, hoặc quét QR.
3. Sau khi ghép thành công Client lưu kết nối (endpoint + dấu vân tay chứng chỉ, không phải bí mật) và chuyển sang màn hình **Đăng nhập** bằng tài khoản POS. Các lần mở sau đi thẳng tới đăng nhập.

Nhập hash chứng chỉ bằng tay không còn là luồng chính. Nhập địa chỉ máy chủ vẫn là phương án dự phòng khi mạng chặn tự tìm.

## Security model

- Discovery (UDP 45873, private IPv4 only) là gợi ý không tin cậy; nó không cấu hình, không xác thực, không chứa mã.
- Mã 6 số **không bao giờ được gửi lên mạng**. Hai bên chứng minh cùng biết mã bằng SRP-6a (BouncyCastle, nhóm RFC 5054 3072-bit, SHA-256), danh tính gắn với endpoint + dấu vân tay chứng chỉ. Client chỉ lưu pin sau khi xác minh bằng chứng của Server.
- Chống đoán mã: tối đa 5 lần bắt đầu và 5 lần chứng minh cho mỗi lần phát hành (giới hạn toàn cục, không theo IP), hết hạn 2 phút, một mã dùng một lần, phát hành mới vô hiệu hóa mã cũ. Mã 6 số chỉ ~20 bit nên bảo vệ dựa vào các giới hạn này.
- QR chứa endpoint, pin và token 256 bit; Client kết nối với pin quét được rồi đổi token, token chỉ dùng một lần.
- Chưa có kiểm toán mật mã độc lập; không dùng trust-on-first-use; không có phương án "bỏ mã" mặc định, vì thiết bị lạ cùng Wi-Fi có thể giả máy chủ.

## Limits and follow-up

- Camera/QR chỉ thử được trên thiết bị có `BarcodeDetector` và quyền camera; E2E native chưa chụp được camera thật. Tự tìm trên mạng vật lý hai máy chưa được kiểm chứng.
- Firewall Windows phải cho phép UDP 45873 và cổng HTTPS; Wi-Fi tách client (AP isolation) làm discovery thất bại có chủ đích rõ ràng.
- **Ghép lại:** màn hình đăng nhập của Client có nút *Ghép lại với máy chủ khác* (có hộp thoại xác nhận). Nút xóa endpoint + pin đã lưu, nhưng **bị chặn** nếu còn bất kỳ lệnh chưa được máy chủ xác nhận (tiền mặt, EDC, QR, thả khóa, sửa bill, tạo bill) hoặc nếu không đọc được kho lưu; khi đó phải kết nối lại máy chủ cũ để đối soát trước. Ghép bằng tham số khởi động (`--lan-server`) không đổi được trong ứng dụng. Xoay chứng chỉ Server buộc mọi Client ghép lại.
- Không đổi schema, định dạng backup hay cấu hình cửa hàng. Mã/QR không được lưu hay ghi log.

## Evidence

- Focused App tests (pairing SRP/QR/expiry/caps, discovery packets/UDP, route inventory, deployment role gating, login): **82/82 PASS**, [TRX](../../tests/Pos.App.Tests/TestResults/lan-pairing-third.trx).
- Native Server + Client WebView E2E `Category=LanEnrollment`, `POS_RUN_WEBVIEW_E2E=1`, freshly published immutable role builds: **3/3 PASS**, 0 skipped, [TRX](../../tests/Pos.E2E.Tests/TestResults/lan-enrollment-native-1.trx). Covers: separate pairing screen without account/hash fields; Server issues a 6-digit code + QR; pairing then login with no endpoint/pin fields and no Client `pos.db3`; enrolment survives restart; single-use code rejected on a second device; wrong code does not persist anything and the real code still works; operator-cancelled code rejected; unreachable and public endpoints rejected without storing.
- Regression on the same fresh builds after the shell/login/route change: `Category=LanDraftBill|LanEnrollment` **21/21 PASS**, 0 skipped, 20 m 39 s, [TRX](../../tests/Pos.E2E.Tests/TestResults/lan-enrollment-draft-regression.trx). The broader 30-case interaction group (multi-client/session/bill-ops/role-isolation) was NOT rerun and remains required because `AppRouteView`/`Login` changed.
- Ghép lại (nút trên màn hình đăng nhập) + 3 case trước: `Category=LanEnrollment` **4 case, đều PASS nhưng qua hai lượt** (3 case ở lượt đầu; case ghép lại fail lần đầu vì test đọc mã OTP cũ, đã sửa test rồi PASS khi chạy riêng), [TRX](../../tests/Pos.E2E.Tests/TestResults/lan-sale-repair-rerun.trx) và [TRX](../../tests/Pos.E2E.Tests/TestResults/lan-repair-native.trx). Unit ghép lại 44/44 cùng nhóm role/route/login.
- Harness limit: discovery over real UDP broadcast cannot be exercised because the harness binds loopback only (Core UDP responder test covers the protocol on loopback); expiry needs a clock seam (Core tests cover exact 2-minute expiry); Settings-permission denial for issuing is covered only by the permission check in the component, not natively.
- NOT run: real camera QR scan, two physical devices on Wi-Fi (discovery, firewall, client isolation), Android Client/Server, independent cryptographic review, manual UAT.

## Manual retest required

US-00 login/session and US-34 settings/navigation manual cases are RETEST REQUIRED because `/login` changed and Client enrolment moved to `/connect-server`.
