# US-27 — Khuyến mãi, coupon và loyalty live

> **2026-10-04 compiler-bridge retest — still RETEST REQUIRED:** corrected POS host observer to compile only live topmost added roots; real-WebView old/new regression proves 501 overlapping scans versus1 for a parent+500-child batch. All seven Promotions native tests passed in expanded **47/48, 1 FAILED, 0 skipped** (`compiler-bridge-expanded-native.trx`), alongside mobile and Pricing. The remaining mobile Cart→Checkout failure is an explicit bill-changed/payment-lock gateway rejection, not Promotions heading/editor latency, and is not accepted. Existing Android checks predate this shared-host change; rerun touch/keyboard plus manual create/edit/validation/calendar/coupon/restart/permission/disabled/recovery/downstream usage cases. No schema/config/secret/backup/operator-flow change. [Scope, original evidence and caveats](../MOBILE-NAVIGATION-E2E.md).

> **2026-10-04 render/readiness retest — still NOT manual acceptance:** promotion editor dialogs now mount on first use rather than during the route's first render. Native WebView focused suite **9/9 PASS, 0 skipped** (`promotion-nav-checkout-e2e-final.trx`), including fresh-session Promotions tile, feature-toggle persistence, promotion CRUD/restart, and live coupon release→reopen→cash-paid exactly once. A route probe measured Promotions route admission at 22 ms while a later MutationObserver reported the heading >23 s later; this narrowed the delay to post-admission processing, not admission authorization/storage. The latter measurement is observer delivery, not an exact insertion timestamp: earlier compiler work can delay callbacks and paint. The deferred-dialog change passed the focused group, but no controlled old/new benchmark proves it was the sole cause. Manual US27 remains RETEST REQUIRED; no Android/physical/UAT claim. **Subsequent clean expanded run was 36/39, with 3 unresolved failures** (`nav-promotions-clean-native-final.trx`): Pricing heading in the every-tile loop, coupon editor field readiness in live-cart setup, and Sales return after paid coupon/loyalty setup. The focused 9/9 is not broad acceptance; do not restore manual PASS.

> **2026-09-25 E2E rerun:** Promotion 7/7 (`us-retest-27-28-32-20260925.trx`); [chi tiết](RETEST-E2E-20260925.md). Manual US27 RETEST REQUIRED, chưa kiểm đồng bộ đa máy/provider.

> **2026-09-25 entitlement/write update — US27 RETEST REQUIRED:** Signed subscription interface gating now affects coupon reservation/promotion evaluation and persisted usage; test Mini/Lite/Standard/Pro, invalid/expired periods, interface bypass, restart and recovery. Compensation operations (release/reverse/consume already-funded reservations) intentionally remain possible to avoid lost customer funds. Core module-write boundary 2/2; Windows MAUI legacy pricing/inventory/loyalty 3/3 (`subscription-writes-legacy-flows.trx`) and signed tiers + QR + coupon 3/3 (`subscription-write-payos-regression.trx`). This is not a comprehensive raw SQLite or current signed-tier E2E. Owner Product QA; dev/schema 1; pilot OFF; no new config/secret/schema, back up before desktop rebuild/restart.



> **2026-09-25 — RETEST REQUIRED (US27):** Signed subscription gates now hide selected in-page actions and deny the table/customer write interfaces after expiry or on a missing module. Sales promo/coupon/loyalty controls and automatic kitchen dispatch change with the tier; verify Mini/Lite/Standard/Pro, invalid/expired licence, staff permissions, direct store/actions, retry/restart and no partial SQLite writes. Core 31/31 focused (including table/customer denial and kitchen skip), Windows MAUI synthetic signed tier/actions 1/1 (`subscription-actions-second.trx`); raw SQLite and other background writers are **not fully gated**. Historical PASS below is not current evidence. Owner Product QA, dev/schema 1, rebuild/restart desktop, backup before update; no config/secret/schema changes.

**Capability:** US-27 — Khuyến mãi, coupon và loyalty live · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: checklist này là UAT chi tiết cho màn hình thật `/promotions`, bán hàng `/`, lịch sử `/history` và receipt. Chưa có xác nhận thủ công độc lập; không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.

## Mục đích nghiệp vụ

US-27 cần để cửa hàng chạy giảm giá/coupon/loyalty ngay khi bán hàng mà không cần thu ngân tự tính tay. Case quan trọng nhất là: rule nào thắng, coupon có bị dùng hai lần không, điểm loyalty reserve/consume/release đúng chưa, và receipt/report/audit có giải thích được số tiền giảm hay không.

## Cách dùng checklist

1. Dùng database/profile UAT riêng, không dùng dữ liệu thật.
2. Chạy theo thứ tự `US27-01` đến `US27-12`. Nếu một case fail, dừng các case phụ thuộc và ghi issue.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử cấu hình và áp dụng **promotion**, **coupon**, và **loyalty live**:

- `/promotions`: tạo/sửa, bật/tắt promotion và coupon (build hiện tại lưu active trực tiếp, không có trường lý do hoặc bước publish riêng).
- `/customers`: tạo khách loyalty nếu cần.
- `/`: cart bán hàng, attach customer, nhập coupon, redeem điểm, cancel/retry/pay.
- `/history`: đối chiếu paid/cancel/reversal, receipt và audit.

Ngoài phạm vi: campaign marketing production, gửi SMS/email thật, tích hợp provider bên ngoài, e-invoice production hoặc tuyên bố GA. Nguồn cấu hình môi trường duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Tài khoản quản lý có `PromotionsManage`, `SalesAccess`, `CustomersManage` nếu cần tạo khách, và quyền refund/cancel nếu test reversal.
- Tài khoản cashier thiếu `PromotionsManage` để kiểm permission denial.
- Mở ca bán hàng nếu app yêu cầu.
- Có ít nhất 2 món active trong menu. Nếu chưa có, tạo synthetic trước khi chạy.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử chuẩn

| Loại | Giá trị |
|---|---|
| Món A | `Trà promo UAT-US27`, giá `50.000 ₫` |
| Món B | `Bánh promo UAT-US27`, giá `30.000 ₫` |
| Khách loyalty | `Khách loyalty UAT-27`, SĐT synthetic `0900002727`, có đủ điểm để redeem `10` điểm nếu policy yêu cầu |
| Coupon fixed | Code nhập ở cart `UAT27-10K`, giảm `10.000 ₫`, giới hạn 1 lần/order và 1 lần/customer nếu UI hỗ trợ |
| Promotion hóa đơn | Rule `UAT27-BILL10`, giảm `10%` toàn hóa đơn khi subtotal tối thiểu `80.000 ₫` |
| Promotion bill phụ | Rule `UAT27-BILL5`, giảm `5%` hóa đơn khi subtotal tối thiểu `80.000 ₫`, dùng để kiểm priority/stacking nếu cần |
| Loyalty redeem | Redeem `5` điểm hoặc số điểm nhỏ tương đương; ghi rõ tỷ lệ điểm theo policy hiện tại |

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả phải kiểm tra | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US27-01 | Happy path — tạo coupon fixed | 1) Vào `/promotions`. 2) Bấm **Thêm coupon**. 3) Nhập mã `UAT27-10K`, tên hiển thị, loại **Số tiền cố định**, giá trị `10000`, ngày hiệu lực hôm nay → +30 ngày, giờ `00:00–23:59`, usage limit `1`, bật **Đang bật**. 4) Lưu coupon. 5) Refresh `/promotions` hoặc mở lại record. | Coupon tồn tại ở trạng thái đang bật, giá trị đúng `10.000 ₫`. Màn hình hiện lại coupon sau refresh. Coupon chưa tạo ledger hoặc order khi chưa bán. | RETEST REQUIRED | Manual 2026-09-13: user confirmed US27-01 OK; guide corrected because current coupon UI has no reason field. 2026-09-23: shared PosDatePicker/Calendar day callback and cross-month navigation changed; manually retest date selection, save, restart and downstream on the current build. |
| US27-02 | Tạo promotion hóa đơn 10% | 1) Vào `/promotions`. 2) Bấm **Thêm promotion**. 3) Nhập tên `UAT27-BILL10`, loại **Theo phần trăm**, giá trị `10`, đơn tối thiểu `80000`, ưu tiên `10`, ngày/giờ hiệu lực cùng coupon. 4) Ở **Nhóm cộng dồn**, chọn nhóm có sẵn như **Mặc định/Hóa đơn/Happy hour** hoặc chọn **Tùy chỉnh…** rồi nhập tên nhóm riêng. 5) Nếu muốn cộng với coupon/rule cùng nhóm, bật **Cho cộng dồn cùng nhóm** theo policy cần test. 6) Lưu promotion và refresh. | Rule active, hiển thị trong **Danh sách promotion** với giảm `10%`, điều kiện từ `80.000 ₫`, version/priority đúng. Nhóm cộng dồn không còn là text `default` khó hiểu; người dùng chọn từ danh sách hoặc nhập custom có chủ ý. Lưu ý: build hiện tại chỉ có promotion cấp hóa đơn theo minimum spend/stacking; không có selector để tạo promotion riêng cho một món. | RETEST REQUIRED | Manual 2026-09-13: user confirmed US27-02 OK after group-combobox clarification and bill-level promotion guidance. 2026-09-23: shared PosDatePicker/Calendar day callback and cross-month navigation changed; manually retest date selection, save, restart and downstream on the current build. |
| US27-03 | Coupon + promotion hóa đơn áp live trong cart | 1) Vào `/`. 2) Thêm 1 món A và 1 món B để subtotal đạt `80.000 ₫`. 3) Nhập coupon `UAT27-10K`. 4) Attach khách `Khách loyalty UAT-27` nếu UI yêu cầu tracking coupon. 5) Quan sát cart trước thanh toán. | Promotion hóa đơn `10%` áp trên cart đạt minimum; coupon fixed giảm thêm `10.000 ₫` nếu stacking policy cho phép. Cart hiển thị tên rule/coupon, số tiền giảm, subtotal và total rõ ràng; không kỳ vọng chọn riêng món A vì UI hiện không hỗ trợ item-scope promotion. | RETEST REQUIRED | Manual 2026-09-13: user confirmed US27-03 OK. 2026-09-23: shared PosDatePicker/Calendar day callback and cross-month navigation changed; manually retest date selection, save, restart and downstream on the current build. |
| US27-04 | Loyalty redeem live và thứ tự tính | 1) Với cart ở US27-03, redeem `5` điểm hoặc số điểm nhỏ. 2) Không thanh toán ngay; ghi total trước/sau redeem. 3) Kiểm tra dòng loyalty trong cart. | Điểm được reserve/giữ chỗ nhưng chưa consume khi chưa paid. Total giảm đúng theo tỷ lệ policy. Thứ tự tính rõ: promotion hóa đơn/coupon/loyalty discount trước service charge/VAT nếu các module đó đang bật. | RETEST REQUIRED | 2026-09-13 `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-build-us27-final/.../Pos.App.exe dotnet test ... --filter FullyQualifiedName~WebViewPromotionTests.Loyalty_redeem_live_reserves_points_and_discounts_exact_amount_before_payment` — passed 1/1. Exact cart: subtotal `100.000 ₫`, coupon `-10.000 ₫`, loyalty `-5.000 ₫`, promotion recalculated `-9.500 ₫`, VAT `6.040 ₫`, total `81.540 ₫`; ledger has reserve `-5`, no redeem before paid, available points `95`. 2026-09-25: subscription module/action/write change; retest on this build. |
| US27-05 | Consume khi paid và receipt/history | 1) Thanh toán tiền mặt thành công. 2) Ghi mã order `ORD-...`. 3) Mở `/history` và receipt. | Coupon chuyển sang consumed đúng 1 lần cho order. Loyalty ledger có debit redeem và earn nếu policy cho earn sau paid; không ghi earn khi order chưa paid. Receipt/history tách từng discount/coupon/loyalty, total khớp cart. | RETEST REQUIRED | 2026-09-13 `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-e2e-us27-05/Debug/net10.0-windows10.0.19041.0/win-x64/Pos.App.exe dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-restore --filter FullyQualifiedName~WebViewPromotionTests.Live_cart_applies_promotion_and_coupon_reserves_releases_then_consumes_once -p:BuildTailwind=false -p:BaseOutputPath=C:/tmp/pos-e2e-us27-05/ -v:minimal` — passed 1/1; covers promotion + coupon live cart, invalid coupon feedback, checkout reserve/release/re-reserve, cash payment, and coupon usage consumed exactly once (`1 / ∞`). 2026-09-25: subscription module/action/write change; retest on this build. |
| US27-06 | Release khi cancel trước paid | 1) Tạo cart mới với món A, coupon `UAT27-10K` hoặc coupon test mới nếu coupon đã consumed. 2) Attach khách và redeem điểm. 3) Cancel/clear order trước payment. 4) Tạo cart lại dùng cùng coupon/điểm. | Reserve coupon/điểm được release vì order chưa paid. Có thể dùng lại trên cart mới. Không có paid order, cash movement, stock movement, loyalty debit/earn hoặc invoice. | RETEST REQUIRED | 2026-09-13 fixed loyalty reservation idempotency for cancel/reuse and reran `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-build-us27-final/Debug/net10.0-windows10.0.19041.0/win-x64/Pos.App.exe dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-restore --no-build --filter FullyQualifiedName~WebViewPromotionTests.Coupon_and_loyalty_release_before_payment_allows_exact_reuse_without_paid_side_effects -v:minimal` — passed 1/1. Also reran US27-04/06/07 together — passed 3/3. 2026-09-25: subscription module/action/write change; retest on this build. |
| US27-07 | Reversal/refund sau paid | 1) Chọn paid order từ US27-05 trong `/history`. 2) Thực hiện void/refund/reversal theo quyền. 3) Mở lại customer ledger và coupon usage. | Reversal ghi đúng một lần cho từng ledger gốc: coupon usage về `0`; redeemed points được hoàn `+5` đúng một lần; earned points của đơn paid bị clawback `-755` đúng một lần; available points quay về `100`, không double refund. Receipt/history hiển thị order gốc và reversal liên kết nhau. | RETEST REQUIRED | 2026-09-13 `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-build-us27-final/Debug/net10.0-windows10.0.19041.0/win-x64/Pos.App.exe dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-restore --no-build --filter FullyQualifiedName~WebViewPromotionTests.Paid_coupon_and_loyalty_refund_reverses_usage_once_with_exact_ledgers -v:minimal` — passed 1/1 after clarifying that refund reverses both original reserve and earn ledger rows once. 2026-09-25: subscription module/action/write change; retest on this build. |
| US27-08 | Invalid/boundary validation | Thử lần lượt: A) code coupon trống/ngắn dưới 3 ký tự; B) code trùng `UAT27-10K`; C) giá trị âm; D) percent > 100; E) ngày kết thúc trước ngày bắt đầu; F) usage limit âm hoặc không phải số; G) coupon hết hạn/disabled nhập vào cart. | Mỗi lỗi field-specific phải hiển thị ngay dưới input liên quan, nhất quán với các dialog khác: ví dụ `Mã coupon phải có ít nhất 3 ký tự.` nằm dưới **Mã coupon**, lỗi giá trị dưới **Giá trị**, lỗi ngày dưới **Kết thúc**. Không tạo rule/coupon một phần; cart/order/cash/loyalty/stock không đổi. Coupon hết hạn/disabled không được reserve. | RETEST REQUIRED | 2026-09-13 `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-build-us27-final/Debug/net10.0-windows10.0.19041.0/win-x64/Pos.App.exe dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-restore --no-build --filter FullyQualifiedName~WebViewPromotionTests.Promotion_invalid_values_stay_open_and_cancel_does_not_create_rule -v:minimal` — passed 1/1. Covers invalid promotion fields staying in dialog, cancel not creating a rule, and coupon code `AB` rendering `Mã coupon phải có ít nhất 3 ký tự.` as a field-local `FieldError` under **Mã coupon**. 2026-09-25: subscription module/action/write change; retest on this build. |
| US27-09 | Disabled/unavailable và stacking/exclusion rõ ràng | 1) Tạo hoặc chỉnh rule bill `UAT27-BILL5` giảm `5%` với minimum `80.000 ₫`. 2) Đặt cùng **Nhóm cộng dồn** với `UAT27-BILL10`, sau đó thử lại với nhóm khác. 3) Bán cart đạt minimum với promotion hóa đơn + coupon. 4) Bật/tắt **Cho cộng dồn cùng nhóm** rồi thử lại. | Cart giải thích rule nào áp, rule nào bị loại và lý do: priority, non-stackable, minimum không đạt hoặc scope không khớp. Không có giảm giá âm hoặc total âm. Nhóm có sẵn/custom được lưu và hiển thị lại sau refresh. | RETEST REQUIRED | 2026-09-13 `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-build-us27-final/Debug/net10.0-windows10.0.19041.0/win-x64/Pos.App.exe dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-restore --no-build --filter FullyQualifiedName~WebViewPromotionTests.Disabled_unavailable_and_stacking_rules_explain_exact_application -v:minimal` — passed 1/1. Covers same-group non-combinable rule exclusion, disabled rule note, minimum-not-met note, different-group stacking applying both 10% + 5%, exact totals `97.200 ₫` then `91.800 ₫`, and no negative discount/total. 2026-09-25: subscription module/action/write change; retest on this build. |
| US27-10 | Permission denial | 1) Đăng xuất, đăng nhập cashier thiếu `PromotionsManage`. 2) Kiểm nav không có quản lý promotions hoặc action bị disable. 3) Mở trực tiếp `/promotions`. 4) Vẫn bán hàng bình thường nếu có `SalesAccess`, nhưng không tạo/sửa/publish rule. | `/promotions` bị Access denied hoặc readonly đúng thiết kế. Không có mutation/audit create/update từ tài khoản thiếu quyền. Coupon active vẫn có thể được nhập ở cart nếu policy cho cashier dùng coupon. | RETEST REQUIRED | 2026-09-13: `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-e2e-us27-05/... dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --filter FullyQualifiedName~WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied ...` expanded permission run passed 23/23 for `/promotions` protected route/direct navigation; cashier link hidden and direct URL redirected to access denied. 2026-09-25: subscription module/action/write change; retest on this build. |
| US27-11 | Restart/offline local | 1) Sau khi có coupon/rule active và ít nhất 1 order paid, đóng app hoàn toàn. 2) Ngắt mạng nếu không cần provider. 3) Mở lại cùng database/profile. 4) Vào `/promotions`, `/customers`, `/history`, bán thử cart mới. | Rule/coupon/usage/loyalty ledger/order paid vẫn còn trong SQLite local. Offline local vẫn áp rule còn hiệu lực. Restart không tạo order/coupon usage/ledger trùng. | RETEST REQUIRED | 2026-09-13: `WebViewPromotionTests.Promotion_create_edit_cancel_toggle_and_restart_preserve_one_rule` passed in focused WebView run; promotion survives app restart without duplicate and toggle state persists. 2026-09-25: subscription module/action/write change; retest on this build. |
| US27-12 | Failure/retry/recovery — idempotency | 1) Double-click nút áp coupon/redeem/pay nếu UI không tự disable. 2) Retry payment sau lỗi an toàn hoặc đóng/mở app giữa trạng thái pending nếu test harness hỗ trợ. 3) Thử dùng lại coupon đã consumed. | Coupon reserve/consume đúng 1 lần; loyalty debit/earn đúng 1 lần; paid order/cash/stock/report không nhân đôi. Coupon đã consumed bị từ chối rõ ràng. Pending/unknown không tự coi là success. | RETEST REQUIRED | 2026-09-13: `WebViewPromotionTests.Live_cart_applies_promotion_and_coupon_reserves_releases_then_consumes_once` passed; checkout reserve/release/re-reserve and paid consume are idempotent, coupon usage consumed exactly once. 2026-09-25: subscription module/action/write change; retest on this build. |

## Ảnh hưởng liên quan cần đối chiếu

- **Receipt/history:** tách promotion hóa đơn, coupon, loyalty redeem, VAT/service charge nếu bật, và total. Item-scoped promotion chưa có UI trong build hiện tại nên không dùng làm tiêu chí PASS.
- **Report/cash:** doanh thu net/gross, discount summary, cash received/change khớp paid orders; retry không nhân đôi.
- **Stock/recipes:** paid order trừ kho đúng một lần; cancel trước paid không trừ kho.
- **Loyalty:** reserve/consume/release/reversal ledger đúng một lần; earn chỉ sau paid nếu policy đang bật.
- **Audit:** create/update/publish/disable rule, coupon use/reversal có actor và safe summary; không lưu secret/PII thật.
- **E-invoice nếu bật:** invoice/receipt dùng total sau discount đúng; không phát hành invoice cho order cancel trước paid.

## Dọn dẹp

Không xóa ledger/order paid bất biến. Nếu cần giảm nhiễu, disable rule/coupon hoặc để hết hiệu lực thay vì xóa evidence. Phục hồi toggle/provider test, xóa export tạm sau khi giữ evidence đã redaction, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.Core.Tests`: promotion/coupon/loyalty pricing, reserve/consume/release/reversal nếu có test tương ứng.
- Project: `tests/Pos.E2E.Tests`; filter đề xuất `FullyQualifiedName~WebViewPromotionTests` hoặc route `/promotions` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy focused tests impacted area trước; skipped WebView E2E là **chưa chạy**, không tính là PASS.

## Focused E2E rerun — 2026-09-25

Real Windows MAUI WebView with `POS_RUN_WEBVIEW_E2E=1`: promotion lifecycle **7/7** (`tests/Pos.E2E.Tests/TestResults/other-us-promotion-rebuilt-20260925.trx`) and loyalty/pricing/promotion regressions **7/7** (`other-us-loyalty-regression-20260925.trx`). Initial promotion run was **6/7** (`other-us-promotion-final-20260925.trx`) due to test-only stale confirmation button name and success alert being outside a closed dialog; selectors were corrected and complete class rerun passed. This does not establish independently tested live campaigns, external payment or broader manual sign-off; manual statuses remain unchanged.

## Automated evidence — 2026-09-13 requested WebView run

- `POS_RUN_WEBVIEW_E2E=1 dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-restore --filter FullyQualifiedName~WebViewPromotionTests.Live_cart_applies_promotion_and_coupon_reserves_releases_then_consumes_once|FullyQualifiedName~WebViewPromotionTests.Promotion_invalid_values_stay_open_and_cancel_does_not_create_rule -p:BuildTailwind=false -v:minimal` — **2/2 passed**. Evidence covers live cart promotion/coupon reserve-release-consume-once and invalid promotion values/cancel not creating a rule.
- `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-e2e-us27-05/Debug/net10.0-windows10.0.19041.0/win-x64/Pos.App.exe dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-restore --filter FullyQualifiedName~WebViewPromotionTests.Live_cart_applies_promotion_and_coupon_reserves_releases_then_consumes_once -p:BuildTailwind=false -p:BaseOutputPath=C:/tmp/pos-e2e-us27-05/ -v:minimal` — **1/1 passed** after building `src/Pos.App` to `C:/tmp/pos-e2e-us27-05/`; used as automated evidence for US27-05 paid coupon consumption.
- `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-e2e-us27-05/... dotnet test ... --filter "FullyQualifiedName~WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied|FullyQualifiedName~WebViewFnbRoadmapTests.Kitchen_ticket_send_marks_lines_sent_and_allows_additional_ticket_for_new_lines|FullyQualifiedName~WebViewFnbRoadmapTests.Kitchen_station_routes_category_and_preserves_ticket_snapshot|FullyQualifiedName~WebViewFnbRoadmapTests.Kitchen_board_tracks_progress_reprint_and_cancellation_without_resending_old_quantity|FullyQualifiedName~WebViewPromotionTests.Promotion_create_edit_cancel_toggle_and_restart_preserve_one_rule|FullyQualifiedName~WebViewPromotionTests.Live_cart_applies_promotion_and_coupon_reserves_releases_then_consumes_once"` — **17/17 passed**. This supersedes the earlier create/edit/restart blocker for `Happy hour E2E`.
- `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-build-us27-final/Debug/net10.0-windows10.0.19041.0/win-x64/Pos.App.exe dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-restore --no-build --filter FullyQualifiedName~WebViewPromotionTests.Promotion_invalid_values_stay_open_and_cancel_does_not_create_rule -v:minimal` — **1/1 passed**. Evidence covers US27-08 invalid promotion validation and field-local coupon code error under **Mã coupon**.
- `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-build-us27-final/Debug/net10.0-windows10.0.19041.0/win-x64/Pos.App.exe dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-restore --no-build --filter FullyQualifiedName~WebViewPromotionTests.Disabled_unavailable_and_stacking_rules_explain_exact_application -v:minimal` — **1/1 passed**. Evidence covers US27-09 stacking/exclusion, disabled/unavailable explanations, and exact cart totals.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.
