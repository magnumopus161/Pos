# US-24 — Price book và service charge

> **RETEST REQUIRED — 2026-12-11 Uno pricing editor layout:** price-book/service-charge date/time and charge inputs now use two-column rows with shared ComboBox text/arrow spacing. Retest create/edit, long timezone/rule names, invalid/disabled, preview/publish, restart and narrow/desktop. Existing price-book publish Uno E2E remains FAIL with status Draft; no manual PASS restored. No schema/config/backup impact.

> **2026-10-10 LAN draft repricing — RETEST REQUIRED:** LAN draft save evaluates current published price-book/service-charge rules on the Server; preparation/settlement revalidate stored snapshots. Prior focused App 139/139 and native `LanDraftBill` 22/22 evidence predates authorization/read-policy/remote-method changes and is historical, not current acceptance. The pre-strict combined App pricing/checkout/dispatcher regression 153/153 is historical for the final DTO/adapter; final strict App/Core selection passes 68/68 and 19/19 and pre-Round48 strict-source native draft/preparation E2Es passed 47/47, 0 skipped and now need current-source retest after the Round48 E2E startup-guard change (see [LAN draft acceptance](../LAN-DRAFT-BILL.md)); the broader 54-case selection was 53/54 with one transient local-sale back-button timeout, which passed 1/1 in isolation. Manual US24-13 remains required. Existing local pricing UI PASS rows remain historical for this LAN path. No config/schema/backup-format change; see [LAN draft acceptance](../LAN-DRAFT-BILL.md).

> **2026-10-04 compiler-bridge impact — RETEST REQUIRED:** changed shared POS host observer to deduplicate overlapping live added subtrees, retaining connected-move/disconnected teardown semantics. All eight native Pricing tests passed with unchanged deadlines in expanded **47/48** mobile/promotion/pricing selection (`compiler-bridge-expanded-native.trx`); the one failure is mobile Cart→Checkout gateway conflict. Independent manual create/edit/validation/date-calendar/time-zone selection/persistence/restart/permission/disabled/failure-recovery and downstream totals/audit checks remain required. Owner Product QA; dev1.0.0/schema1. No config/secret/schema/backup/operator-flow impact; rebuild/restart needed. [Evidence and limitations](../MOBILE-NAVIGATION-E2E.md).

> **2026-09-25 E2E rerun:** Pricing 8/8 (`us-retest-19-20-23-24-25-20260925.trx`); [chi tiết](RETEST-E2E-20260925.md). Manual/independent US24 RETEST REQUIRED, không tự khôi phục PASS.

> **2026-09-25 entitlement/write update — US24 RETEST REQUIRED:** Signed subscription interface gating now affects advanced price/service-charge publishing and financial audit; test Mini/Lite/Standard/Pro, invalid/expired periods, interface bypass, restart and recovery. Compensation operations (release/reverse/consume already-funded reservations) intentionally remain possible to avoid lost customer funds. Core module-write boundary 2/2; Windows MAUI legacy pricing/inventory/loyalty 3/3 (`subscription-writes-legacy-flows.trx`) and signed tiers + QR + coupon 3/3 (`subscription-write-payos-regression.trx`). This is not a comprehensive raw SQLite or current signed-tier E2E. Owner Product QA; dev/schema 1; pilot OFF; no new config/secret/schema, back up before desktop rebuild/restart.


**Capability:** US-24 — Price book và service charge · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: hướng dẫn này đã được làm rõ để UAT theo màn hình thật `/pricing`, `/`, `/history` và receipt. Chưa có xác nhận thủ công độc lập; không dùng tài liệu này để suy ra chứng nhận production, thiết bị hoặc máy sạch.

> **2026-09-25 pricing E2E:** WebViewPricingTests **7/8** (`other-us-pricing-20260925.trx`), failing only an obsolete test assertion looking for a dialog alert when the reason error is field-local. A corrected targeted assertion exposed `aria-invalid=""` (not the required `"true"`); the order-screen price and reason controls were fixed to emit explicit strings. Rebuilt app/test, focused override **1/1** (`other-us-pricing-override-final-20260925.trx`), cashier manager approval and cart regression **6/6** (`other-us-order-override-regression-20260925.trx`), App contracts **33/33** (`other-us-order-ui-contracts-20260925.trx`). Full rebuilt pricing aggregate then passed **8/8** (`other-us-pricing-complete-20260925.trx`). The original 7/8 is **not** a passing aggregate. Manual US24-07 accessibility/approval retest remains required; no pricing algorithm, schema or configuration changed.

## Cách dùng checklist

1. Dùng database/profile UAT riêng, không dùng dữ liệu thật.
2. Chạy theo thứ tự `US24-01` đến `US24-13`. Nếu một case fail, dừng các case phụ thuộc và ghi issue.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công cấu hình **Price books** và **Phụ thu dịch vụ** tại `/pricing`, sau đó bán thử tại `/` và đối chiếu `/history`/receipt. Mục tiêu là xác minh:

- Bảng giá theo kênh bán, chi nhánh `*`, thời gian hiệu lực, giờ hiệu lực, priority và version.
- Phụ thu phần trăm/cố định, đơn tối thiểu, taxable/non-taxable, nhóm xung đột và cộng dồn.
- Thứ tự tính tiền cố định: **giá niêm yết → price book → giảm giá → phụ thu → VAT**.
- Đơn paid giữ snapshot giá/phụ thu/override reason; sửa rule sau đó không làm đổi đơn cũ.
- Permission denial, validation, restart/offline local và retry/recovery.

Ngoài phạm vi: cấu hình thuế pháp lý thực tế, provider thanh toán production, e-invoice production, chính sách giá đa chi nhánh phức tạp ngoài `BranchId = *`, hoặc tuyên bố GA. Nguồn cấu hình môi trường duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Đăng nhập tài khoản quản lý có `PricingManage`, `SalesAccess`, `OrdersView`, `PriceOverride` nếu test override.
- Có một tài khoản cashier thiếu `PricingManage` để kiểm tra permission denial.
- Bật các module liên quan đang dùng trong flow bán hàng; mở ca nếu màn hình yêu cầu.
- Có ít nhất một món active trong menu. Nếu chưa có, tạo món synthetic ở màn menu trước khi chạy.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử chuẩn

Dùng đúng dữ liệu này để dễ đối chiếu:

| Loại | Giá trị |
|---|---|
| Món | `Trà pricebook UAT-US24` |
| Giá niêm yết | `100.000 ₫` |
| Price book 1 | Code `PB-US24-LOW`, tên `Bảng giá US24 thấp`, giá món `80.000 ₫`, priority `10`, kênh `Mang đi`, branch `*`, múi giờ giữ mặc định theo máy nếu không cần đổi, hiệu lực hôm nay → +30 ngày, giờ `00:00–23:59`, version `1` |
| Price book 2 | Code `PB-US24-HIGH`, tên `Bảng giá US24 ưu tiên`, giá món `70.000 ₫`, priority `20`, cùng phạm vi với book 1 |
| Phụ thu phần trăm | Code `SC-US24-10`, tên `Phí phục vụ US24 10%`, loại `Phần trăm`, giá trị `10`, VAT `Taxable`, đơn tối thiểu `0`, priority `10`, group `service`, không cộng dồn |
| Phụ thu cố định | Code `SC-US24-5000`, tên `Phí hộp US24`, loại `VND cố định`, giá trị `5000`, VAT `Non-taxable`, đơn tối thiểu `0`, priority `5`, group `packaging`, cho cộng dồn |
| Lý do thay đổi | `UAT US24` |
| Order evidence | Ghi mã đơn `ORD-...`, tổng tiền, dòng giá/phụ thu/thuế trên receipt hoặc history |

Công thức đối chiếu cơ bản khi bán 1 món, không discount, VAT mặc định theo cấu hình hiện tại:

- Nếu chỉ có `PB-US24-LOW` và `SC-US24-10`: subtotal phải là `80.000 ₫`; service charge taxable là `8.000 ₫`; VAT tính trên `80.000 + 8.000` nếu VAT đang bật.
- Nếu phát hành thêm `PB-US24-HIGH` cùng phạm vi: price book priority `20` thắng, subtotal phải là `70.000 ₫`.
- Nếu thêm `SC-US24-5000` group khác và cho cộng dồn: tổng phụ thu = phần trăm sau discount + `5.000 ₫`; `5.000 ₫` không đi vào cơ sở VAT.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả phải kiểm tra | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US24-01 | Happy path — tạo price book nháp | 1) Vào `/pricing`. 2) Bấm **Bảng giá**. 3) Nhập `PB-US24-LOW`, tên, branch `*`. 4) Kiểm tra combobox **Múi giờ** đã mặc định là múi giờ của máy; chỉ đổi nếu test cross-timezone. 5) Chọn ngày hiệu lực và nhập giờ `00:00–23:59` bằng library `Input Type="time"` theo example `DatePickerTime`, không nhập được chữ. 6) Nhập priority `10`, version `1`. 7) Bật chỉ kênh **Mang đi**. 8) Chọn món `Trà pricebook UAT-US24`, nhập giá `80000`, bấm **Thêm/cập nhật món**. 9) Nhập lý do `UAT US24`. 10) Bấm **Lưu nháp**. | Dialog đóng; danh sách Price books có rule `PB-US24-LOW · v1 · ưu tiên 10`, trạng thái **Nháp**. Audit gần đây có action Create/Update với actor và lý do. Chưa ảnh hưởng giá bán vì chưa phát hành. Múi giờ lưu đúng giá trị đã chọn/mặc định của máy, nhãn rút gọn/ellipsis không tràn khỏi dialog; control giờ dùng library `Input Type="time"` theo example `DatePickerTime`, không nhập chữ. | RETEST REQUIRED | 2026-09-13: user confirmed `US24-01 ok` after manual UAT. 2026-09-23: shared PosDatePicker/Calendar day callback and cross-month navigation changed; manually retest date selection, save, restart and downstream on the current build. |
| US24-02 | Happy path — preview và phát hành price book | 1) Mở lại rule `PB-US24-LOW`. 2) Bấm **Xem xung đột**. 3) Không sửa field sau preview. 4) Bấm **Phát hành**. | Nếu không có rule trùng, preview hiện **Không có xung đột trong phạm vi hiệu lực.**; publish thành công; trạng thái là **Đã phát hành**. Nếu có xung đột ngoài dữ liệu chuẩn, preview chỉ rõ rule thắng và resolution; tester ghi lại rồi quyết định cleanup hoặc tiếp tục. | RETEST REQUIRED | 2026-09-13: user confirmed `US24-02 ok` after manual UAT. 2026-09-23: shared PosDatePicker/Calendar day callback and cross-month navigation changed; manually retest date selection, save, restart and downstream on the current build. |
| US24-03 | Happy path — tạo phụ thu 10% taxable | 1) Bấm **Phụ thu**. 2) Nhập `SC-US24-10`, tên, loại **Phần trăm**, giá trị `10`, VAT **Taxable**, đơn tối thiểu `0`, branch `*`, giữ múi giờ mặc định của máy, ngày/giờ hiệu lực như trên, priority `10`, group `service`, tắt **Cho cộng dồn**. 3) Bật chỉ kênh **Mang đi**. 4) Nhập lý do `UAT US24`. 5) Bấm **Xem xung đột** rồi **Phát hành**. | Phụ thu xuất hiện trạng thái **Đã phát hành**; audit có lý do. Preview không báo xung đột trong group `service` nếu không có rule cùng group/trùng thời gian. | RETEST REQUIRED | 2026-09-13: user confirmed `US24-03 ok` after manual UAT. 2026-09-23: shared PosDatePicker/Calendar day callback and cross-month navigation changed; manually retest date selection, save, restart and downstream on the current build. |
| US24-04 | Giá/phụ thu áp dụng khi bán và snapshot vào đơn | 1) Vào `/`. 2) Chọn kênh/luồng bán **Mang đi** nếu UI có chọn kênh. 3) Thêm 1 `Trà pricebook UAT-US24`. 4) Kiểm tra cart trước thanh toán. 5) Thanh toán tiền mặt đủ tiền, ghi mã `ORD-...`. 6) Mở `/history` hoặc chi tiết đơn/receipt. | Cart dùng giá `80.000 ₫`, không phải giá niêm yết `100.000 ₫`. Có dòng phụ thu `SC-US24-10`/phí phục vụ `8.000 ₫` hoặc tên tương ứng. Receipt/history tách base price, discount nếu có, service charge, VAT và total. Chi tiết đơn lưu applied price rule id/code và service charge snapshot. | RETEST REQUIRED | 2026-09-21: `Contextually_priced_new_bill_opens_checkout_and_cart_clear_starts_another_bill` passed 1/1 (`bill-priced-checkout-fix-authoritative.trx`), proving a contextually priced bill opens checkout without stale-snapshot rejection and clearing its loaded cart starts a blank workspace while preserving the saved bill. Focused Core bill/payment coverage passed 24/24 (`bill-payment-snapshot-fix-final.trx`). Earlier 2026-09-13 pricing/restart WebView evidence also passed. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US24-05 | Priority/xung đột price book | 1) Tại `/pricing`, tạo `PB-US24-HIGH` cùng món/kênh/phạm vi với giá `70000`, priority `20`, version `1`. 2) Bấm **Xem xung đột**. 3) Phát hành. 4) Bán thử 1 món mới. | Preview nêu `PB-US24-HIGH` thắng do priority cao hơn. Đơn mới dùng `70.000 ₫`. Đơn cũ từ US24-04 vẫn giữ snapshot `80.000 ₫` khi mở lại history/receipt. | RETEST REQUIRED | 2026-09-13: user confirmed `US24-05 ok` after manual UAT. 2026-09-23: shared PosDatePicker/Calendar day callback and cross-month navigation changed; manually retest date selection, save, restart and downstream on the current build. |
| US24-06 | Service charge fixed + taxable/non-taxable | 1) Tạo `SC-US24-5000` loại **VND cố định**, giá trị `5000`, VAT **Non-taxable**, group `packaging`, bật **Cho cộng dồn**, cùng kênh/phạm vi. 2) Preview và phát hành. 3) Bán thử 1 món mới. | Đơn mới có cả phụ thu 10% theo giá sau price book/discount và phụ thu cố định `5.000 ₫`. VAT chỉ tính trên phần taxable theo cấu hình VAT; fixed non-taxable không làm tăng cơ sở VAT. Empty cart không sinh fixed charge. | RETEST REQUIRED | 2026-09-13: `POS_RUN_WEBVIEW_E2E=1 POS_E2E_STEP_DELAY_MS=1500 dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --filter "FullyQualifiedName~WebViewPricingTests.Fixed_non_taxable_service_charge_stacks_with_percentage_and_empty_cart_has_no_fixed_charge|FullyQualifiedName~WebViewPricingTests.Override_price_recalculates_percentage_service_charge"` passed 2/2; US24-06 test creates 10% taxable + 5.000 ₫ fixed non-taxable service charges, verifies empty cart has no fixed charge and item cart shows 40.000 ₫ price, 4.000 ₫ percentage fee, and 5.000 ₫ fixed fee. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US24-07 | Discount/price override interaction | 1) Với cart có món áp price book, dùng override giá và reason `UAT US24 override`. 2) Với manager có `PriceOverride`, xác nhận trực tiếp. 3) Lặp lại bằng cashier thiếu quyền: để trống, nhập sai rồi nhập đúng manager credential. 4) Thanh toán và kiểm audit. | Price book áp trước; phụ thu phần trăm tính lại trên giá override và không cộng lại option. Cashier không tự duyệt; credential chỉ dùng một lần và mật khẩu không được lưu. Snapshot/audit giữ requester, approver, reason và giá trước/sau. | RETEST REQUIRED | 2026-09-25: order-screen override price/reason now serialize `aria-invalid` as explicit true/false; previous automated evidence needs manual invalid-field accessibility retest (manager/cashier, keyboard/screen reader, narrow layout). Current focused WebView `other-us-pricing-override-final-20260925.trx` 1/1 and `other-us-order-override-regression-20260925.trx` 6/6, App UI contracts 33/33; 2026-09-22 historical delegated-approval E2E 1/1 is not current manual evidence. No price/audit calculation change. |
| US24-08 | Invalid/boundary validation | Thử từng case trong dialog và bấm lưu/preview/publish: A) mã/tên trống; B) không chọn kênh; C) không có món trong price book; D) giá âm hoặc lẻ thập phân; E) ngày đến trước ngày từ; F) cùng ngày nhưng giờ bắt đầu >= giờ kết thúc hoặc giờ bắt đầu/kết thúc sai; G) priority/version không phải số; H) service charge percent âm hoặc quá lớn; I) lý do thay đổi trống nếu UI yêu cầu. | Mỗi case bị chặn bằng lỗi tiếng Việt trong dialog; field-specific errors must render directly under the relevant input, including **Mã rule là bắt buộc.** under **Mã**, date range under **Hiệu lực đến**, and same-day time range under **Giờ kết thúc**. Không ghi một phần; danh sách rule/audit không đổi ngoài các rule hợp lệ đã tạo; baseline tài chính/tồn kho/loyalty không đổi. | RETEST REQUIRED | 2026-09-13: user confirmed `US24-08 ok` after manual UAT of field-local invalid/boundary validation. 2026-09-23: shared PosDatePicker/Calendar day callback and cross-month navigation changed; manually retest date selection, save, restart and downstream on the current build. |
| US24-09 | Disabled/unavailable theo phạm vi | 1) Tạo rule chỉ bật **Tại bàn** hoặc hiệu lực giờ khác hiện tại. 2) Bán **Mang đi** ngay hiện tại. 3) Nếu có feature toggle/pricing unavailable do store lỗi sandbox/loopback trong test harness, thử load `/pricing`. | Rule ngoài kênh/ngoài giờ không áp dụng; cart dùng rule hợp lệ khác hoặc giá niêm yết. Màn hình unavailable/failure rõ ràng nếu store lỗi; không báo lưu thành công giả. Counter offline không liên quan vẫn dùng được. | RETEST REQUIRED | 2026-09-13: `POS_RUN_WEBVIEW_E2E=1 POS_E2E_STEP_DELAY_MS=1500 dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --filter FullyQualifiedName~WebViewPricingTests.Dine_in_only_price_rule_does_not_apply_to_takeaway_cart` passed; creates a **Tại bàn**-only price book then verifies a takeaway cart keeps list price instead of applying the out-of-scope rule. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US24-10 | Permission denial | 1) Đăng xuất, đăng nhập tài khoản thiếu `PricingManage`. 2) Kiểm tra sidebar/nav. 3) Mở trực tiếp `/pricing`. 4) Nếu vẫn thấy nút qua cache, thử lưu/publish. | Link/action quản lý pricing bị ẩn hoặc route hiện **Access denied**. Không đọc/ghi rule nhạy cảm; không tạo audit mutation. Bán hàng thường vẫn hoạt động nếu tài khoản có `SalesAccess`. | RETEST REQUIRED | 2026-09-13: `POS_RUN_WEBVIEW_E2E=1 dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --filter "...WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied&Name~pricing"` trong focused US-24 run — `/pricing` direct-route denied cho cashier, nav **Bảng giá** bị ẩn. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US24-11 | Restart/offline local | 1) Sau khi có rule published và đơn paid, đóng app hoàn toàn. 2) Tắt mạng nếu thuận tiện. 3) Mở lại, đăng nhập, vào `/pricing`, `/`, `/history`. 4) Bán thử thêm 1 món. | Rule/audit vẫn còn vì lưu SQLite local. Đơn cũ giữ snapshot. Bán offline local vẫn áp rule còn hiệu lực; không cần Internet. Restart không tạo audit/publish/đơn trùng. | RETEST REQUIRED | 2026-09-13: `WebViewPricingTests.Published_price_book_and_service_charge_apply_and_survive_restart` passed with `POS_RUN_WEBVIEW_E2E=1`; covers published price book/service charge applying to cart and remaining after app restart/login/open shift. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US24-12 | Failure/retry/recovery | 1) Trong dialog, bấm **Xem xung đột** rồi sửa một field trước khi bấm **Phát hành**. 2) Thử publish lại sau khi preview mới. 3) Với rule đã published, sửa nội dung nhưng giữ nguyên version rồi lưu. 4) Tăng version và lưu lại bản mới. | Publish sau khi sửa mà chưa preview bị chặn với thông báo phải xem xung đột lại. Retry sau preview mới chỉ ghi một kết quả. Rule đã phát hành là bất biến ở cùng version; muốn sửa phải tăng version. Không double audit bất thường, không làm đổi snapshot đơn cũ. | RETEST REQUIRED | 2026-09-13: `WebViewPricingTests.Publish_requires_reason_fresh_preview_and_version_bump_for_published_rules` passed with `POS_RUN_WEBVIEW_E2E=1`; also asserts `/pricing` start/end controls render library `Input type="time"`. 2026-09-25: signed module write/settlement behavior changed; previous PASS historical. |
| US24-13 | LAN draft — authoritative published rules | Từ LAN Client, save bill under a Server-published price book and service charge; compare line price, charge, VAT, total and audit with Server. Change rule before a second draft, then after the first bill is prepared. | Draft uses current rule versions; prepare/settle fail closed on changed snapshots without creating duplicate order/payment. Replays preserve the original receipt. Verify all downstream totals. | RETEST REQUIRED | Prior App 139/139 and native `LanDraftBill` 22/22 evidence ([historical TRX](../../../tests/Pos.E2E.Tests/TestResults/lan-draft-authority-current.trx)) covers pricing, VAT, receipt replay and restart but predates follow-up authorization changes; it is historical. Pre-strict combined App regression 153/153 is historical for the final DTO/adapter; final strict Core/App selection passes 19/19 and 68/68; pre-Round48 strict-source native draft/preparation E2Es passed 47/47, 0 skipped and now need current-source retest after the Round48 E2E startup-guard change (see [LAN draft acceptance](../LAN-DRAFT-BILL.md)); the broader 54-case selection was 53/54 with one transient local-sale back-button timeout, which passed 1/1 in isolation. Manual US24-13 and rule-change-after-prepare UAT not run. |

## Ảnh hưởng liên quan cần đối chiếu

- **Receipt/history:** phải tách base price, price book/applied price, discount/override, service charge, VAT và total; không lộ dữ liệu thật.
- **Report/cash:** doanh thu, cash received/change và tax/service charge summary khớp order paid; retry không nhân đôi doanh thu.
- **Stock/recipes:** nếu món có công thức, bán test chỉ trừ kho một lần theo order paid; pricing không đổi định lượng trừ kho.
- **Loyalty:** nếu gắn khách, điểm tính theo chính sách đang bật và total/line count đúng; pricing không ghi loyalty ledger khi validation fail.
- **Audit:** lưu actor, lý do, action Create/Update/Publish và safe summary; không lưu secret.
- **Immutability:** order paid và rule published cùng version không bị sửa ngầm sau khi phát hành version mới.

## Dọn dẹp

- Không xóa ledger/order paid bất biến; ghi lại mã đơn synthetic để người sau nhận biết.
- Nếu cần giảm nhiễu cho UAT sau, tạo version/rule hết hiệu lực hoặc chuyển phạm vi giờ/kênh thay vì xóa evidence.
- Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test.
- Không restore đè database khi còn payment Pending/Unknown.

## Automated test mapping

- `tests/Pos.Core.Tests/PricingTests.cs`
  - Price book áp vào cart/order snapshot.
  - Service charge percentage/fixed, taxable/non-taxable, empty cart.
  - Immutable published rule/versioning/audit permission in `SqlitePricingStore`.
  - Receipt tách base price/service charge/discount/tax.
- `tests/Pos.Core.Tests/SelfOrderTests.cs`
  - QR self-order revalidates server price, DineIn pricing/service charge/VAT locally.
- `tests/Pos.E2E.Tests` nếu có nhóm pricing UI: chạy với `POS_RUN_WEBVIEW_E2E=1`, filter `FullyQualifiedName~WebViewPricingTests` hoặc nhóm route `/pricing` tương ứng.
- Chạy focused tests impacted area trước; skipped WebView E2E là **chưa chạy**, không tính là PASS.

Gợi ý lệnh nhanh:

```bash
dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --filter FullyQualifiedName~PricingTests
POS_RUN_WEBVIEW_E2E=1 dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --filter FullyQualifiedName~WebViewPricingTests
```

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.
