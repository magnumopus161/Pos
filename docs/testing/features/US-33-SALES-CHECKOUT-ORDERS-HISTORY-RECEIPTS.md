# US-33 — Bán hàng, checkout, đơn hàng, lịch sử và in hóa đơn

> **2026-09-25 E2E rerun:** History 10/10, CheckoutEdge 5/5 (`us-retest-31-33-34-20260925.trx`), Cart 5/5 (`us-retest-01-02-04-06-07-20260925.trx`). [Chi tiết](RETEST-E2E-20260925.md). Lỗi header mã đơn của đợt icon-audit trước không lặp lại trong selection mới; manual US33 RETEST REQUIRED, in/PayOS live không suy ra từ synthetic pass.

> **2026-09-25 UI retest:** `/orders` và `/history` bỏ icon mũi tên trái đứng ngoài nút **Trước**. US33-01…06 vẫn RETEST REQUIRED; kiểm danh sách nhiều trang ở desktop/màn hẹp, trạng thái trang đầu/cuối, lọc/reset và bàn phím. Static App contract 20/20; WebView lịch sử phân trang 0/1 (đang lỗi chờ mã đơn trong checkout trước bước phân trang) nên **chưa** có bằng chứng WebView phân trang hiện hành. Owner Product QA, dev/schema 1; không đổi order/data/config/backup; cập nhật desktop và khởi động lại.

**Capability:** US-33 — Counter sales/payment/order history/receipt foundation · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Automated 2026-09-20; physical/provider UAT pending

> Bổ sung từ các test sales/cart/checkout/history/receipt hiện có. Các provider production, reconciliation và HĐĐT legal gate vẫn nằm ở US-19/US-25.
>
> **CURRENT AUTOMATED EVIDENCE — 2026-09-20:** final focused real-WebView rerun passed **63/63, 0 failed, 0 skipped** for cart, sales, payment, checkout recovery, orders/history, dynamic QR and permission denial (`us33-current-rerun-final-20260920.trx`). A separate real ESC/POS TCP receipt test passed **1/1** (`us33-receipt-escpos-rerun-20260920.trx`), and the new visible order-detail reprint scenario passed in `remaining-manual-gap-e2e-final-20260920.trx`. Independent provider/physical-printer sign-off is still not implied.

> **RETEST REQUIRED — 2026-09-25 price-override validation:** Order-screen override price/reason `aria-invalid` now emits literal `true`/`false` (previously empty for an invalid reason). Retest blank reason/invalid price on manager and cashier dialogs at desktop/narrow width, keyboard and screen reader, then confirm a valid override still saves reason and order/audit. Focused current WebView override 1/1, cashier approval + cart 6/6 and App contracts 33/33; this does not replace manual US33 retest. No schema/config/secret/backup-format change; deploy updated desktop binary. Owner Product QA; schema 1; 2026-09-25.

> **RETEST REQUIRED — 2026-09-25 full-QR auto-commit:** After PayOS verifies signed reference, exact amount and full funding, checkout auto-saves the paid order without another cashier click; cash, independent card and cash+QR split still require confirmation. Recheck create/edit and restart/recovery, pending/unknown/disabled/error, duplicate status/submit, narrow viewport and order/history/receipt effects on the installed desktop build. Current synthetic Windows WebView QR/payment 10/10 and reconciliation 7/7 verify software behavior. On 2026-09-25 owner confirmed the newly installed full-QR happy path auto-saved after PayOS success without a cashier click (no app version/reference/independent bank statement supplied). Printer/write-failure injection and independent bank certification remain NOT RUN. All US33-01…06 already marked RETEST REQUIRED stay so **for their broader scope**; one confirmed US25 QR happy path does not restore their manual PASS. Owner Product QA; schema 1; desktop binary rebuild, no config/secret/schema/backup-format change. Date: 2026-09-25.

> **RETEST REQUIRED — 2026-09-24 checkout layout:** checkout no longer displays a disabled customer field; attach/change customer in sales, then verify customer snapshot in paid order. Order note moves to a button beside **Đơn hàng** and an editor dialog; Cancel/Escape must not commit, Save must persist after payment/restart, saved order cannot edit note. Normal QR and split QR no longer display the payment reference or redundant QR explanation; PayOS reference remains persisted for reconciliation/retry but is not operator-facing on checkout. WebView targeted evidence: note/customer/payment-switch and saved order 1/1 (`checkout-note-saved.trx`), customer/checkout edge 6/6 (`checkout-customer-edge.trx`), QR/restart 5/5 (`checkout-note-qr-final.trx`), desktop/narrow visual 8/8 (`checkout-note-design.trx`). Historical US33-01..06 evidence is not current sign-off for all downstream/physical cases; US33-02..06 marked RETEST REQUIRED until mapped coverage/manual sign-off. Owner Product QA; app/schema current candidate/1. No schema/config/secret or backup-format change; rebuild desktop; historical data unchanged.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US33-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử `/`, `/checkout`, `/orders`, `/history`, receipt/reprint, cart line note, product search/category, cash/PayOS QR/independent EDC card/cash+QR payment, payment-session recovery và immutable paid-order snapshots. Ngoài phạm vi: table bill operations US-02, financial corrections US-16, cash ledger full US-17.

## Điều kiện tiên quyết

- Hoàn tất [US-00](US-00-STARTUP-AUTH-SESSION-SHIFT.md) và [US-32](US-32-MENU-CATALOG-OPTIONS-COMBOS-VAT.md).
- Có cashier/manager/admin test account; mở ca với opening cash hợp lệ.
- Nếu test printer, dùng preview/loopback hoặc thiết bị đã được phê duyệt theo US-21.

## Dữ liệu kiểm thử

Tạo product `UAT Bạc xỉu`, option `Ít đá`, note tiếng Việt dài, customer synthetic nếu cần. Dùng số tiền VND nhỏ, transaction reference synthetic `UAT-REF-<timestamp>`.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US33-01 | Happy path | Mở `/, /history, receipt preview/printer`; tạo/chuẩn bị đơn UAT-33 takeaway/dine-in, cash/card sandbox; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công, audit/ledger liên quan có actor và lý do nếu màn hình yêu cầu; total/change/payment/order status đúng; receipt snapshot immutable; reprint không tạo ledger mới. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | RETEST REQUIRED | 2026-09-20: current WebView evidence covers cash, QR/card, split payment, history and immutable receipt snapshots. `Paid_order_detail_reprints_the_immutable_receipt_without_mutating_the_order` now opens the visible order dialog, invokes reprint, verifies a single printed Reprint job, and proves both receipt snapshot and paid order remain byte-equivalent. CrossEscPos TCP also passed 1/1. Manual status remains only for physical printer and approved production-provider observation. |
| US33-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | RETEST REQUIRED | 2026-09-20 current focused WebView rerun passed 63/63, superseding the 2026-09-13 evidence. Earlier detail: focused WebView run passed 53/53 with `POS_RUN_WEBVIEW_E2E=1` and `POS_E2E_APP_PATH=C:/tmp/pos-build-us33-observe/.../Pos.App.exe`. Current PayOS-only rerun `payos-only-payment-methods-authoritative.trx` passed 16/16. Relevant cases verify invalid split allocations stay blocked, cash boundaries, independent-EDC card reference/confirmation, PayOS QR requiring provider verification, absence of manual QR and wallet controls, and fail-closed mismatch/unavailable/duplicate/missing outcomes; `WebViewCheckoutEdgeTests.Catalog_changed_after_cart_add_blocks_stale_checkout` checks archived/unavailable catalog items block checkout without creating paid orders; `Empty_cart_direct_checkout_returns_to_sales` checks empty checkout returns safely. |
| US33-03 | Disabled/unavailable | Tắt module/toggle/provider sandbox hoặc mô phỏng unavailable được mô tả trong guide; với feature local luôn bật thì ghi không áp dụng và kiểm route/action fail-closed. | UI thể hiện unavailable rõ ràng, không báo thành công giả, không mutation/audit giả; phần bán hàng/local không liên quan vẫn hoạt động nếu có quyền. | RETEST REQUIRED | 2026-09-20 current focused WebView rerun passed 63/63. Earlier 2026-09-13 focused WebView run also passed. Sales/checkout/history are core local features with no feature toggle. `payos-only-payment-methods-authoritative.trx` verifies PayOS unavailable/mismatch/duplicate/missing evidence cannot create a false paid order while cash and independent EDC remain available; catalog unavailable behavior is covered by `Catalog_changed_after_cart_add_blocks_stale_checkout("unavailable"/"archive")`, which shows the item no longer sells, keeps confirm disabled, returns to sales, and leaves `/orders` empty; `Empty_cart_direct_checkout_returns_to_sales` verifies direct `/checkout` with no cart does not create a fake success. |
| US33-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `/, /history, receipt preview/printer`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | RETEST REQUIRED | 2026-09-20 current focused WebView rerun passed all included sales/orders/history denial parameters. Earlier 2026-09-13 focused WebView run also passed. `WebViewUserTests.Settings_manager_without_sales_access_cannot_open_sales_or_create_an_order` verifies an account without `SalesAccess` cannot open `/` or create an order; `WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied` covers protected `/orders` and `/history` route denial/navigation hiding for cashier. |
| US33-05 | Restart/offline | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | RETEST REQUIRED | 2026-09-20 current focused WebView rerun passed 63/63. Earlier 2026-09-13 focused WebView run also passed. `payos-only-payment-methods-authoritative.trx` verifies PayOS pending/unknown recovery across restart, exact-once verified settlement, and independent-EDC card persistence; `Rapid_confirmation_creates_only_one_paid_order` also restarts after double-click confirmation and verifies a single paid row remains. |
| US33-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; nếu có bản ghi paid/published/posted thì thử sửa cùng version/revision. | Recovery rõ ràng; kết quả đúng một lần; bản ghi bất biến không bị sửa ngầm; không double cash/order/stock/point/invoice/ticket/export. | RETEST REQUIRED | 2026-09-20 current focused WebView rerun passed 63/63. Earlier 2026-09-13 focused WebView run also passed. `Rapid_confirmation_creates_only_one_paid_order` dispatches two confirmation clicks and verifies exactly one paid order before/after restart; `Leaving_empty_payment_session_unlocks_bill_without_creating_order` verifies checkout/back recovery creates no order; `Changed_cart_uses_new_payment_snapshot_and_updated_total` verifies changed cart snapshots the new total; stale catalog and invalid split tests verify retries/errors do not create partial paid records. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/, /history, receipt preview/printer`.
- **Dữ liệu synthetic tối thiểu:** đơn UAT-33 takeaway/dine-in, cash, independent-EDC card và PayOS test mode. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** tạo cart bằng selector **Hình thức phục vụ** (`Mang đi` hoặc bàn), selector **Danh mục món** và ô **Tìm món**; chỉnh line/discount/customer; chạy cash, independent-EDC card, PayOS QR và cash+PayOS QR; in/reprint receipt; tìm order history. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** total/change/payment/order status đúng; receipt snapshot immutable; reprint không tạo ledger mới. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu orders, history, receipt, cash drawer event, cash ledger sale/change, reports, customer history, stock/loyalty/coupon nếu các module đang bật. Paid snapshot không đổi khi sửa catalog sau đó.

## Dọn dẹp

Không xóa paid orders. Mark evidence synthetic, close shift nếu cần và archive catalog data test sau khi đối chiếu.

## Automated test mapping

- Core: `PaymentTests`, `SqliteOrderStoreTests`, `ReceiptTests`, `ReceiptCompletionTests`, `CashDrawerEventStoreTests`, `DailyRevenueReportTests`.
- App: `CheckoutTests`, `TransactionHistoryTests`, `OrderDetailDialogTests`, `OrderScreenConfiguratorTests`.
- WebView: `WebViewCartTests`, `WebViewPaymentTests`, `WebViewCheckoutEdgeTests`, `WebViewDynamicQrTests`, `WebViewHistoryTests`, `WebViewSalesTests.Cash_checkout_rejects_underpayment_and_records_order_in_history`, `WebViewReportTests`.

## Automated evidence — 2026-09-13 requested WebView run

- Earlier broad run over `WebViewSalesTests|WebViewPaymentTests|WebViewHistoryTests` was **not passing** in the mixed requested group because checkout/payment flows sometimes landed on `Thanh toán` with empty order code and disabled confirmation.
- Superseding focused rerun for US33-02..US33-06 on 2026-09-13 after the sales selector UI change: `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-build-sales-ui-selectors/Debug/net10.0-windows10.0.19041.0/win-x64/Pos.App.exe dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-build --filter "FullyQualifiedName~WebViewPaymentTests|FullyQualifiedName~WebViewCheckoutEdgeTests|FullyQualifiedName~WebViewHistoryTests|FullyQualifiedName~WebViewUserTests.Settings_manager_without_sales_access_cannot_open_sales_or_create_an_order|FullyQualifiedName~WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied" -v:minimal` — **53/53 passed** in 8m25s.
- US33-01 still needs broader manual/provider/receipt observation as noted in its row; US33-02..US33-06 now have focused automated WebView evidence.

## Automated evidence — 2026-09-20 current-tree rerun

- `TestResults/us33-current-rerun-final-20260920.trx`: **63 passed / 0 failed / 0 skipped** in 7m38s against the rebuilt current `Pos.App`. The selection covered all `WebViewCartTests`, `WebViewPaymentTests`, `WebViewCheckoutEdgeTests`, `WebViewHistoryTests`, `WebViewSalesTests`, `WebViewDynamicQrTests`, plus the two mapped sales/orders/history permission tests.
- The first aggregate attempt was **62 passed / 1 failed** because `Combined_history_filters_clear_to_defaults_but_keep_selected_date` clicked reset before the 250 ms debounced search binding had reached Blazor. The test now waits for the filter-reset action produced by that binding; its isolated rerun passed **1/1**, then the complete 63-case selection passed. The failed attempt is diagnostic only, not passing evidence.
- `TestResults/us33-receipt-escpos-rerun-20260920.trx`: **1 passed / 0 failed / 0 skipped** in 9 seconds for `Paid_order_prints_once_through_real_cross_escpos_tcp_emulator`; the app sent one actual ESC/POS stream, preserved Vietnamese receipt text and produced exactly one parsed receipt/cut.
- `TestResults/remove-wallet-payment-final.trx`: **19 passed / 0 failed / 0 skipped** after removing the wallet payment method. It covers cash, QR, card, split payment, boundaries, restart/recovery and explicitly proves wallet is absent from checkout and Settings.
- `TestResults/remove-wallet-core-final.trx`: **73 passed / 0 failed / 0 skipped** across payment, close-shift, settings, reservation, revenue and SQLite-order contracts. Persisted enum values remain stable; legacy numeric wallet value `3` is normalized to QR transfer.
- `TestResults/remove-wallet-design-final.trx`: **23 passed / 0 failed / 0 skipped** across the complete design/accessibility WebView class after removing the checkout method. Focused app accessibility/redesign contracts passed **19/19** in `remove-wallet-ui-contracts-final.trx`.
- `TestResults/remaining-manual-gap-e2e-final-20260920.trx`: **3 passed / 0 failed / 0 skipped** includes `Paid_order_detail_reprints_the_immutable_receipt_without_mutating_the_order`, which drives the visible reprint action and verifies exactly one printed reprint job without changing the saved receipt snapshot or paid order.
- This focused selection is sufficient for the current US-33 local sales-to-receipt software flow. Deferred: full WebView suite, physical receipt printer/drawer validation and production-provider settlement; these remain not run by this change.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Manual/offline QR/card không chứng minh provider settlement thật. Production payment reconciliation thuộc US-25; HĐĐT legal issuance thuộc US-19; physical receipt hardware thuộc US-21.

> 2026-09-20: the post-removal payment regression passed 19/19, supplementing the current-tree 63/63 WebView baseline and visible reprint E2E. Physical receipt hardware and production provider settlement remain outside this automated evidence.
