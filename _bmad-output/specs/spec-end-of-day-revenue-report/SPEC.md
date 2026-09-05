---
id: SPEC-end-of-day-revenue-report
companions:
  - stories.md
sources:
  - src/Pos.Core/Order.cs
  - src/Pos.Core/Payment.cs
  - src/Pos.Core/Authentication.cs
  - src/Pos.Core/AuthorizedStores.cs
  - src/Pos.Data/SqliteOrderStore.cs
  - src/Pos.App/Components/Pages/Orders.razor
  - src/Pos.App/Components/Pages/TransactionHistory.razor
  - src/Pos.App/Components/Layout/NavMenu.razor
---

> **Canonical contract.** This SPEC and the files in `companions:` are the complete contract for implementing, testing, and validating end-of-day revenue reporting for managers/store owners.

# Báo cáo doanh thu cuối ngày

## Why

Quản lý hoặc chủ cửa hàng cần đăng nhập bằng tài khoản có quyền báo cáo, mở mục `Báo cáo`, và xem nhanh tình hình kinh doanh trong ngày: tổng doanh thu, số đơn, doanh thu trung bình/đơn, sản phẩm bán chạy, doanh thu theo nhân viên/ca, cơ cấu phương thức thanh toán, và tồn kho nếu hệ thống có dữ liệu tồn. Báo cáo phải đủ tin cậy để ra quyết định chuẩn bị tiền lẻ, nguyên liệu, điều chỉnh menu và theo dõi hiệu suất nhân viên khi không trực tiếp đứng quầy.

## Current-state gap

Ứng dụng hiện có các màn hình `Đơn hàng` và `Lịch sử` được bảo vệ bởi quyền `Reports.Orders`/`Reports.History`, đơn hàng đã snapshot cashier/work session/payment method, và có store đọc đơn theo ngày. Tuy nhiên chưa có dashboard báo cáo cuối ngày hợp nhất; chưa chuẩn hóa các chỉ số doanh thu, top sản phẩm, doanh thu theo nhân viên, tỷ lệ phương thức thanh toán; chưa có hợp đồng tồn kho; và chưa có cơ chế xem thời gian thực từ điện thoại hoặc nhiều chi nhánh.

## Capabilities

### CAP-1 — Truy cập báo cáo theo quyền quản lý

- **intent:** Chỉ tài khoản quản lý/chủ cửa hàng hoặc vai trò được cấp quyền mới xem báo cáo doanh thu.
- **success:** Sidebar hiển thị mục `Báo cáo` cho người có `Reports.Orders` hoặc quyền báo cáo tổng hợp tương đương. Điều hướng trực tiếp đến URL báo cáo khi không đủ quyền phải bị chặn ở service/page layer, không chỉ ẩn nút.

### CAP-2 — Bộ lọc ngày, ca, nhân viên và chi nhánh

- **intent:** Quản lý xem báo cáo cuối ngày hoặc so sánh theo phạm vi vận hành.
- **success:** Mặc định mở `Hôm nay` theo business date của cửa hàng. Bộ lọc hỗ trợ ngày đơn, ca, nhân viên và chi nhánh nếu dữ liệu chi nhánh tồn tại. Thay đổi bộ lọc cập nhật tất cả thẻ số liệu, bảng xếp hạng và biểu đồ trên cùng một tập dữ liệu.

### CAP-3 — Doanh thu theo ngày

- **intent:** Quản lý nắm kết quả bán hàng chính trong ngày.
- **success:** Báo cáo hiển thị tổng doanh thu thuần từ đơn đã thanh toán, số đơn hàng, doanh thu trung bình/đơn, VAT/tax nếu có, và tổng tiền thối không bị tính là doanh thu. Chỉ đơn `Paid`/đã hoàn tất mới được tính; đơn nháp, hủy, hoặc payment chưa thành công không được tính.

### CAP-4 — Top sản phẩm bán chạy

- **intent:** Chủ cửa hàng biết món nào bán chạy để điều chỉnh menu và nguyên liệu.
- **success:** Danh sách top sản phẩm sắp xếp theo số lượng bán giảm dần, có doanh thu từng sản phẩm và tỷ trọng so với tổng doanh thu. Với món tùy chọn/combo, báo cáo dùng snapshot lịch sử đã bán, không bị đổi tên/đổi giá theo catalog hiện tại.

### CAP-5 — Doanh thu theo nhân viên và ca

- **intent:** Quản lý xem ai bán được nhiều nhất trong ca/ngày.
- **success:** Bảng nhân viên hiển thị tên snapshot, vai trò/ca nếu có, số đơn, tổng doanh thu và doanh thu trung bình/đơn. Đơn thiếu work session hoặc cashier vẫn xuất hiện trong nhóm `Không xác định` để không mất doanh thu.

### CAP-6 — Phương thức thanh toán

- **intent:** Cửa hàng biết tỷ lệ tiền mặt/chuyển khoản/thẻ/ví để chuẩn bị tiền lẻ và đối soát.
- **success:** Báo cáo hiển thị tổng tiền và tỷ lệ theo phương thức thanh toán. Đơn thanh toán kết hợp phải phân bổ theo từng payment line thành công khi có dữ liệu payment line; dữ liệu cũ chỉ có method tổng hợp được nhóm theo method legacy và đánh dấu độ chi tiết hạn chế.

### CAP-7 — Tồn kho nếu có dữ liệu

- **intent:** Quản lý xem nguyên vật liệu còn lại để chuẩn bị ngày hôm sau.
- **success:** Nếu module tồn kho/recipe/BOM được bật, báo cáo hiển thị tồn đầu, nhập/xuất, tiêu hao theo bán hàng, tồn cuối và cảnh báo dưới ngưỡng. Nếu hệ thống chưa có tồn kho, màn hình hiển thị trạng thái `Chưa bật tồn kho` và không giả lập số liệu.

### CAP-8 — Thời gian thực và xem trên điện thoại

- **intent:** Chủ cửa hàng có thể theo dõi doanh thu khi đi vắng hoặc quản lý nhiều chi nhánh.
- **success:** Trong ứng dụng desktop, báo cáo làm mới tự động hoặc thủ công mà không cần khởi động lại. Xem trên điện thoại/multi-branch yêu cầu một kênh đồng bộ an toàn tới backend/cloud hoặc API báo cáo; khi chưa cấu hình đồng bộ, giao diện phải nói rõ chỉ xem được trên thiết bị POS local. Không tuyên bố có báo cáo điện thoại thời gian thực nếu chưa có hạ tầng đồng bộ.

### CAP-9 — Xuất và in báo cáo cuối ngày

- **intent:** Quản lý lưu hoặc gửi báo cáo cho kế toán/chủ cửa hàng.
- **success:** Có thể in hoặc xuất CSV/Excel/PDF tối thiểu cho tổng quan ngày, top sản phẩm, nhân viên và phương thức thanh toán. File xuất sử dụng cùng bộ lọc và số liệu như màn hình, ghi rõ thời điểm xuất và người xuất.

## Metric definitions

- `GrossRevenue`: tổng line total của các đơn hoàn tất trong phạm vi lọc, trước khi trừ hoàn tiền nếu sau này có refund.
- `NetRevenue`: doanh thu được tính cho báo cáo ngày; phiên bản đầu bằng tổng `Order.Total` của đơn hoàn tất, đã bao gồm VAT nếu `Order.Total` đang là tổng khách trả.
- `OrderCount`: số đơn hoàn tất duy nhất.
- `AverageOrderValue`: `NetRevenue / OrderCount`, hiển thị `0đ` khi không có đơn.
- `TaxTotal`: tổng `Order.Tax` của đơn hoàn tất khi có dữ liệu VAT.
- `ProductQuantity`: tổng số lượng item snapshot đã bán; combo hiển thị theo dòng combo nếu chưa có breakdown component đáng tin cậy.
- `ProductRevenue`: tổng line total snapshot của sản phẩm/combo đã bán.
- `PaymentMethodAmount`: tổng amount của payment line thành công theo method; nếu chỉ có legacy method thì dùng `Order.Total` theo `Order.Method`.
- `CashTendered` và `Change` không được cộng vào doanh thu; chỉ dùng cho đối soát tiền mặt nếu cần.
- Mọi số tiền hiển thị VND, làm tròn theo integer VND hoặc quy tắc Money hiện có; không dùng binary floating point cho phép tính mới.

## Data and persistence contract

Introduce read models or service methods equivalent to:

- `DailyRevenueReport`: date range/business date, generatedAt, filters, revenue totals, order count, AOV, tax total.
- `ProductSalesRow`: product snapshot ID/name/category where available, quantity, revenue, order count, rank.
- `EmployeeSalesRow`: cashier ID/name snapshot, role, work session/shift, order count, revenue, AOV.
- `PaymentMethodRow`: method, amount, order/payment-line count, percentage, legacyDetailLevel.
- `InventoryReportRow` (optional): item/ingredient, unit, opening, inbound, consumed, adjustment, closing, reorder threshold.

Persistence/query requirements:

- Report queries are read-only and must not mutate orders, payments, catalog or inventory.
- Use immutable order/payment/item snapshots as source of truth for historical sales.
- Query by business date should align with work-session business date when present; otherwise fall back to order placed date using store timezone.
- Filtering and aggregation must be deterministic and testable in core/data tests without UI.
- Large histories should page/drill down; dashboard aggregations must not require loading unbounded full history into Blazor memory when a data-store aggregation is available.
- Future cloud/mobile sync must transmit only necessary reporting snapshots and preserve cashier, work session, branch and timestamp attribution.

## Authorization

- Viewing sales/revenue dashboard requires `Reports.Orders` or a dedicated `Reports.Revenue` permission if introduced.
- Viewing employee performance requires the same revenue-report permission and must not expose credential/security data.
- Exporting/printing reports requires report permission and records actor/time in audit if an audit facility exists.
- Inventory section requires inventory-view permission if a future inventory module introduces one.
- Service-layer checks are mandatory.

## UI contract

- Use `Unpoly.Blazor.Shadcn` components when equivalents exist; do not introduce native HTML controls in place of library components.
- Preserve the app-wide compact, flat/no-shadow visual system.
- The report screen uses compact cards for headline metrics, shadcn tables for rankings, and clear empty states for no sales/no inventory.
- All labels and helper text are Vietnamese.
- Loading, refresh, empty, partial-data and unauthorized states must be visually consistent with existing editor/report surfaces.
- On narrow/mobile viewport, cards stack, tables remain readable, and key totals appear before detail tables.

## Real-time and mobile contract

- Local desktop real-time means new completed orders appear after auto-refresh interval or manual `Làm mới`.
- Mobile real-time requires authenticated remote access, branch scoping and encrypted transport.
- Multi-branch totals must show selected branches and last-sync time per branch.
- Offline POS devices may have delayed reporting; dashboard must show stale/sync warnings rather than silently mixing old and fresh data.
- No third-party service such as MISA CukCuk is implied unless a separate integration spec supplies API credentials, data contract and reconciliation rules.

## Failure and recovery rules

- Query failure shows a non-destructive error with retry; it must not block selling.
- Partial inventory/report-source failure still shows available revenue data with a warning for missing sections.
- Export failure does not change report data and can be retried.
- Permission changes take effect on next navigation/refresh through AuthSession checks.
- Duplicate refreshes must not duplicate rows or mutate cached totals.

## Constraints

- Must support Windows MAUI/WebView2 and local SQLite operation.
- Must remain compatible with legacy orders that have a single `PaymentMethod`, `Tendered`, and `Change`.
- Must remain compatible with newer split-payment lines when present.
- Must not recalculate historical sales from current catalog prices.
- Must not invent inventory numbers when inventory tracking is not implemented.
- Must not expose reports to cashier-only accounts.

## Non-goals

- Full accounting ledger, bank settlement reconciliation, profit/loss, COGS or tax filing.
- Refund/void analytics until refund/void domain behavior is specified.
- Forecasting, automatic purchase orders, supplier management or recipe optimization.
- Implementing a MISA CukCuk integration in this spec.
- Payroll, commission calculation or employee disciplinary scoring.
- Public internet hosting/mobile app distribution without a separate security and deployment spec.

## Acceptance scenarios

1. A manager opens `Báo cáo` for today and sees total revenue, order count, AOV and tax from completed paid orders only.
2. A cashier-only account cannot see or navigate directly to the revenue report.
3. Three completed orders with two coffees and one tea produce a top-products table ranked by quantity, then revenue tie-break if needed.
4. Orders sold by two employees in different shifts appear under the correct employee/shift rows with matching order counts and totals.
5. A cash order and a QR order produce payment-method percentages that sum to 100% of paid revenue.
6. A split cash + QR order is allocated to both methods by payment line amounts when payment lines exist.
7. When inventory is not enabled, the inventory panel clearly says `Chưa bật tồn kho` instead of showing zero stock.
8. Manual refresh after a new completed order updates all metrics consistently.
9. Exported report uses the same filter scope and totals as the screen.
10. A multi-branch/mobile view without configured sync shows a clear unavailable/stale-data message rather than claiming real-time remote reporting.
