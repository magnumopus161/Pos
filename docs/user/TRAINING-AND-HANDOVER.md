# Đào tạo và bàn giao cửa hàng

**Applies to:** current development build · **Schema:** 1 · **Owner:** Training lead · **Last verified:** Chưa dry-run độc lập

## Chuẩn bị

Dùng máy/profile/database synthetic; xác nhận version/schema, quyền, toggle, backup và thiết bị/provider test. Giảng viên không dùng credential hoặc PII production. Chọn đúng guide: [Thu ngân](CASHIER-GUIDE.md), [Phục vụ](SERVICE-GUIDE.md), [Quản lý](MANAGER-GUIDE.md), [Chủ cửa hàng](OWNER-GUIDE.md).

## Điều khiển cửa sổ Windows

Thanh tiêu đề của app nằm trong giao diện Beans & Bills thay cho caption mặc định. Kéo cửa sổ bằng vùng icon/tên app; double-click vùng đó để phóng to/khôi phục; dùng ba nút bên phải để thu nhỏ, phóng to/khôi phục và đóng. Right-click vùng tên app mở Windows system menu. Không đóng hoặc force-quit khi payment hay ghi dữ liệu đang xử lý. Nếu thanh tiêu đề không phản hồi, hoàn tất/dừng thao tác nghiệp vụ an toàn rồi làm theo [support runbook](../support/RUNBOOKS.md#custom-title-bar-does-not-drag-or-window-controls-fail).

## Demo script theo vai trò

1. **Thu ngân:** login/mở ca → tạo đơn → khách/bàn/ưu đãi → cash và PayOS bằng giao dịch giá trị nhỏ đã phê duyệt (hoặc môi trường mô phỏng của lớp học) → receipt → Pending/Unknown → đóng ca. Thực hành retry và đối soát theo [guide PayOS](PAYMENTS-RECONCILIATION.md); không dùng ảnh chụp chuyển khoản làm bằng chứng tự động. Với LAN, trên hai register cùng Server: tạo/mở bill dùng giá Server, phí phục vụ, promotion/coupon/loyalty/customer ID hoặc manual discount đã duyệt; so tiền/khóa snapshot, chuẩn bị và thanh toán một lần; xác minh bill/order/discount/coupon/loyalty audit trên Server. Thử mã coupon hết hạn/không tồn tại, đổi quy tắc trước thanh toán, và tồn kho thiếu: phải từ chối an toàn, không có order/cash/stock movement; giữ nguyên intent và gọi quản lý, không tạo bill/thu lại.
2. **Phục vụ:** mở bill bàn → option/note → sửa với revision → chuyển/gộp/tách → mobile waiter revoke.
3. **Quản lý:** menu/quyền/khuyến mãi/kho/đặt bàn → correction có lý do → report/cash/audit → backup/diagnostic. Chỉ tài khoản **Quản trị viên hệ thống** được thay đổi PayOS: nhập khóa trong trường mật khẩu, xác nhận mật khẩu hiện tại, kiểm badge credential; tuyệt đối không tạo biến môi trường PayOS cho desktop hoặc chụp/lưu lại secret.
4. **Chủ cửa hàng:** đọc revenue/margin/channel/workforce → kiểm tra known issues và evidence → quyết định Go/No-Go.

Mỗi demo phải có happy path, validation, permission denial, unavailable, restart/offline và recovery; xác minh persisted/report effects, không chỉ click.

## Bài thực hành và tiêu chí năng lực

Mỗi học viên tự chạy bài trong guide vai trò. **Đạt** khi hoàn tất không trợ giúp, giải thích badge/rủi ro, không nhân đôi payment/order, dùng đúng escalation và bảo vệ PII/secret. **Chưa đạt** phải học lại scenario lỗi trước khi dùng production.

## Bàn giao vận hành

- [ ] Tài khoản/quyền tối thiểu được xác nhận; không dùng chung mật khẩu.
- [ ] Mỗi vai trò hoàn tất bài thực hành và recovery.
- [ ] Kéo/resize, double-click maximize/restore, minimize/maximize/close và system menu của custom title bar được diễn tập ở DPI máy thật.
- [ ] Backup/restore, update/rollback, cấu hình/xóa credential PayOS có xác nhận mật khẩu, PayOS Pending/Unknown và đối soát theo payment-link reference, hardware failure và support bundle được diễn tập.
- [ ] Trên build phù hợp, thu ngân tự kiểm cross-register: Server re-price/service charge/promotion/coupon/loyalty/manual discount, coupon reserve-release-consume, inventory preflight/settlement, rule drift/stock shortage refusal, quyền/ca và restart/recovery không thu trùng; kiểm audit/report/stock/loyalty/coupon rồi dọn synthetic data an toàn. WiFi thật, ≥2 thiết bị, thiết bị/provider thật và signed release cần sign-off riêng.
- [ ] Known limitations, support contact, stop condition và rollback decision owner được nhắc lại.
- [ ] Tài liệu offline có version phù hợp và link tới [go-live checklist](../deployment/GO-LIVE-CHECKLIST.md).

| Vai trò | Học viên | Kết quả | Ngày | App/schema | Giảng viên | Chữ ký |
|---|---|---|---|---|---|---|
| Thu ngân | ____ | Pass / Retry | ____ | ____ | ____ | ____ |
| Phục vụ | ____ | Pass / Retry | ____ | ____ | ____ | ____ |
| Quản lý | ____ | Pass / Retry | ____ | ____ | ____ | ____ |
| Chủ cửa hàng | ____ | Pass / Retry | ____ | ____ | ____ | ____ |

## Escalation

Dừng khi payment/invoice chưa xác định, integrity/migration/restore lỗi, mất dữ liệu, secret/PII lộ, hoặc thiết bị có nguy cơ an toàn. Giữ nguyên evidence đã redaction, không tự sửa database, và theo [support runbooks](../support/RUNBOOKS.md).
