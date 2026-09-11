# Manual feature testing

**Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa dry-run độc lập

Thư mục [`features`](features/) chứa hướng dẫn UAT cho roadmap US-01 đến US-30 và các US bổ sung cho nền tảng app đã có test coverage nhưng trước đây bị thiếu trong danh sách manual: US-00, US-31, US-32, US-33, US-34. Mỗi guide dùng dữ liệu synthetic và kiểm tra happy path, invalid/boundary, disabled/unavailable, permission denial, restart/offline, failure/retry/recovery, persisted/report effects và cleanup. Danh sách tài khoản/role mẫu để chuẩn bị database UAT nằm ở [`TEST-ACCOUNTS.md`](TEST-ACCOUNTS.md).

## Danh sách US theo thứ tự test từ lúc khởi động app

Thứ tự này dùng cho full manual regression trên database/profile sạch: bắt đầu từ cài đặt/khởi động, qua cấu hình nền, vận hành bán hàng, kiểm tra back-office, rồi mới tới cloud/commercial/quality gates.

| Thứ tự | US | Khi test trong luồng khởi động/vận hành |
|---:|---|---|
| 1 | [US-20 — Installer, update, rollback và license](features/US-20-DISTRIBUTION-LICENSE.md) | Trước khi mở app: cài đặt, identity, data path, license/grace. |
| 2 | [US-30 — Tài liệu, UAT, đào tạo và triển khai](features/US-30-DOCUMENTATION.md) | Chuẩn bị test account, cấu hình, backup/runbook và checklist dry-run. |
| 3 | [US-00 — Khởi động, setup, đăng nhập, session và mở ca](features/US-00-STARTUP-AUTH-SESSION-SHIFT.md) | Mở app lần đầu: setup admin, login/logout, route gate, open shift. |
| 4 | [US-31 — Quản lý người dùng, vai trò và phân quyền](features/US-31-USER-ROLE-ADMINISTRATION.md) | Tạo đủ role/account UAT trước khi kiểm tra permission denial. |
| 5 | [US-34 — Settings, navigation, UI contract và accessibility](features/US-34-SETTINGS-NAVIGATION-UI-ACCESSIBILITY.md) | Smoke navigation/settings/shared UI trước khi đi sâu domain. |
| 6 | [US-15 — Sao lưu, phục hồi và xuất dữ liệu](features/US-15-BACKUP-RESTORE.md) | Xác nhận backup/restore baseline trước khi nhập hoặc sửa dữ liệu lớn. |
| 7 | [US-26 — Import dữ liệu và onboarding](features/US-26-DATA-ONBOARDING.md) | Nạp dữ liệu mẫu/go-live nếu không tạo thủ công. |
| 8 | [US-32 — Quản lý món, danh mục, VAT, option và combo](features/US-32-MENU-CATALOG-OPTIONS-COMBOS-VAT.md) | Tạo menu/catalog nền trước khi bán hàng. |
| 9 | [US-01 — Bàn và khu vực](features/US-01-DINING-TABLES.md) | Cấu hình khu vực/bàn đầu tiên sau setup/login. |
| 10 | [US-21 — Thiết bị và chẩn đoán hỗ trợ](features/US-21-HARDWARE-SUPPORT.md) | Cấu hình/kiểm tra printer, label, cash drawer, support bundle. |
| 11 | [US-08 — Kho nguyên liệu](features/US-08-INVENTORY.md) | Tạo nguyên liệu, tồn đầu kỳ và đơn vị tính. |
| 12 | [US-10 — Nhà cung cấp, nhập hàng và giá vốn](features/US-10-PURCHASING-COSTING.md) | Tạo supplier/phiếu nhập để có tồn và giá vốn. |
| 13 | [US-09 — Công thức và tự động trừ kho](features/US-09-RECIPES.md) | Gắn công thức vào món/option trước khi bán. |
| 14 | [US-11 — Cảnh báo và chặn hết món](features/US-11-STOCK-ALERTS.md) | Kiểm tra low/out-of-stock trước checkout. |
| 15 | [US-06 — Khách hàng](features/US-06-CUSTOMERS.md) | Tạo/tìm khách trước khi gắn vào order. |
| 16 | [US-07 — Loyalty và hạng thành viên](features/US-07-LOYALTY.md) | Cấu hình điểm/hạng sau khi có khách hàng. |
| 17 | [US-24 — Price book và service charge](features/US-24-CONTEXTUAL-PRICING.md) | Thiết lập giá/phụ thu trước khi tạo đơn. |
| 18 | [US-27 — Khuyến mãi, coupon và loyalty live](features/US-27-LIVE-PROMOTIONS.md) | Tạo coupon/promotion live trước checkout. |
| 19 | [US-23 — Đặt bàn, waitlist và tiền cọc](features/US-23-RESERVATIONS.md) | Tạo đặt bàn/cọc trước khi mở bill tại bàn. |
| 20 | [US-33 — Bán hàng, checkout, đơn hàng, lịch sử và in hóa đơn](features/US-33-SALES-CHECKOUT-ORDERS-HISTORY-RECEIPTS.md) | Kiểm tra counter sales nền trước các luồng bill/payment nâng cao. |
| 21 | [US-02 — Chuyển bàn, gộp và tách bill](features/US-02-BILL-OPERATIONS.md) | Vận hành open bill: chuyển/gộp/tách trước thanh toán. |
| 22 | [US-03 — Phiếu chế biến bar/bếp](features/US-03-KITCHEN-TICKETS.md) | Gửi món sang bar/bếp trong luồng bán hàng. |
| 23 | [US-04 — In tem ly](features/US-04-CUP-LABELS.md) | In tem cho line/cart sau khi chọn món/options. |
| 24 | [US-13 — QR tự gọi món tại bàn](features/US-13-TABLE-QR-SELF-ORDER.md) | Khách tạo order từ bàn, nhân viên duyệt vào bill/kitchen. |
| 25 | [US-28 — Mobile waiter qua LAN](features/US-28-MOBILE-WAITER.md) | Nhân viên order tại bàn qua thiết bị phụ. |
| 26 | [US-14 — Đơn giao hàng/online](features/US-14-ONLINE-ORDERS.md) | Nhận/mapping đơn từ kênh ngoài vào POS/kitchen. |
| 27 | [US-25 — Thanh toán tích hợp và đối soát](features/US-25-PAYMENT-RECONCILIATION.md) | Thanh toán provider, callback/polling và exception queue. |
| 28 | [US-19 — Hóa đơn điện tử production](features/US-19-EINVOICE.md) | Phát hành/retry/correction invoice sau paid order. |
| 29 | [US-16 — Hủy, void và hoàn tiền](features/US-16-FINANCIAL-CORRECTIONS.md) | Sửa sai paid order, kiểm tra reversal liên hoàn. |
| 30 | [US-17 — Sổ quỹ và thu/chi](features/US-17-CASH-LEDGER.md) | Paid-in/out, refund/change ledger và close-shift reconciliation. |
| 31 | [US-05 — Báo cáo món, option và ca](features/US-05-PERFORMANCE-REPORTS.md) | Đối chiếu doanh thu, top item, payment mix sau khi có dữ liệu bán. |
| 32 | [US-18 — Khôi phục crash và idempotency](features/US-18-CRASH-RECOVERY.md) | Restart/fault injection sau khi có cart/bill/payment/ledger. |
| 33 | [US-29 — Chấm công, lịch làm và báo cáo nhân sự](features/US-29-WORKFORCE.md) | Kiểm tra nhân sự sau khi user/ca/vận hành cơ bản đã ổn. |
| 34 | [US-12 — Dashboard từ xa và cloud sync](features/US-12-CLOUD-DASHBOARD.md) | Đồng bộ/read-only dashboard sau khi local data ổn định. |
| 35 | [US-22 — Cổng chất lượng và bảo mật phát hành](features/US-22-RELEASE-GATE.md) | Chạy cuối cùng để gom evidence, waiver và quyết định release. |

Website license Pos ngoài US-01→US-30: [License portal website](features/LICENSE-PORTAL-WEBSITE.md). Bộ [Commercial account registration](features/COMMERCIAL-ACCOUNT-REGISTRATION.md) đã bị **xoá ngày 2026-09-11** cùng nền tảng Commercial; mọi case trong đó là `BLOCKED` và không được tính là bằng chứng.

## Cách chạy và theo dõi tiến độ

Tất cả guide **US-00 đến US-34** dùng cùng checklist thực thi:

1. Mở guide theo đúng thứ tự trong bảng trên và điền `App version/commit`, `Database/profile`, `Tester`, `Ngày giờ`.
2. Kiểm tra điều kiện tiên quyết và dữ liệu synthetic; không dùng dữ liệu khách hàng thật.
3. Chạy từng dòng có ID (`US00-01`, `US01-01`, …) theo thứ tự và cập nhật ngay một trạng thái:
   - `PASS`: đã chạy thủ công và đạt trên build/profile đã ghi;
   - `FAIL`: kết quả sai, phải ghi issue/evidence;
   - `BLOCKED`: chưa thể chạy vì dependency/config/hardware, phải ghi blocker;
   - `NOT RUN`: chưa chạy;
   - `RETEST REQUIRED`: evidence PASS cũ không còn hợp lệ do thay đổi liên quan.
4. Ghi screenshot/log đã redaction hoặc issue ngay tại cột **Evidence / Issue** của case, không chỉ ghi kết quả chung ở cuối feature.
5. Chạy automated filter được map với `POS_RUN_WEBVIEW_E2E=1` nếu là WebView; skipped là chưa chạy và automated PASS không tự đổi manual case thành PASS.
6. Hoàn tất phần ảnh hưởng liên quan và cleanup trước khi sang guide tiếp theo.
7. Một người không phải tác giả dry-run trên profile/database sạch. Không chuyển Done/Go nếu chữ ký, provider/hardware hoặc clean-machine evidence còn trống.

## Kiểm soát drift

Chạy `powershell -File scripts/test-documentation.ps1`. Gate yêu cầu đủ 30 guide roadmap bắt buộc, chấp nhận thêm guide bổ sung cho nền tảng app, đồng thời kiểm tra metadata/sections/scenarios, **bảng tiến độ theo từng case có ID + trạng thái + evidence**, local links hợp lệ, catalog đủ literal environment keys và không có assignment secret đáng ngờ. Kết quả được lưu dưới `artifacts/documentation-gate/` và release gate thu thập thành evidence bắt buộc.

Automated coverage lịch sử và lệnh chạy nằm tại [`tests/Pos.E2E.Tests/COVERAGE.md`](../../tests/Pos.E2E.Tests/COVERAGE.md). Manual UAT không thay thế unit/component/E2E; automated tests không thay thế manual UAT, training hoặc external certification.
