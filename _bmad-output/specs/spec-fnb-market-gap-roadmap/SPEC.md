---
id: SPEC-fnb-market-gap-roadmap
companions:
  - stories.md
  - documentation-plan.md
sources:
  - README.md
  - src/Pos.App/Components/Pages/OrderScreen.razor
  - src/Pos.App/Components/Pages/Checkout.razor
  - src/Pos.App/Components/Pages/MenuManagement.razor
  - src/Pos.App/Components/Pages/PromotionManagement.razor
  - src/Pos.App/Components/Pages/TransactionHistory.razor
  - src/Pos.App/Components/Pages/DailyRevenueReport.razor
  - src/Pos.Core/Catalog.cs
  - src/Pos.Core/Cart.cs
  - src/Pos.Core/Order.cs
  - src/Pos.Core/Payment.cs
  - src/Pos.Core/Receipt.cs
  - src/Pos.Core/Discounts.cs
market_refs:
  - https://store.misa.vn/quote?pid=233&src=website&lang=vi
  - https://www.kiotviet.vn/quan-ly-cafe-tra-sua
  - https://www.sapo.vn/
  - https://www.pos365.vn/nganh-nghe/phan-mem-quan-ly-quan-cafe
  - https://ipos.vn/phan-mem-pos/
  - https://vanban.chinhphu.vn/?docid=213179&pageid=27160
---

> **Canonical contract.** SPEC này gom các feature còn thiếu sau khi đối chiếu Beans & Bills với MISA eShop, KiotViet, Sapo FnB, POS365 và iPOS. Size/topping/combo đã được coi là **đã có** qua cơ chế tùy chọn món, không nằm trong gap.

# Roadmap tính năng còn thiếu cho POS cafe/FnB

## Why

Beans & Bills đã có lõi POS offline-first cho quán cafe: bán hàng, tùy chọn món, checkout, nhiều phương thức thanh toán, khuyến mãi, receipt, ca làm việc, báo cáo, lịch sử giao dịch và phân quyền. US-1 đến US-6 đã đưa sản phẩm tiến gần đáng kể tới vận hành FnB một chi nhánh. Khoảng cách quan trọng nhất hiện nay không chỉ là feature parity, mà là **commercial readiness**: bảo vệ dữ liệu, sửa sai tài chính, phục hồi sau crash, tuân thủ HĐĐT production, cài đặt/nâng cấp và nghiệm thu thiết bị. Các release blockers này phải đứng trước cloud, QR self-order và delivery.

## Current-state baseline

Đã có:

- Bán hàng tại quầy/mang đi, giỏ hàng, checkout và thanh toán nhiều phương thức local/manual.
- Tùy chọn món phục vụ size/topping/combo; quản lý menu, VAT và ảnh món.
- Login, role/permission, mở ca/kết ca, lịch sử và báo cáo.
- US-1 → US-5: bàn/khu vực, chuyển/tách/gộp bill, bar/bếp, tem ly và báo cáo bán chạy/giờ cao điểm.
- US-6: quản lý khách hàng, tìm/gắn khách và lịch sử mua.
- Nền tảng loyalty, kho, recipe, supplier/cost và stock alert của US-7 → US-11 đang ở trạng thái in progress.
- Receipt/ESC-POS, payment attempt và e-invoice workflow abstraction; offline/local-first bằng MAUI Hybrid + SQLite.

Commercial blockers hoặc còn thiếu:

- Chưa có backup/restore/export dành cho vận hành production và migration rehearsal từ dữ liệu khách hàng cũ.
- Status `Cancelled/Refunded` tồn tại nhưng chưa có flow UI đầy đủ cho void/refund/partial refund và reversal liên hoàn tiền–kho–điểm–HĐĐT.
- Chưa có cash ledger cho paid-in/paid-out/refund và đối soát két đầy đủ.
- Chưa chứng minh crash recovery đầu-cuối cho ca/cart/open bill/payment và fault-point idempotency.
- E-invoice hiện dùng `SandboxEInvoiceProvider`, chưa có provider production, reconciliation hoặc correction workflow; không được coi bill/sandbox record là HĐĐT hợp pháp.
- Chưa có installer ký số, safe update/rollback, license/grace period và support diagnostic bundle.
- Chưa hoàn tất hardware compatibility/certification; còn quality findings về keyboard focus, narrow layout/native resize và lỗi Blazor không ổn định cần đóng trước GA.
- Chưa có đặt bàn/cọc, bảng giá/phụ thu theo kênh/giờ, payment provider reconciliation và data-import onboarding.
- Chưa có dashboard/cloud/multi-branch, QR self-order, delivery, mobile waiter và chấm công.

## Priority model

- **P0 — Core FnB (US-1 → US-5, done):** vận hành bàn, tách/gộp/chuyển bill, bar/bếp, tem và báo cáo bán chạy.
- **P0-GATE — Bắt buộc trước general availability (US-15 → US-22, US-30):** backup/restore, void/refund, sổ quỹ, crash recovery, HĐĐT production theo phân khúc, installer/update/license, hardware diagnostics, release quality gate và tài liệu bàn giao.
- **P1 — Back-office và tăng trưởng (US-6 → US-11, US-23 → US-27):** customer/loyalty, kho/cost, đặt bàn, price book/service charge, payment integration và onboarding/import.
- **P2 — Mở rộng quy mô (US-12 → US-14, US-28 → US-29):** cloud/multi-branch, QR self-order, delivery, mobile waiter và nhân sự.

**Commercial policy:** paid pilot có hỗ trợ trực tiếp có thể bắt đầu với phân khúc nhỏ và giới hạn được ghi trong hợp đồng. Không công bố general availability trước khi US-15, US-16, US-18, US-20, US-21, US-22 và US-30 hoàn tất; US-19 là gate bắt buộc với khách thuộc phạm vi HĐĐT từ máy tính tiền.

## Capability roadmap

### CAP-1 — Quản lý bàn, khu vực và trạng thái phục vụ [P0]

- **intent:** Thu ngân/phục vụ theo dõi bàn đang trống, đang dùng, chờ thanh toán hoặc cần dọn.
- **success:** Có cấu hình khu vực/bàn; order có thể gắn với bàn; sơ đồ bàn hiển thị trạng thái realtime trong app local; mở bàn từ order; đóng bàn khi thanh toán/kết thúc; không làm hỏng flow bán mang đi hiện tại.
- **depends_on:** Order model, cart/session state.

### CAP-2 — Chuyển bàn, gộp bàn và tách bill [P0]

- **intent:** Nhân viên xử lý các tình huống phục vụ tại chỗ mà không nhập lại món.
- **success:** Chuyển toàn bộ order sang bàn khác; gộp nhiều order/bàn vào một hóa đơn; tách line item hoặc số lượng sang bill mới; mọi thao tác audit actor/time; không cho tách/gộp order đã paid/voided; totals/payment/discount/VAT được tính lại chính xác.
- **depends_on:** CAP-1.

### CAP-3 — Phiếu bar/bếp/pha chế [P0]

- **intent:** Món sau khi order được gửi tới quầy pha chế/bếp, giảm sai sót và tăng tốc phục vụ.
- **success:** Line item có trạng thái `New/Sent/InProgress/Ready/Served/Cancelled`; có kitchen/bar ticket snapshot; phân tuyến theo nhóm món hoặc station; in/gửi lại ticket an toàn; thay đổi order sau khi gửi tạo ticket bổ sung hoặc hủy có dấu vết.
- **depends_on:** Order line snapshot, printer profile.

### CAP-4 — Tem nhãn dán ly [P0/P1]

- **intent:** Mỗi ly take-away hoặc trà sữa/cafe có nhãn rõ món, tùy chọn và mã order.
- **success:** Cấu hình máy in tem; template nhỏ chứa mã order, tên món, size/topping/tùy chọn, ghi chú, thời gian, số thứ tự ly; hỗ trợ in lại nhãn từng item; không thay thế bill tài chính.
- **depends_on:** Existing item options, CAP-3 printer routing optional.

### CAP-5 — Báo cáo bán chạy và hiệu suất vận hành [P0]

- **intent:** Chủ quán biết món/tùy chọn nào bán tốt, giờ cao điểm và nhân viên/ca nào tạo doanh thu.
- **success:** Báo cáo theo ngày/khoảng ngày/ca/nhân viên: món bán chạy, doanh thu theo món, tùy chọn bán chạy, payment mix, số order, average order value, khuyến mãi sử dụng; export CSV/PDF optional.
- **depends_on:** Existing orders/payments/discounts; không phụ thuộc CAP-1.

### CAP-6 — Khách hàng và lịch sử mua [P1]

- **intent:** Thu ngân nhận diện khách bằng SĐT/tên và chủ quán xem lịch sử mua.
- **success:** CRUD khách hàng; tìm nhanh bằng SĐT/tên; gắn khách vào order; lưu consent/ghi chú; xem lịch sử mua, tổng chi tiêu, lần mua gần nhất; dữ liệu cá nhân được phân quyền và che bớt khi cần.
- **depends_on:** Order association.

### CAP-7 — Loyalty/tích điểm và hạng thành viên [P1]

- **intent:** Cửa hàng giữ chân khách qua điểm thưởng, hạng và ưu đãi.
- **success:** Cấu hình quy tắc tích/tiêu điểm; điểm phát sinh sau order paid; hoàn/hủy order đảo hoặc điều chỉnh điểm; hiển thị điểm trong checkout; khuyến mãi có thể target theo hạng; ledger điểm audit được.
- **depends_on:** CAP-6, existing discounts.

### CAP-8 — Kho nguyên vật liệu [P1]

- **intent:** Chủ quán theo dõi tồn nguyên liệu, nhập/xuất và thất thoát.
- **success:** CRUD nguyên liệu, đơn vị tính, tồn đầu kỳ, tồn hiện tại; phiếu nhập/xuất/điều chỉnh; kiểm kê; lịch sử kho; không cho số âm nếu cấu hình chặn; phân quyền back-office.
- **depends_on:** None hard; can run parallel with CAP-6.

### CAP-9 — Công thức món và tự động trừ kho [P1]

- **intent:** Khi bán món, hệ thống tự trừ nguyên liệu theo công thức, bao gồm tùy chọn món.
- **success:** Món và option có recipe; order paid tạo stock movement idempotent; void/refund tạo reversal; đổi recipe không sửa order cũ; thiếu nguyên liệu cảnh báo hoặc chặn bán theo cấu hình.
- **depends_on:** CAP-8, existing item options/order completion.

### CAP-10 — Nhập hàng, nhà cung cấp và giá vốn [P1]

- **intent:** Quản lý nguồn nhập và tính giá vốn/lãi gộp cơ bản.
- **success:** CRUD supplier; purchase receipt tăng kho; lưu đơn giá nhập; tính moving average/FIFO theo quyết định thiết kế; báo cáo COGS/lãi gộp theo món/khoảng ngày khi recipe đủ dữ liệu.
- **depends_on:** CAP-8, CAP-9 for gross margin.

### CAP-11 — Cảnh báo tồn kho và hết món [P1]

- **intent:** Nhân viên biết món sắp hết hoặc không đủ nguyên liệu trước khi bán.
- **success:** Min stock threshold; cảnh báo nguyên liệu thấp; món có trạng thái `Available/LowStock/OutOfStock`; checkout cảnh báo khi stock không đủ; có override permission nếu cấu hình cho phép.
- **depends_on:** CAP-8, CAP-9.

### CAP-12 — Dashboard quản lý từ xa/cloud sync [P2]

- **intent:** Chủ quán xem doanh thu và trạng thái vận hành từ điện thoại/laptop ngoài cửa hàng.
- **success:** Đồng bộ dữ liệu cần thiết lên cloud theo mô hình eventual consistency; dashboard web/mobile hiển thị doanh thu hôm nay, ca đang mở, order count, top items, alerts; offline POS vẫn bán được khi cloud down; conflict strategy rõ ràng.
- **depends_on:** Stable local domain events, security model.

### CAP-13 — QR self-order [P2]

- **intent:** Khách quét QR tại bàn để tự gọi món, giảm tải nhân viên.
- **success:** QR theo bàn/session; khách tạo cart web; order vào hàng chờ xác nhận hoặc gửi bar theo cấu hình; không cho khách chỉnh giá/discount; thanh toán tại quầy hoặc online sau này.
- **depends_on:** CAP-1, CAP-3, optional CAP-12.

### CAP-14 — Tích hợp delivery/online channel [P2]

- **intent:** Nhận đơn từ kênh ngoài mà vẫn gom về POS và báo cáo.
- **success:** Đơn online có source/channel; mapping món/options; trạng thái nhận/chế biến/hoàn tất; không trộn nhầm payment nội bộ; reconcile doanh thu theo channel.
- **depends_on:** CAP-3, menu mapping, optional CAP-12.

### CAP-15 — Backup, restore và data portability [P0-GATE]

- **intent:** Bảo vệ toàn bộ dữ liệu khi hỏng máy, update lỗi hoặc chuyển thiết bị.
- **success:** Backup nhất quán, scheduled/manual backup, checksum/version validation, safety backup trước restore, restore atomically, export phổ biến và test migration database cũ.

### CAP-16 — Financial correction: cancel/void/refund [P0-GATE]

- **intent:** Sửa sai mà không thay đổi snapshot tài chính gốc.
- **success:** Full/partial reversal có reason/approval/audit, liên kết payment–cash–stock–loyalty–coupon–invoice và báo cáo gross/adjustment/net chính xác.

### CAP-17 — Cash ledger [P0-GATE]

- **intent:** Đối soát mọi dòng tiền mặt trong két, không chỉ sale.
- **success:** Immutable paid-in/paid-out/refund/change ledger theo ca, reversal thay cho edit/delete và expected-cash giải thích được.

### CAP-18 — Crash recovery và idempotency [P0-GATE]

- **intent:** Mất điện/restart không làm mất việc hoặc tạo giao dịch trùng.
- **success:** Phục hồi ca/cart/open bill/payment; transaction/outbox/idempotency xuyên order, stock, loyalty, coupon, receipt/invoice; fault-injection tests tại các điểm commit.

### CAP-19 — HĐĐT production và reconciliation [P0-GATE, conditional compliance]

- **intent:** Phát hành hóa đơn hợp pháp qua provider thật cho khách thuộc diện áp dụng.
- **success:** Production adapter, secret storage, issue/status/retry idempotent, correction flow, delivery, error queue và paid-order/invoice reconciliation. Sandbox chỉ là test evidence.

### CAP-20 — Production distribution [P0-GATE]

- **intent:** Cài đặt, cấp phép và nâng cấp mà không cần môi trường dev hoặc mất dữ liệu.
- **success:** Signed installer, product identity, safe migration/rollback, stable/pilot channels, offline license grace và CI install/upgrade smoke tests.

### CAP-21 — Hardware deployment và supportability [P0-GATE]

- **intent:** Nghiệm thu thiết bị và chẩn đoán lỗi tại điểm bán.
- **success:** Test printer/label/drawer/network, compatibility matrix, retry-safe jobs, redacted diagnostic bundle, log rotation và checklist onsite.

### CAP-22 — Release quality/security gate [P0-GATE]

- **intent:** Chỉ phát hành khi có bằng chứng chức năng, recovery, security và thiết bị.
- **success:** Đóng lỗi nghiêm trọng đã biết; full non-skipped release suite, migration/restore tests, native/hardware smoke, security review và rollback rehearsal.

### CAP-23 — Đặt bàn, waitlist và cọc [P1]

- **intent:** Quản lý khách đặt trước và giảm no-show.
- **success:** Booking lifecycle, conflict handling, check-in/open bill, waitlist và deposit liability/refund/forfeit có audit.

### CAP-24 — Price book, service charge và scheduled pricing [P1]

- **intent:** Tự động áp giá/phụ thu đúng kênh và thời gian.
- **success:** Effective-dated rules, deterministic conflict priority, immutable order snapshot, VAT/discount ordering và permissioned override.

### CAP-25 — Integrated payment và provider reconciliation [P1]

- **intent:** Xác minh QR/ví/thẻ và đối soát thay vì chỉ dựa vào mã thủ công.
- **success:** Production adapter, signed callback/polling, pending/unknown recovery, duplicate protection và reconciliation workbench.

### CAP-26 — Data import và onboarding [P1]

- **intent:** Đưa cửa hàng vào sử dụng nhanh, có thể kiểm tra và rollback.
- **success:** Versioned CSV templates, dry-run/preview, atomic batch import, duplicate policy, batch rollback và go-live checklist.

### CAP-27 — Loyalty/promotion live lifecycle [P1]

- **intent:** Đóng khoảng trống giữa nền tảng loyalty hiện có và checkout production.
- **success:** Coupon wiring, automatic live-cart promotion, point concurrency/approval, refund reversal và focused non-skipped E2E.

### CAP-28 — Mobile waiter qua LAN [P2]

- **intent:** Nhân viên order tại bàn bằng thiết bị di động mà quầy vẫn offline-first.
- **success:** Secure pairing/auth, optimistic open-bill updates, server-side price/permission validation, retry deduplication và device audit.

### CAP-29 — Attendance/workforce [P2]

- **intent:** Theo dõi giờ làm và hiệu suất nhân sự cơ bản.
- **success:** Clock/break/schedule lifecycle, permissioned corrections, overnight shifts, reporting và privacy controls.

### CAP-30 — Documentation, UAT và deployment enablement [P0-GATE]

- **intent:** QA/triển khai/hỗ trợ có thể kiểm thử, cấu hình và hướng dẫn khách mà không phụ thuộc tác giả tính năng.
- **success:** Mỗi capability có manual UAT và operator guide; có trainer script, canonical configuration catalog cho UI/env/installer/config/secret/provider, install/update/rollback/backup/hardware/runbook/release guides được version hóa, dry-run trên máy sạch và kiểm tra CI chống tài liệu cấu hình bị lệch code.
- **canonical deliverables:** `documentation-plan.md` và cây `docs/` được định nghĩa trong US-30.

## Non-goals for this roadmap

- Không làm lại size/topping/combo vì app đã có tùy chọn món.
- Không triển khai kế toán/khai thuế đầy đủ như MISA; cash ledger, HĐĐT integration và export phục vụ vận hành POS vẫn nằm trong scope.
- Không bắt buộc đa chi nhánh trước khi có cloud sync, backup/recovery và domain events ổn định.
- Không tự xây cổng thanh toán hoặc nhà cung cấp HĐĐT; triển khai adapter theo API/hợp đồng chính thức.
- Không tuyên bố hỗ trợ mọi printer/driver; chỉ support model/connection đã có compatibility evidence.

## Parallel implementation lanes

### Wave 0 — P0-GATE commercial readiness

| Lane | Features | Có thể chạy song song với | Dependency |
|---|---|---|---|
| R1 | CAP-15 Backup/restore | R3 | Làm trước migration/update production |
| R2 | CAP-16 Refund → CAP-17 Cash ledger | R3/R4 | Chốt adjustment contract trước HĐĐT correction |
| R3 | CAP-18 Recovery/idempotency | R1 | Dùng chung transaction/outbox strategy |
| R4 | CAP-19 HĐĐT production | R5/R6 | CAP-16; provider contract |
| R5 | CAP-20 Installer/update/license | R4/R6 | CAP-15 + migration strategy |
| R6 | CAP-21 Hardware/support | R4/R5 | Printer/payment abstractions |
| R7 | CAP-22 Release gate | Xuyên suốt | Chỉ đóng sau R1–R6 |
| R8 | CAP-30 Documentation/UAT | Tất cả lane | Bắt đầu ngay; cập nhật cùng từng capability |

Khuyến nghị: **CAP-15 → CAP-16/CAP-18 → CAP-17 → CAP-19/CAP-20/CAP-21 → CAP-22**; CAP-30 chạy xuyên suốt và phải backfill mọi feature Done/Partial trước GA. P0-GATE ưu tiên cao hơn mọi Wave 2/3 chưa hoàn thành.

### Wave 1 — P0 core FnB (đã hoàn thành), ít conflict nếu chia đúng module

| Lane | Features | Có thể chạy song song với | Tránh conflict |
|---|---|---|---|
| A | CAP-1 Bàn/khu vực | C, D | Đừng sửa sâu checkout payment cùng lúc |
| B | CAP-2 Tách/gộp/chuyển bill | C, D sau khi CAP-1 model ổn | Phụ thuộc schema/order aggregate của CAP-1 |
| C | CAP-3 Bar/bếp + ticket | A, D, E | Chốt ticket snapshot contract trước khi nhiều người sửa Receipt/Printer |
| D | CAP-5 Báo cáo bán chạy | A, C, E | Chỉ đọc order/payment; tránh đổi schema order khi chưa migration |
| E | CAP-4 Tem nhãn ly | A, D | Dùng chung printer abstractions với CAP-3 để tránh duplicate |

Khuyến nghị Wave 1 order: **CAP-1 → CAP-2**, song song **CAP-3/CAP-4** sau khi có snapshot line item, và **CAP-5** làm độc lập sớm.

### Wave 2 — P1 back-office/growth

| Lane | Features | Có thể chạy song song với | Tránh conflict |
|---|---|---|---|
| F | CAP-6 Customer | H | Đã hoàn thành; customer ID là nền tảng loyalty/booking |
| G | CAP-7 + CAP-27 Loyalty/promotion lifecycle | H/I sau CAP-6 | Phụ thuộc CAP-16 refund và order paid event |
| H | CAP-8 Inventory base | F/O/Q | Không trừ kho tự động trước khi movement ledger ổn định |
| I | CAP-9 Recipe/trừ kho | F/G sau CAP-8 | Phụ thuộc option model và CAP-16 reversal |
| J | CAP-10 Supplier/purchase/cost | F/G | Phụ thuộc inventory transaction model |
| K | CAP-11 Stock alerts/out-of-stock | F/G/J sau CAP-9 | Phụ thuộc recipe availability calculation |
| O | CAP-23 Booking/waitlist/deposit | H/Q | Phụ thuộc table/customer và CAP-17 cash/liability ledger |
| P | CAP-24 Price book/service charge | O/Q | Phụ thuộc stable tax/discount/adjustment snapshot |
| Q | CAP-25 Integrated payment | H/O | Phụ thuộc CAP-18 recovery/idempotency |
| R | CAP-26 Import/onboarding | H/O/Q | Phụ thuộc CAP-15 backup/restore |

Khuyến nghị sau P0-GATE: hoàn thiện **CAP-8/9/10/11** song song **CAP-23**, **CAP-25**, **CAP-26**; làm **CAP-27** sau khi reversal của CAP-16 ổn định.

### Wave 3 — P2 scale

| Lane | Features | Có thể chạy song song với | Tránh conflict |
|---|---|---|---|
| L | CAP-12 Cloud dashboard | CAP-13 design discovery | Không làm trước khi event/audit/outbox và backup/recovery ổn định |
| M | CAP-13 QR self-order | L sau CAP-1/CAP-3 | Cần security/menu snapshot rõ |
| N | CAP-14 Delivery channel | L/M | Cần channel mapping và order source model |
| S | CAP-28 Mobile waiter | L/M | Secure LAN API, auth và open-bill concurrency ổn định |
| T | CAP-29 Workforce | L/N | Stable user model; optional cloud sync |

Khuyến nghị Wave 3 chỉ bắt đầu sau P0-GATE. Các client/kênh mới không được làm yếu offline counter sales, authorization hoặc recovery.

## Global acceptance constraints

- Mọi feature giữ offline-first: POS local không phụ thuộc cloud để bán tại quầy.
- Migration SQLite phải idempotent, có test dữ liệu cũ.
- Order/payment đã paid là bất biến về tài chính; thao tác tách/gộp chỉ trước paid hoặc tạo record điều chỉnh rõ ràng.
- Tất cả thao tác nhạy cảm có permission và audit actor/time/work session.
- UI dùng `Unpoly.Blazor.Shadcn`, giữ compact flat design theo AGENTS.md.
- Báo cáo phải dùng snapshot/order đã commit, không tính từ catalog hiện tại nếu làm sai lịch sử.
- Automated E2E không thay manual UAT, hardware test hoặc deployment rehearsal.
- Mỗi story chỉ đạt Done khi cập nhật đồng thời: automated tests, manual feature-test guide, operator guide, configuration reference (nếu có key/config mới), deployment/runbook impact và feature matrix.
- Mọi tài liệu vận hành phải ghi app/schema version áp dụng, owner, ngày xác minh gần nhất và evidence; ví dụ không chứa secret hoặc PII thật.
- Mọi environment variable/configuration key được code đọc phải có trong canonical `docs/deployment/CONFIGURATION.md`; config thay đổi mà thiếu documentation phải làm release gate thất bại.
