# US-07 — Loyalty và hạng thành viên

> **2026-09-25 E2E rerun:** LoyaltyPricingPromotionRegression 7/7; FnB đầu 26/29; case loyalty item-count thất bại vì input chưa commit, bản test blur/Tab rerun 1/1. Full FnB rerun 28/29 (label bootstrap timeout, isolated 1/1), vẫn không gọi aggregate PASS. [TRX và giới hạn](RETEST-E2E-20260925.md); manual US07 RETEST REQUIRED.

> **2026-09-25 entitlement/write update — US07 RETEST REQUIRED:** Signed subscription interface gating now affects earn, reservation and adjustment versus compensation after expiry; test Mini/Lite/Standard/Pro, invalid/expired periods, interface bypass, restart and recovery. Compensation operations (release/reverse/consume already-funded reservations) intentionally remain possible to avoid lost customer funds. Core module-write boundary 2/2; Windows MAUI legacy pricing/inventory/loyalty 3/3 (`subscription-writes-legacy-flows.trx`) and signed tiers + QR + coupon 3/3 (`subscription-write-payos-regression.trx`). This is not a comprehensive raw SQLite or current signed-tier E2E. Owner Product QA; dev/schema 1; pilot OFF; no new config/secret/schema, back up before desktop rebuild/restart.

> **2026-10-10 LAN loyalty security follow-up — RETEST REQUIRED:** the Server creates the redemption reservation atomically with the saved draft using current Server policy/balance and Server actor/shift/UTC time; the Client sends points intent only. LAN over-maximum redemption/manager override is unsupported and fails closed. Generic remote loyalty Reserve/Release/Earn/Commit/Adjust/Reverse are denied. Balance reads require CustomersLookup/CustomersManage; full ledger/history requires CustomersManage. Owner release is order-code scoped; manager recovery requires PromotionsManage, an open shift and a reason. Server derives customer/reservation from the bill and refuses compensation while checkout/payment is live or uncertain, or while an open bill still relies on its Loyalty adjustment. Before the final strict JSON DTO/adapter, focused App LAN authority/discovery/UI passed 170/170, Core full suite 720/720, and settlement subset 75/75 including inventory-toggle snapshot regression; these broad results are historical for the latest source. Final strict regression passes Core 19/19 and App 68/68. Earlier native 41/41 and 42/42 runs are historical and predate this commit. Pre-Round48 strict-source Server/Client draft/preparation E2E passed 47/47, 0 skipped; this is now historical after the Round48 Debug `--e2e-data` startup-guard change and needs current-source retest. Round49 Local UI 2/2 does not cover LAN Server/Client. The broader 54-case selection was 53/54 due one transient unrelated local-sale back-button timeout; the same case passed 1/1 in an isolated exact-hash retry. Every unique scenario has final-payload pass evidence; see [current LAN draft evidence](../LAN-DRAFT-BILL.md). Earlier E2Es and authorization were bound to older exact hashes. Manual release/recovery UAT, two-Android concurrency, repeated/second-network Wi-Fi reliability and signed release rehearsal remain pending. The final strict-source physical WLAN suite passed 6/1 over `wlan0` with no `adb reverse`, but exercises cash/permissions/discovery rather than loyalty redemption or recovery. No schema/config/backup-format change.



> **2026-09-25 — RETEST REQUIRED (US07):** Signed subscription gates now hide selected in-page actions and deny the table/customer write interfaces after expiry or on a missing module. Sales promo/coupon/loyalty controls and automatic kitchen dispatch change with the tier; verify Mini/Lite/Standard/Pro, invalid/expired licence, staff permissions, direct store/actions, retry/restart and no partial SQLite writes. Core 31/31 focused (including table/customer denial and kitchen skip), Windows MAUI synthetic signed tier/actions 1/1 (`subscription-actions-second.trx`); raw SQLite and other background writers are **not fully gated**. Historical PASS below is not current evidence. Owner Product QA, dev/schema 1, rebuild/restart desktop, backup before update; no config/secret/schema changes.

**Capability:** US-07 — Loyalty và hạng thành viên · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: checklist này là hướng dẫn UAT chi tiết. Automated PASS chỉ chứng minh đúng phần được map, không thay thế manual UAT trên máy/profile/database sạch.

## Cách dùng checklist

1. Dùng database/profile UAT riêng, không dùng số điện thoại/email thật.
2. Chạy theo thứ tự: cấu hình loyalty → tạo/gắn khách → bán chưa paid → bán paid → đổi điểm → xem lịch sử/ledger → restart/permission.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Khi case yêu cầu "xem điểm", có 2 nơi xem:
   - Màn bán hàng `/` → nút **Thành viên** → tìm SĐT khách → trong dialog hiển thị `... điểm`.
   - Màn `/customers` → dòng khách → **Lịch sử** → vùng **Sổ điểm thành viên**.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử loyalty local cho khách hàng thành viên:

- **Happy path:** cấu hình tích điểm, gắn khách vào đơn, chỉ cộng điểm sau khi đơn paid, đổi điểm thành giảm giá, xem lịch sử.
- **Invalid/boundary:** cấu hình sai, đổi điểm sai bước/tối thiểu/vượt số điểm, thiếu khách, thiếu lý do điều chỉnh/đảo điểm.
- **Disabled/unavailable:** tắt module khách hàng US-6 thì nút thành viên/sidebar khách hàng bị ẩn và route `/customers` không cho thao tác.
- **Permission denial:** tài khoản thiếu quyền không được mở/sửa khách hàng hoặc đổi điểm.
- **Restart/offline:** policy, khách, giỏ draft và ledger điểm local tồn tại sau restart; không cần Internet.
- **Failure/retry/recovery:** double click/retry không cộng hoặc trừ điểm hai lần; reverse cùng đơn không nhân đôi.

Ngoài phạm vi: provider thanh toán thật, dữ liệu khách thật, chương trình khuyến mãi nâng cao ngoài điểm loyalty, chứng nhận production/GA.

## Điều kiện tiên quyết

- Windows + WebView2 theo [INSTALL-WINDOWS.md](../../deployment/INSTALL-WINDOWS.md).
- Mở ca làm việc nếu màn bán hàng yêu cầu.
- Có ít nhất 1 món bán được trong `/menu-management`; nếu chưa có, tạo món `Trà loyalty UAT-US07`, giá nhỏ, đang bán.
- `/settings` → **Tính năng tùy chọn**: bật **Bật module khách hàng (US-6)** rồi bấm **Lưu tính năng**. US-07 dùng hồ sơ khách hàng của US-6; không có US-6 thì không gắn thành viên/đổi điểm được.
- Tài khoản test quyền đầy đủ: có `CustomersManage`, `CustomersLookup`, `LoyaltyRedeem`, `PromotionsManage`, quyền bán hàng và mở ca.
- Tài khoản test hạn chế: thiếu ít nhất `CustomersManage` hoặc `LoyaltyRedeem` để kiểm tra permission.

## Dữ liệu kiểm thử chuẩn

Dùng đúng dữ liệu này để dễ đối chiếu:

| Loại dữ liệu | Giá trị |
|---|---|
| Khách | `Khách loyalty UAT-US07` |
| SĐT | `0900000707` |
| Hạng ban đầu | `Thành viên` |
| Món bán | `Trà loyalty UAT-US07` hoặc món synthetic tương đương |
| Cấu hình tích điểm theo món | `Cách tích điểm = Theo số ly/món`, `Điểm / ly, món = 7`, `Kỳ xét hạng = 90` |
| Cấu hình đổi điểm | `VND / điểm = 1000`, `Đổi tối thiểu = 1`, `Bước đổi = 1`, `Đổi tối đa = 0` |
| Đơn paid chuẩn | 1 món, gắn khách `0900000707` |
| Kỳ vọng sau đơn paid chuẩn | khách có `7 điểm` |
| Đổi điểm chuẩn | đổi `7 điểm` ở dialog **Giảm giá & khuyến mãi** |
| Điều chỉnh thủ công | `+3 điểm`, lý do `Bù điểm chăm sóc` |
| Đảo điểm | đảo đơn paid đầu tiên, lý do `Hoàn tiền đơn` |

## Luồng màn hình cần dùng

1. **Cấu hình loyalty:** `/settings` → thẻ **Loyalty & tích điểm** → chỉnh field → **Lưu loyalty**.
2. **Tạo/gắn khách nhanh khi bán:** `/` → nút **Thành viên** → nhập tên/SĐT → **Tạo và gắn khách hàng** → **Đóng**.
3. **Tạo/quản lý khách đầy đủ:** `/customers` → thẻ **Thêm khách hàng**, danh sách, nút **Lịch sử**.
4. **Đổi điểm:** `/` → gắn khách → thêm món → nút **Giảm giá & khuyến mãi** → field **Đổi điểm thành viên** → **Đổi điểm**.
5. **Xem ledger điểm:** `/customers` → tìm khách → **Lịch sử** → vùng **Sổ điểm thành viên**.

## Kịch bản kiểm thử

| ID | Mục đích | Các bước phải làm | Kết quả phải kiểm tra | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US07-01 | Bật module khách hàng và lưu policy loyalty | 1) Vào `/settings`. 2) Bật **Bật module khách hàng (US-6)**, bấm **Lưu tính năng**. 3) Ở thẻ **Loyalty & tích điểm**, chọn **Theo số ly/món**. 4) Nhập `Điểm / ly, món = 7`, `VND / điểm = 1000`, `Đổi tối thiểu = 1`, `Bước đổi = 1`, `Đổi tối đa = 0`, `Kỳ xét hạng = 90`. 5) Bấm **Lưu loyalty**. 6) Refresh `/settings`. | Toast **Đã lưu cấu hình loyalty.**. Sau refresh, các field vẫn giữ đúng giá trị. Không tạo điểm/ledger khi chỉ lưu policy. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK. Automated partial: `Loyalty_item_count_policy_persists_and_earns_only_after_paid_order` covers saving item-count policy and persistence. 2026-09-25: subscription module/action/write change; retest on this build. |
| US07-02 | Tạo khách và gắn vào giỏ | 1) Vào `/`. 2) Bấm **Thành viên**. 3) Nhập `Khách loyalty UAT-US07`, SĐT `0900000707`. 4) Bấm **Tạo và gắn khách hàng**. 5) Đóng dialog. | Cart/header hiển thị tên khách hoặc trạng thái đã gắn khách. SĐT được mask khi hiển thị. Điểm ban đầu là `0 điểm`. Khách xuất hiện trong `/customers`. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK. Historical automated partial: E2E covers create-and-attach customer from sales screen. 2026-09-25: subscription module/action/write change; retest on this build. |
| US07-03 | Chưa paid thì chưa cộng điểm | 1) Sau US07-02, thêm 1 món vào giỏ. 2) Không bấm **Xác nhận thanh toán**. 3) Restart app hoặc bấm **Hủy draft**. 4) Mở lại `/`, bấm **Thành viên**, tìm `0900000707`. | Khách vẫn `0 điểm`. Không có ledger earn trong `/customers` → **Lịch sử**. Giỏ draft/hủy không tạo điểm. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK. Historical automated partial: E2E covers draft before paid and verifies `0 điểm` after restart/cancel. 2026-09-25: subscription module/action/write change; retest on this build. |
| US07-04 | Paid order thì cộng đúng điểm | 1) Vào `/`, gắn khách `0900000707`. 2) Thêm 1 món. 3) Bấm **Hoàn tất** → **Thanh toán** → chọn tiền mặt đủ tiền → **Xác nhận thanh toán**. 4) Ghi lại mã đơn `ORD-...`. 5) Mở lại `/`, bấm **Thành viên**, tìm SĐT. | Khách có `7 điểm`. Điểm chỉ xuất hiện sau paid thành công. Nếu trả nhiều lần/reload, không cộng thêm lần hai. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK. Historical automated partial: E2E covers paid order earning `7 điểm`. 2026-09-25: subscription module/action/write change; retest on this build. |
| US07-05 | Đổi điểm thành giảm giá | 1) Vào `/`, gắn khách có `7 điểm`. 2) Thêm 1 món vào giỏ. 3) Bấm **Giảm giá & khuyến mãi**. 4) Kiểm tra dòng **Khả dụng: 7 điểm**. 5) Nhập `7` vào **Đổi điểm thành viên**. 6) Bấm **Đổi điểm**, đóng dialog, thanh toán đơn. | Cart có dòng **Dùng điểm**. Tổng tiền giảm `7 × 1000 = 7.000 ₫` hoặc theo policy đang lưu. Sau paid, điểm khả dụng giảm tương ứng và có ledger redeem. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK. Historical automated partial: E2E covers redeem `7` points and cart contains `Dùng điểm`. 2026-09-25: subscription module/action/write change; retest on this build. |
| US07-06 | Xem lịch sử mua và sổ điểm | 1) Vào `/customers`. 2) Tìm `0900000707` hoặc tên khách. 3) Bấm **Lịch sử**. 4) Kiểm tra các card tổng chi tiêu/số đơn/lần mua gần nhất. 5) Kiểm tra vùng **Sổ điểm thành viên**. | Dialog lịch sử có đơn paid vừa tạo, số đơn/tổng chi tiêu khớp. Sổ điểm có `Earn · +7 điểm` và `Redeem · -7 điểm` nếu đã đổi. Không hiện SĐT thô ở nơi phải mask. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK. 2026-09-25: subscription module/action/write change; retest on this build. |
| US07-07 | Điều chỉnh điểm thủ công | 1) Trong `/customers` → **Lịch sử** của khách. 2) Nhập **Điều chỉnh điểm** = `3`. 3) Nhập **Lý do** = `Bù điểm chăm sóc`. 4) Bấm **Ghi điều chỉnh**. | Sổ điểm có dòng `Adjust · +3 điểm · Bù điểm chăm sóc`. Tổng điểm khả dụng tăng thêm 3. Không tạo đơn bán hàng/cash movement mới. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK. Historical automated partial: E2E covers manual adjust `+3 điểm`. 2026-09-25: subscription module/action/write change; retest on this build. |
| US07-08 | Đảo điểm đơn hoàn/hủy | 1) Trong `/customers` → **Lịch sử** của khách. 2) Ở **Đơn hoàn/hủy**, chọn mã đơn paid đầu tiên. 3) Nhập lý do `Hoàn tiền đơn`. 4) Bấm **Đảo điểm đơn**. 5) Thử bấm lại cùng đơn/lý do. | Sổ điểm có `Reverse · -7 điểm · Hoàn tiền đơn` đúng một lần. Retry/double click không tạo reverse trùng. Nếu đơn không có điểm earn thì UI báo rõ và không ghi sai. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK. Historical automated partial: E2E covers one reverse entry. 2026-09-25: subscription module/action/write change; retest on this build. |
| US07-09 | Validation cấu hình loyalty | Trong `/settings`, thử từng case rồi bấm **Lưu loyalty**: A) `Điểm / ly, món = -1`; B) `VND / điểm = 0`; C) `Đổi tối thiểu = 0`; D) `Bước đổi = 0`; E) `Kỳ xét hạng = 0`; F) nhập chữ vào field số nếu UI cho. | Mỗi case bị chặn, toast/lỗi tiếng Việt **Thông số loyalty không hợp lệ.** hoặc validation tương đương. Policy cũ không bị ghi đè một phần. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK. Automated 2026-09-19: `Loyalty_policy_save_persists_and_invalid_boundaries_are_rejected` passed all five numeric boundaries and reloaded the previously saved value after every failed save. Native number inputs block alphabetic entry before Blazor. 2026-09-25: subscription module/action/write change; retest on this build. |
| US07-10 | Validation đổi điểm | 1) Gắn khách không có điểm rồi mở **Giảm giá & khuyến mãi**. 2) Thử đổi khi chưa gắn khách. 3) Với khách có 3 điểm, thử nhập `0`, `-1`, chữ, lớn hơn điểm khả dụng, không đúng bước nếu đổi `Bước đổi` > 1. | Button **Đổi điểm** disabled hoặc báo lỗi field-local/form rõ ràng. Không có dòng **Dùng điểm** sai. Không ghi loyalty ledger khi validation fail. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK. Automated 2026-09-19: `Loyalty_redemption_invalid_boundaries_stay_disabled_and_do_not_write_ledger` passed against the real WebView for no customer, 0, -1, over-balance and wrong-step values, preserving the single seed ledger row. 2026-09-25: subscription module/action/write change; retest on this build. |
| US07-11 | Tắt module khách hàng | 1) Vào `/settings`, tắt **Bật module khách hàng (US-6)**, bấm **Lưu tính năng**. 2) Vào `/`. 3) Tìm nút **Thành viên**. 4) Vào `/customers` trực tiếp. 5) Bật lại US-6 để cleanup. | Sidebar **Khách hàng** và nút **Thành viên** bị ẩn. `/customers` không cho thao tác hoặc chuyển/hide nội dung an toàn. Dữ liệu khách/ledger cũ không bị xóa; bật lại thấy lại. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK. Historical automated partial: feature-toggle E2E covers customer module hidden on sales/nav/direct route. 2026-09-25: subscription module/action/write change; retest on this build. |
| US07-12 | Permission denial | 1) Đăng nhập tài khoản thiếu `CustomersManage`, mở `/customers`. 2) Đăng nhập tài khoản thiếu `CustomersLookup` hoặc `LoyaltyRedeem`, vào `/` và thử tạo/gắn khách/đổi điểm. | Route/action bị ẩn hoặc **Access denied**. Không tạo khách, không redeem, không ghi ledger. Nếu chỉ thiếu quyền redeem thì bán hàng thường vẫn hoạt động. | RETEST REQUIRED | 2026-09-12: focused WebView `Cashier_has_no_privileged_navigation_and_direct_route_is_denied` rerun with `POS_RUN_WEBVIEW_E2E=1`; 11 route-denial cases passed including `/customers`. Direct customer management is denied to cashier; granular lookup/redeem combinations remain manual permission-matrix follow-up. 2026-09-25: subscription module/action/write change; retest on this build. |
| US07-13 | Restart/offline local | 1) Sau khi có policy, khách, đơn paid, earn/redeem/adjust/reverse, đóng app hoàn toàn. 2) Tắt mạng nếu thuận tiện. 3) Mở lại, đăng nhập, vào `/settings`, `/`, `/customers`. | Policy vẫn đúng; khách và lịch sử vẫn còn; điểm khả dụng và sổ điểm không đổi; restart không ghi thêm earn/redeem/reverse. App đọc dữ liệu local không cần Internet. | RETEST REQUIRED | 2026-09-12: focused E2E `Loyalty_item_count_policy_persists_and_earns_only_after_paid_order` rerun with `POS_RUN_WEBVIEW_E2E=1` passed after test selector was adjusted to assert the existing toast text in `body`; covers restart persistence of policy/customer/visible points and no duplicate earn/redeem/reverse in the flow. 2026-09-25: subscription module/action/write change; retest on this build. |
| US07-14 | Hạng thành viên | 1) Vào `/customers`, trong **Danh mục hạng thành viên** tạo hạng mới, sửa tên hạng, thử xóa hạng chưa dùng. 2) Tạo/sửa khách và chọn hạng trong combobox **Hạng khách hàng**. 3) Thử xóa hạng đang được gán cho khách. 4) Vào `/`, gắn lại khách. 5) Restart và xem lại. | Danh mục hạng cho phép tạo/sửa/xóa hạng chưa dùng; không cho xóa hạng đang gán cho khách. Combobox khách hàng chỉ chọn từ danh mục/hạng hiện có. Hạng hiển thị trong customer list và dialog thành viên/cart đúng lựa chọn. Restart không mất hạng. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK after follow-up fix for stale extra `Thành viên VIP` choice; tier catalog rename migrates assigned customers and assigned tiers cannot be deleted. 2026-09-25: subscription module/action/write change; retest on this build. |
| US07-15 | Báo cáo/audit/receipt liên quan | 1) Lấy mã đơn earn và đơn redeem. 2) Mở `/history` hoặc báo cáo liên quan. 3) Đối chiếu tổng tiền, discount **Dùng điểm**, cash received và customer history. | Doanh thu/payment khớp sau giảm giá. Loyalty ledger giải thích được điểm earned/redeemed/reversed. Không làm lệch cash, tồn kho hoặc hóa đơn. Receipt không lộ SĐT đầy đủ nếu policy mask yêu cầu. | RETEST REQUIRED | Manual 2026-09-12: user confirmed OK. Automated partial: focused WebView `Loyalty_item_count_policy_persists_and_earns_only_after_paid_order` rerun with `POS_RUN_WEBVIEW_E2E=1`; passed and covers paid earn/redeem, cart discount **Dùng điểm**, customer history ledger adjust/reverse, and persistence. 2026-09-25: subscription module/action/write change; retest on this build. |
| US07-16 | LAN draft reserve, denial and safe recovery | 1) Gắn khách có balance và lưu LAN draft có loyalty points. 2) Kiểm tra một Reserve actor/shift/timestamp do Server tạo cùng bill. 3) Gửi manual discount invalid sau loyalty intent; thử vượt Maximum và thiếu Loyalty module; kiểm tra không có bill/Reserve. 4) Dùng bill đã Voided (hoặc bill đã persist mà không còn adjustment Loyalty); owner hủy/recover sau khi ca đổi, manager recovery có reason + ca mở. Không release hold khi bill Open vẫn chứa discount Loyalty. 5) Lặp release cùng key, thử order khác/owner khác. 6) Lặp khi payment đang Pending/Unknown. | Hold được tạo đúng một lần trong transaction với bill/receipt; lỗi validation không để lại hold hoặc trừ balance. Owner release đúng bill bằng order code, manager recovery ghi actor/ca/reason, retry idempotent; payment live/unknown luôn blocked và không ghi Release. Sau module expiry, exact saved receipt/settlement vẫn recoverable; không dùng manager override để vượt policy trên LAN. | RETEST REQUIRED | Updated 2026-10-10: pre-strict App LAN 170/170 and Core 720/720 results are historical for final DTO/adapter; final strict Core/App tests pass 19/19 and 68/68. Pre-Round48 native draft/preparation passed 47/47 and now needs current-source retest after the Round48 E2E startup-guard change; the 54-case union was 53/54 with one transient unrelated local-sale back-button timeout that passed 1/1 in an isolated exact-hash retry. See [LAN draft evidence](../LAN-DRAFT-BILL.md). Independent review found no remaining actionable finding in the reviewed loyalty/discovery/inventory scopes. This does not complete manual owner/manager recovery or physical Wi-Fi acceptance. Manual owner/manager recovery UAT, two-Android concurrency, repeated/second-network reliability and signed release rehearsal remain pending. |

## Evidence tối thiểu cần chụp/ghi

- `/settings` thẻ **Loyalty & tích điểm** sau khi lưu policy.
- Dialog **Thành viên** trước paid (`0 điểm`) và sau paid (`7 điểm`).
- Cart có dòng **Dùng điểm** khi redeem.
- `/customers` → **Lịch sử**: order code, summary, vùng **Sổ điểm thành viên** với Earn/Redeem/Adjust/Reverse.
- Nếu test disabled/permission: screenshot sidebar/nút bị ẩn hoặc màn **Access denied**.

## Ảnh hưởng liên quan

- Receipt/order history: đơn redeem phải có discount đúng, không đổi tổng tiền sai.
- Cash/report: cash collected phải theo số tiền sau giảm giá; không tạo cash event khi chỉ điều chỉnh điểm.
- Customer privacy: SĐT/email thật không dùng trong evidence; UI cần mask ở các vị trí public/cart/history.
- Inventory không thuộc US-07, nhưng nếu món có recipe thì bán paid vẫn có thể tạo movement kho theo US-09; ghi rõ nếu có.

## Dọn dẹp

- Nếu cần giữ ledger làm evidence thì không xóa DB ngay; export/screenshot đã redaction.
- Nếu muốn chạy lại từ đầu, dùng profile/database UAT mới hoặc tạo SĐT synthetic khác.
- Bật lại **Bật module khách hàng (US-6)** nếu đã tắt trong US07-11.
- Đóng ca test sau khi đối chiếu cash/order nếu đã tạo đơn paid.

## Automated test mapping

- `tests/Pos.E2E.Tests/WebViewFnbRoadmapTests.cs`
  - `Loyalty_item_count_policy_persists_and_earns_only_after_paid_order`: policy item-count, create/attach member, no earn before paid, earn after paid, redeem, cart discount/audit evidence, adjust, reverse, restart persistence. Current run 2026-09-12: PASS with `POS_RUN_WEBVIEW_E2E=1`.
  - Customer feature-toggle coverage around `/customers` and sales member button is in the same class.
  - `WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied`: current run 2026-09-12 PASS with `POS_RUN_WEBVIEW_E2E=1`; includes `/customers` direct-route permission denial.
- Suggested focused command:

```bash
POS_RUN_WEBVIEW_E2E=1 dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj -c Debug --no-restore --filter "FullyQualifiedName~Loyalty_item_count_policy_persists_and_earns_only_after_paid_order|FullyQualifiedName~Customer" -p:BuildTailwind=false
```

Skipped E2E is **not evidence**. Manual UAT still required for exact UAT-US07 data, money amount, permission matrix, and visual/privacy review.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

- Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này.
- US-07 phụ thuộc module khách hàng US-6; không có toggle riêng cho loyalty ngoài policy trong `/settings`.
- Automated coverage hiện là partial cho money/report/permission/privacy chi tiết; các phần đó cần manual UAT.
- Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md).
