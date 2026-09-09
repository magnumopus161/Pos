# Documentation plan — POS commercial readiness

> Companion của `SPEC.md` và `stories.md` US-30. Đây là contract về tài liệu phải tồn tại trước General Availability; không phải bằng chứng rằng các tài liệu vận hành bên dưới đã được viết hoặc xác minh.

## 1. Mục tiêu

Ngoài automated unit/component/WebView E2E, sản phẩm phải có đủ tài liệu để một nhân viên QA/triển khai/hỗ trợ không tham gia viết feature có thể:

1. Kiểm thử thủ công từng tính năng và xác định pass/fail.
2. Hướng dẫn khách hàng thao tác theo đúng vai trò.
3. Cài mới trên máy sạch, cấu hình thiết bị/provider và đưa cửa hàng go-live.
4. Nâng cấp hoặc rollback mà không mất dữ liệu.
5. Xử lý các sự cố phổ biến và biết lúc nào phải dừng/escalate.

## 2. Cây tài liệu đích

```text
docs/
  README.md
  user/
    CASHIER-GUIDE.md
    SERVICE-GUIDE.md
    KITCHEN-GUIDE.md
    MANAGER-GUIDE.md
    OWNER-GUIDE.md
    TRAINING-AND-HANDOVER.md
  testing/
    README.md
    features/
      US-01-DINING-TABLES.md
      ...
      US-30-DOCUMENTATION.md
  deployment/
    INSTALL-WINDOWS.md
    CONFIGURATION.md
    UPDATE-ROLLBACK.md
    BACKUP-RESTORE.md
    HARDWARE-COMPATIBILITY.md
    GO-LIVE-CHECKLIST.md
  support/
    RUNBOOKS.md
    DIAGNOSTIC-BUNDLE.md
  release/
    RELEASE-CHECKLIST.md
    KNOWN-ISSUES.md
```

Tách thêm file khi nội dung lớn, nhưng `docs/README.md` phải luôn là mục lục canonical và không để nhiều file cùng tuyên bố là nguồn sự thật cho một config.

## 3. Template manual feature test

Mỗi file `docs/testing/features/US-xx-*.md` phải có:

- Capability/US, app version, schema version, owner, ngày xác minh.
- Phạm vi và ngoài phạm vi.
- Preconditions: OS, role/permission, feature toggles, data, devices/provider.
- Test data không chứa PII/secret thật.
- Happy path theo từng bước với kết quả UI và persisted effect mong đợi.
- Invalid/boundary input.
- Disabled/unavailable và permission denial.
- Restart/persistence/offline behavior nếu liên quan.
- Failure/retry/recovery/idempotency nếu liên quan.
- Ảnh hưởng tới receipt, report, audit, cash, stock, loyalty và invoice.
- Cleanup/restore test environment.
- Automated test mapping: project, class/filter, lệnh chạy và evidence gần nhất.
- Manual/hardware evidence: người test, ngày, model/config và kết quả.
- Known limitations và link issue.

Pass không được chỉ dựa trên “nút click được”. Phải kiểm tra kết quả người dùng thấy và dữ liệu/report liên quan.

## 4. Template hướng dẫn người dùng

Mỗi feature customer-facing phải được đưa vào guide theo persona và gồm:

- Khi nào dùng và ai có quyền dùng.
- Các bước thao tác ngắn, theo đúng nhãn UI tiếng Việt.
- Ý nghĩa trạng thái/badge và kết quả thành công.
- Lỗi thường gặp, cách tự xử lý an toàn và điều không nên làm.
- Ảnh/screenshot đã che mã thuế, SĐT, email, token, đường dẫn nội bộ và dữ liệu thật.
- Giới hạn offline/online/provider/device.
- Flow manager approval hoặc escalation.

`TRAINING-AND-HANDOVER.md` phải có demo script và bài thực hành cho thu ngân, phục vụ, bar/bếp, quản lý/chủ quán; cuối buổi có checklist sign-off.

## 5. Canonical configuration catalog

`docs/deployment/CONFIGURATION.md` là nguồn sự thật duy nhất cho cấu hình runtime. Mỗi mục phải có các cột:

| Field | Nội dung bắt buộc |
|---|---|
| Key/name | Tên chính xác của UI setting, environment variable, installer property hoặc config key |
| Source | UI / environment / command line / installer / file / OS secret store / provider portal |
| Purpose | Tác dụng và feature liên quan |
| Type/allowed values | Kiểu, enum/range/format |
| Default | Giá trị khi không cấu hình; không đoán nếu code không có default |
| Required when | Điều kiện bắt buộc |
| Scope | Machine / shop / user / work session / provider |
| Sensitive | Có/không; nơi lưu secret hợp lệ |
| Restart required | Có/không và component cần restart |
| Example | Chỉ placeholder giả, không có credential thật |
| Validation/error | Cách kiểm tra và thông báo khi sai |
| Introduced/deprecated | Version bắt đầu/ngừng hỗ trợ và migration path |

Yêu cầu kiểm soát drift:

- Quét các API đọc environment/config trong code và so với catalog.
- Key mới hoặc đổi default phải cập nhật catalog trong cùng PR/commit.
- Secret không được lưu plaintext trong repo, log, screenshot, diagnostic bundle hoặc backup không được bảo vệ.
- Tài liệu phải phân biệt rõ build/test-only key (ví dụ bật E2E) với production key.

## 6. Deployment guides

### INSTALL-WINDOWS.md

- OS/architecture/runtime/WebView prerequisites.
- Publisher/signature verification và checksum artifact.
- Interactive và silent install nếu được hỗ trợ.
- Data/log/backup path, disk capacity, ACL và firewall/port.
- First-run setup, license/activation và smoke test.
- Uninstall behavior: giữ/xóa dữ liệu phải explicit và có xác nhận.

### UPDATE-ROLLBACK.md

- Stable/pilot channels và version compatibility.
- Preflight: không có payment in progress, đủ disk, backup verified.
- Migration sequence và expected duration.
- Post-update smoke checks.
- Rollback matrix app version ↔ schema version; không downgrade mù database.
- Recovery khi installer hoặc migration bị gián đoạn.

### BACKUP-RESTORE.md

- Manual/scheduled backup, destination và retention.
- Verify checksum/readability và test restore định kỳ.
- Restore trên máy cũ/máy mới, safety backup và authorization.
- Disaster-recovery exercise và expected RPO/RTO sau khi sản phẩm định nghĩa.

### HARDWARE-COMPATIBILITY.md

- Model, driver/firmware, connection, paper/label size, encoding/font, tested app version/date/result.
- Receipt printer, label printer, drawer, customer display/scanner nếu hỗ trợ.
- Model chưa test phải ghi `Not certified`, không suy rộng từ model tương tự.

### GO-LIVE-CHECKLIST.md

- Seller/tax/VAT, menu/options/combo, users/permissions, shifts/payments, printer/labels/drawer, backup, invoice/provider, inventory toggles.
- UAT và hardware sign-off.
- Training completion, support contacts, known limitations và rollback decision time.

## 7. Support runbooks

`docs/support/RUNBOOKS.md` tối thiểu bao phủ:

- Không in được receipt/kitchen ticket/label; drawer không mở.
- Payment hoặc invoice ở `Pending/Unknown` — tuyệt đối không thu/phát hành lại trước bước tra cứu quy định.
- App crash/mất điện và recovery banner.
- Database/migration/restore failure.
- Disk full, backup failed, network/provider unavailable.
- Sai chênh lệch két cuối ca.
- Thu thập diagnostic bundle đã redaction.

Mỗi runbook phải có: triệu chứng, mức ảnh hưởng, kiểm tra an toàn, từng bước xử lý, điều không được làm, stop condition, escalation contact/data cần gửi và bước xác nhận sau phục hồi.

## 8. Documentation Definition of Done

Một feature không được chuyển `Done` nếu thiếu bất kỳ mục áp dụng nào:

- Automated tests đã chọn theo affected area và có kết quả thật.
- Manual feature test guide đã review/dry-run.
- Operator/trainer guide đã cập nhật.
- Configuration catalog đã cập nhật cho mọi key/default/secret mới.
- Install/update/backup/hardware/runbook impact đã ghi rõ, kể cả `No impact` có review.
- Feature matrix và known limitations được cập nhật.
- Tài liệu có version/date/owner và link tới evidence.

## 9. Backfill order

1. P0-GATE: backup, refund, recovery, e-invoice, installer/update, hardware/support.
2. Luồng nhận tiền hiện có: setup/login/shift, sale/cart/checkout/payment, receipt, close shift.
3. US-1 → US-6 đã Done: bàn/bill/bếp/tem/report/customer.
4. US-7 → US-11 Partial: loyalty/inventory/recipe/purchase/stock alerts.
5. P1/P2 mới khi được triển khai.

Backfill phải được một nhân viên khác tác giả thực hiện trên máy/profile/database sạch; thiếu bằng chứng này thì US-30 vẫn `Specified/In progress`, không phải `Done`.
