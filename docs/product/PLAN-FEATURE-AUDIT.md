# Kiểm kê tính năng trước khi chốt gói thuê bao

Owner: Product + QA · Reviewed: 2026-09-24 · Applies to current development POS/Portal, not a released subscription entitlement. Evidence: source test classes below and `tests/Pos.E2E.Tests/COVERAGE.md`. **An existing test is not proof of a current passing release test, production provider, or entitlement enforcement.** No POS WebView suite was rerun for this catalogue-only review.

## Chức năng có trong ứng dụng và test

| Nhóm | Test/route xác nhận phạm vi hiện có | Hướng phân gói đề xuất |
| --- | --- | --- |
| Menu, danh mục, biến thể, option, combo, giỏ, bill mở, đơn và thanh toán | `WebViewSalesTests`, `WebViewCartTests`, `WebViewOptionTests`, `WebViewComboTests`, `WebViewMilkTeaTests`, `WebViewHistoryTests`, `WebViewCheckoutEdgeTests` | Mini+; ba dòng sales trên website **chung một module**, không phải ba quyền độc lập |
| Ca làm, sổ quỹ, hủy/hoàn tiền, PayOS đối soát, báo cáo cơ bản | `WebViewBoundaryTests`, `WebViewCommercialSafetyTests`, `WebViewPaymentReconciliationTests`, `WebViewReportTests`, `WebViewHistoryTests` | Mini+; an toàn giao dịch và dữ liệu không đem làm giới hạn gói |
| Sao lưu/khôi phục, import menu, user/role, chẩn đoán | `WebViewBackupRestoreTests`, `WebViewDataOnboardingTests`, `WebViewUserTests`, `WebViewDistributionTests`, `SupportDiagnosticsTests` | Mini+; quyền vận hành và lưu dữ liệu vẫn phân theo vai trò |
| Bàn/khu vực, chuyển/tách/gộp bill | `WebViewFnbRoadmapTests`, `WebViewAuthTablesCustomersRegressionTests`, `WebViewCommercialSafetyTests` | Lite+ |
| Hồ sơ khách hàng, tìm kiếm/đính đơn/hóa đơn | `WebViewFnbRoadmapTests`, `WebViewAuthTablesCustomersRegressionTests` | Lite+; khác với tích/đổi điểm |
| Khuyến mãi và coupon | `WebViewPromotionTests`, `DiscountsTests` | Lite+ |
| Đặt bàn, chờ bàn, đặt cọc | `WebViewReservationTests`, `ReservationTests` | Standard+ |
| QR khách tự gọi món và quản lý phiên/quầy | `WebViewSelfOrderTests`, `SelfOrderTests` | Standard+; cần kiểm điện thoại/LAN thực |
| Thiết bị nhân viên phục vụ LAN | `WebViewWaiterTests`, `WaiterOrderingTests` | Standard+; độc lập với QR khách |
| **POS LAN nhiều register — shared sales/checkout** | `LanSalesBillWorkspace`, `LanPreparedSettlementTests`, `WebViewLanTwoDeviceTests` | **Development-only; incomplete acceptance**: new Client drafts are Server-priced under current price books/service charges and recompute promotion/coupon/loyalty/customer/manual-discount intent; coupon and loyalty reservations are bound to Server ledgers, inventory is preflighted then atomically recorded at settlement. Combos, line price/inventory override approvals and kitchen-sent lines remain fail-closed. Focused App tests pass; fresh native E2E is blocked before TLS readiness by Low-integrity test binaries; manual/WiFi/two-device review is not done. No package/entitlement tier decision or release claim. |
| Nhân sự/chấm công/lịch làm | `WebViewWorkforceTests`, `WorkforceTests` | Standard+ |
| Bảng giá, phụ phí | `WebViewPricingTests`, `PricingTests` | Standard+; quyền `advanced-pricing` mới là đề xuất, chưa khóa route/store |
| Kho, nguyên liệu, nhà cung cấp, mua/kiểm kê, công thức/giá vốn | `WebViewFnbRoadmapTests`, `WebViewInventoryRegressionTests`, `WebViewInventoryExtendedRegressionTests`, `InventoryTests` | Pro+; thực tế gồm nhiều luồng, không hứa chuyển đổi đơn vị tự động |
| Tích/đổi điểm | `WebViewPromotionTests`, `WebViewLoyaltyPricingPromotionRegressionTests` | Pro+ |
| Tổng hợp báo cáo chi nhánh bằng file | `WebViewBranchReportTests`, `WebViewBranchReportExtendedTests`, `BranchReportTests` | Pro+; không phải cloud sync thời gian thực hoặc bằng chứng nhiều chi nhánh trên cùng licence |

## Có test nhưng **không** biến thành lời hứa gói ngay

- **Bar/bếp:** `KitchenTicketTests` (Core) và `WebViewFnbRoadmapTests.Kitchen_ticket_send_marks_lines_sent_and_allows_additional_ticket_for_new_lines`, `.Kitchen_station_routes_category_and_preserves_ticket_snapshot`, `.Kitchen_board_tracks_progress_reprint_and_cancellation_without_resending_old_quantity` vẫn kiểm `/kitchen`, nút gửi phiếu, lưu/trạng thái/reprint. `src/Pos.App/Components/Layout/NavMenu.razor` cũng còn route `/kitchen`. Chủ sản phẩm nói tính năng đã bỏ; mã/test và mô tả sản phẩm **mâu thuẫn**. Đã gỡ `kitchen` khỏi **bốn gói thuê bao mới và card quảng cáo**, không xóa route/test/licence cũ vì có thể ảnh hưởng dữ liệu đã cấp. Cần quyết định riêng liệu xóa thực sự hay chỉ ngừng bán.
- **Đơn online:** `WebViewOnlineOrderTests`, `OnlineOrderTests` kiểm neutral local adapter, **không** chứng nhận Grab/ShopeeFood production. Không hiển thị ✓ không điều kiện trên card.
- **Hóa đơn điện tử:** `WebViewEInvoiceTests`, `SePayEInvoiceProviderTests` có sandbox/reconciliation, chưa có chứng nhận pháp lý/live. Tùy nhà cung cấp, không khóa thuế theo gói.
- **In hóa đơn/nhãn ly/thiết bị:** `WebViewHardwareSupportTests`, `WebViewCommercialSafetyTests`, `WebViewFnbRoadmapTests` và `CupLabelTests` kiểm preview/TCP emulator; phần cứng hiện trường cần test riêng. Không hứa bao gồm thiết bị hoặc driver.
- **Tồn tại trong tests ≠ có quyền licence:** `SubscriptionPlansTests` chỉ kiểm catalogue/predicate thuần; POS vẫn chưa áp dụng quyền thuê bao ở route/store/action. Không bật thu PayOS trên host thật trước khi có kiểm từ chối xuyên gói, khách hàng nhập licence và PayOS/SMTP live UAT.

## Quyết định giá/trải nghiệm còn thiếu

Lite 69.000đ so với Mini 39.000đ hiện thêm **ba nhóm** (bàn, hồ sơ khách, khuyến mãi), không còn chỉ mỗi bàn. Standard thêm đặt bàn, QR tự gọi món, thiết bị phục vụ LAN, nhân sự và giá nâng cao. Giá là số cấu hình server, không chứng minh giá trị thị trường; cần người phụ trách sản phẩm duyệt trước khi công bố. Nút chọn gói đưa vào `/account?plan=...`, duy trì lựa chọn qua đăng nhập/email, nhưng pilot tắt mặc định không nhận chuyển khoản hoặc tạo đơn. Khi được phê duyệt và bật pilot, tài khoản đã xác minh mới tạo link PayOS; webhook hợp lệ mới cấp licence, không xác nhận thanh toán bằng ảnh chuyển khoản hay browser redirect. Chưa có E2E liên tục từ email thật → thanh toán thật → import entitlement và hành vi quyền bị từ chối trong POS.

No new environment/configuration key, POS schema, data path or installed-app migration in this audit. Hosting still requires the existing `Portal.SubscriptionPrices`, PayOS/SMTP secrets and pilot gate documented in `docs/deployment/CONFIGURATION.md`. On rollback restore approved Portal build/catalogue; never rewrite previously paid periods or perpetual licence data.
