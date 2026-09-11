# Beans & Bills POS documentation

**Applies to:** current development build · **Schema:** 1 · **Owner:** Product Operations · **Last reviewed:** 2026-09-09

Đây là mục lục canonical. Automated pass không thay thế manual UAT, clean-machine rehearsal, provider approval hoặc physical-hardware certification.

## Hướng dẫn theo vai trò

- [Thu ngân](user/CASHIER-GUIDE.md)
- [Phục vụ](user/SERVICE-GUIDE.md)
- [Bar/Bếp](user/KITCHEN-GUIDE.md)
- [Quản lý](user/MANAGER-GUIDE.md)
- [Chủ cửa hàng](user/OWNER-GUIDE.md)
- [Đào tạo và bàn giao](user/TRAINING-AND-HANDOVER.md)

## Hướng dẫn tính năng chuyên biệt

- [Gói Pos local-first](product/LOCAL-FIRST-PACKAGES.md)
- [Báo cáo chi nhánh offline](testing/features/BRANCH-REPORTS-OFFLINE.md) — xuất `.posreport` theo chi nhánh và tổng hợp tại quản lý chuỗi, không cần cloud
- [License & Purchase Portal website](testing/features/LICENSE-PORTAL-WEBSITE.md) — bảng giá, mua license, thanh toán tự động hoặc chuyển khoản, tải `.bblicense`; chỉ lưu đơn mua, không lưu dữ liệu POS
- [Đặt bàn, waitlist và tiền cọc](user/RESERVATIONS-WAITLIST-DEPOSITS.md)
- [Dashboard từ xa](user/REMOTE-DASHBOARD.md) — legacy/internal, **ứng dụng dashboard đã bị xóa 2026-09-11**; không nằm trong gói thương mại local-first/no-cloud
- [QR tự gọi món](user/TABLE-QR-SELF-ORDER.md)
- [Mobile waiter](user/MOBILE-WAITER.md)
- [Thanh toán và đối soát](user/PAYMENTS-RECONCILIATION.md)
- [SePay eInvoice](user/SEPAY-EINVOICE.md)
- [Nhân sự/chấm công](user/WORKFORCE-ATTENDANCE.md)

## Kiểm thử

- [Quy trình manual UAT](testing/README.md)
- [US roadmap và foundational test guides](testing/features/)
- [Automated WebView coverage](../tests/Pos.E2E.Tests/COVERAGE.md)

## Triển khai và cấu hình

- [Cài Windows](deployment/INSTALL-WINDOWS.md)
- [Configuration catalog — nguồn sự thật duy nhất](deployment/CONFIGURATION.md)
- [Update và rollback](deployment/UPDATE-ROLLBACK.md)
- [Backup và restore](deployment/BACKUP-RESTORE.md)
- [Host và vận hành website license](deployment/LICENSE-PORTAL-HOSTING.md) — HTTPS, khóa ký, cổng thanh toán, webhook, backup database đơn hàng
- [Hardware compatibility](deployment/HARDWARE-COMPATIBILITY.md)
- [Go-live checklist](deployment/GO-LIVE-CHECKLIST.md)
- [Rollback rehearsal](deployment/ROLLBACK-REHEARSAL.md)

## Support và release

- [Runbooks](support/RUNBOOKS.md)
- [Diagnostic bundle](support/DIAGNOSTIC-BUNDLE.md)
- [Release checklist](release/RELEASE-CHECKLIST.md)
- [Known issues](release/KNOWN-ISSUES.md)
- [Security review](release/SECURITY-REVIEW.md)

## Documentation gate

Chạy `powershell -File scripts/test-documentation.ps1`. Gate fail khi thiếu guide/section/link, literal environment key chưa được catalog, hoặc có secret assignment đáng ngờ. Evidence nằm tại `artifacts/documentation-gate/` và là điều kiện bắt buộc của release gate. US-30 vẫn **In progress / No-Go** cho tới khi người độc lập dry-run trên máy/profile/database sạch và ký checklist.
