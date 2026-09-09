# Đào tạo và bàn giao cửa hàng

**Applies to:** current development build · **Schema:** 1 · **Owner:** Training lead · **Last verified:** Chưa dry-run độc lập

## Chuẩn bị

Dùng máy/profile/database synthetic; xác nhận version/schema, quyền, toggle, backup và thiết bị/provider test. Giảng viên không dùng credential hoặc PII production. Chọn đúng guide: [Thu ngân](CASHIER-GUIDE.md), [Phục vụ](SERVICE-GUIDE.md), [Bar/Bếp](KITCHEN-GUIDE.md), [Quản lý](MANAGER-GUIDE.md), [Chủ cửa hàng](OWNER-GUIDE.md).

## Demo script theo vai trò

1. **Thu ngân:** login/mở ca → tạo đơn → khách/bàn/ưu đãi → cash và QR sandbox → receipt → Pending/Unknown → đóng ca.
2. **Phục vụ:** mở bill bàn → option/note → gửi bếp → sửa với revision → chuyển/gộp/tách → mobile waiter revoke.
3. **Bar/Bếp:** nhận delta/cancel → In progress/Ready/Served → phân biệt reprint → restart.
4. **Quản lý:** menu/quyền/khuyến mãi/kho/đặt bàn → correction có lý do → report/cash/audit → backup/diagnostic.
5. **Chủ cửa hàng:** đọc revenue/margin/channel/workforce → kiểm tra known issues và evidence → quyết định Go/No-Go.

Mỗi demo phải có happy path, validation, permission denial, unavailable, restart/offline và recovery; xác minh persisted/report effects, không chỉ click.

## Bài thực hành và tiêu chí năng lực

Mỗi học viên tự chạy bài trong guide vai trò. **Đạt** khi hoàn tất không trợ giúp, giải thích badge/rủi ro, không nhân đôi payment/order, dùng đúng escalation và bảo vệ PII/secret. **Chưa đạt** phải học lại scenario lỗi trước khi dùng production.

## Bàn giao vận hành

- [ ] Tài khoản/quyền tối thiểu được xác nhận; không dùng chung mật khẩu.
- [ ] Mỗi vai trò hoàn tất bài thực hành và recovery.
- [ ] Backup/restore, update/rollback, payment Unknown, hardware failure và support bundle được diễn tập.
- [ ] Known limitations, support contact, stop condition và rollback decision owner được nhắc lại.
- [ ] Tài liệu offline có version phù hợp và link tới [go-live checklist](../deployment/GO-LIVE-CHECKLIST.md).

| Vai trò | Học viên | Kết quả | Ngày | App/schema | Giảng viên | Chữ ký |
|---|---|---|---|---|---|---|
| Thu ngân | ____ | Pass / Retry | ____ | ____ | ____ | ____ |
| Phục vụ | ____ | Pass / Retry | ____ | ____ | ____ | ____ |
| Bar/Bếp | ____ | Pass / Retry | ____ | ____ | ____ | ____ |
| Quản lý | ____ | Pass / Retry | ____ | ____ | ____ | ____ |
| Chủ cửa hàng | ____ | Pass / Retry | ____ | ____ | ____ | ____ |

## Escalation

Dừng khi payment/invoice chưa xác định, integrity/migration/restore lỗi, mất dữ liệu, secret/PII lộ, hoặc thiết bị có nguy cơ an toàn. Giữ nguyên evidence đã redaction, không tự sửa database, và theo [support runbooks](../support/RUNBOOKS.md).
