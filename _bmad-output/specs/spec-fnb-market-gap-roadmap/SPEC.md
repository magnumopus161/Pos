---
id: SPEC-fnb-market-gap-roadmap
companions:
  - stories.md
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
---

> **Canonical contract.** SPEC này gom các feature còn thiếu sau khi đối chiếu Beans & Bills với MISA eShop, KiotViet, Sapo FnB, POS365 và iPOS. Size/topping/combo đã được coi là **đã có** qua cơ chế tùy chọn món, không nằm trong gap.

# Roadmap tính năng còn thiếu cho POS cafe/FnB

## Why

Beans & Bills đã có lõi POS offline-first cho quán cafe: bán hàng, tùy chọn món, checkout, nhiều phương thức thanh toán, khuyến mãi, hóa đơn/receipt, ca làm việc, báo cáo ngày, lịch sử giao dịch và phân quyền. Để tiệm cận nhóm sản phẩm thương mại tại Việt Nam, app cần bổ sung các cụm nghiệp vụ còn thiếu ở vận hành FnB, back-office, giữ chân khách và quản trị từ xa.

## Current-state baseline

Có:

- Bán hàng tại quầy, giỏ hàng và thanh toán.
- Tùy chọn món phục vụ size/topping/combo/modifier.
- Quản lý món/menu, VAT, ảnh món.
- Multi-method payment.
- Khuyến mãi/discount.
- Login, role/permission, mở ca/kết ca.
- Lịch sử giao dịch, đơn hàng, báo cáo doanh thu ngày.
- Receipt/ESC-POS direction, e-invoice direction.
- Offline/local-first bằng MAUI Hybrid + SQLite.

Chưa có hoặc chưa đủ:

- Bàn/khu vực, trạng thái bàn, chuyển bàn, gộp bàn, tách bill.
- Phiếu bar/bếp/pha chế và trạng thái chế biến.
- Tem nhãn dán ly.
- Khách hàng, tích điểm, hạng thành viên.
- Kho nguyên vật liệu, công thức trừ kho, nhập hàng, nhà cung cấp, cảnh báo hết hàng.
- Báo cáo món bán chạy, tùy chọn bán chạy, lãi gộp, theo nhân viên/ca nâng cao.
- Dashboard quản lý từ xa/cloud sync.
- QR self-order và tích hợp delivery.

## Priority model

- **P0 — Must-have để cạnh tranh FnB tại quán:** vận hành bàn, tách/gộp/chuyển bill, bar/bếp, báo cáo bán chạy.
- **P1 — Back-office và tăng trưởng:** khách hàng/loyalty, kho nguyên liệu, công thức, cảnh báo tồn, nhập hàng/NCC.
- **P2 — Mở rộng quy mô:** cloud dashboard, QR self-order, delivery, đa chi nhánh.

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

## Non-goals for this roadmap

- Không làm lại size/topping/combo vì app đã có tùy chọn món.
- Không triển khai kế toán/khai thuế đầy đủ như MISA trong roadmap này.
- Không bắt buộc đa chi nhánh trước khi có cloud sync và domain events ổn định.
- Không thay đổi lõi payment/receipt đã có nếu không cần cho ticket/label.

## Parallel implementation lanes

### Wave 1 — P0, ít conflict nếu chia đúng module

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
| F | CAP-6 Customer | H | Không gắn loyalty ledger trước khi customer id ổn định |
| G | CAP-7 Loyalty | H/I sau CAP-6 | Phụ thuộc discount/order paid event |
| H | CAP-8 Inventory base | F | Không trừ kho tự động trước khi movement ledger ổn định |
| I | CAP-9 Recipe/trừ kho | F/G sau CAP-8 | Phụ thuộc item option model; migration cẩn thận |
| J | CAP-10 Supplier/purchase/cost | F/G | Phụ thuộc inventory transaction model |
| K | CAP-11 Stock alerts/out-of-stock | F/G/J sau CAP-9 | Phụ thuộc recipe availability calculation |

Khuyến nghị Wave 2 order: song song **CAP-6 Customer** và **CAP-8 Inventory**, sau đó **CAP-7 Loyalty** và **CAP-9 Recipe**, cuối cùng **CAP-10/CAP-11**.

### Wave 3 — P2 scale

| Lane | Features | Có thể chạy song song với | Tránh conflict |
|---|---|---|---|
| L | CAP-12 Cloud dashboard | CAP-13 design discovery | Không làm trước khi event/audit/outbox ổn định |
| M | CAP-13 QR self-order | L sau CAP-1/CAP-3 | Cần security/menu snapshot rõ |
| N | CAP-14 Delivery channel | L/M | Cần channel mapping và order source model |

Khuyến nghị Wave 3 chỉ bắt đầu sau khi P0 vận hành ổn định và có domain event/outbox đủ chắc.

## Global acceptance constraints

- Mọi feature giữ offline-first: POS local không phụ thuộc cloud để bán tại quầy.
- Migration SQLite phải idempotent, có test dữ liệu cũ.
- Order/payment đã paid là bất biến về tài chính; thao tác tách/gộp chỉ trước paid hoặc tạo record điều chỉnh rõ ràng.
- Tất cả thao tác nhạy cảm có permission và audit actor/time/work session.
- UI dùng `Unpoly.Blazor.Shadcn`, giữ compact flat design theo AGENTS.md.
- Báo cáo phải dùng snapshot/order đã commit, không tính từ catalog hiện tại nếu làm sai lịch sử.
