# US-02 — Chuyển bàn, gộp và tách bill

> **RETEST REQUIRED — 2026-09-29 active-bill reconnect cursor (Product QA/schema 1):** Sau khi tạo/sửa/khóa bill rồi restart, so sánh snapshot active bill IDs/revisions với cursor epoch/sequence và replay sau cursor; không coi snapshot là bằng chứng thanh toán, kiểm quyền/ca và đối soát dữ liệu. Core OpenBill/BillOperation/Waiter 36/36; network push, hai thiết bị và manual **NOT RUN**. Không bật pruning.

> **RETEST REQUIRED — 2026-09-29 waiter edit/table ownership (Product QA/schema 1):** Từ thiết bị waiter sửa bill khi bàn bị chiếm bởi mã đơn khác: từ chối và giữ bill/audit; trả bàn về đúng mã đơn rồi gửi lại cùng idempotency intent, chỉ một lần ghi. Kiểm quyền/ca, mất mạng/retry, restart, đối soát báo cáo và dọn dữ liệu. Core waiter/bill 36/36; LAN hai thiết bị/manual **NOT RUN**.

> **RETEST REQUIRED — 2026-09-29 open-bill journal (Product QA/schema 1):** Lưu bill tại máy chủ, gộp/tách/chuyển, sửa từ waiter và thanh toán/huỷ khoá phải phát đúng một hint cho mỗi audit bill đã commit; thao tác lỗi không phát hint. Kiểm epoch và thứ tự sau khởi động lại, quyền/ca trên client, kết quả lịch sử/doanh thu và dọn dữ liệu thử. Core liên quan 36/36; live hai thiết bị, mất mạng, khôi phục và manual **NOT RUN**. Journal chưa có push hoặc full snapshot, không bật pruning.

> **RETEST REQUIRED — 2026-09-28 store-only LAN plain-bill creation (Product QA/schema 1):** Bàn Available được đọc cùng revision: hai lệnh tạo bill cùng revision chỉ một lệnh commit; bàn Occupied gắn mã đơn server cấp, bill, audit và receipt phải cùng commit. Lặp cùng command/actor/ca/payload trả receipt; khác payload/actor/ca từ chối; món không còn bán hoặc revision cũ không ghi dữ liệu. Core OpenBill/BillOperation/DiningTable 39/39; opt-in Windows HTTPS loopback probe kiểm nhân viên/ca/Sales+Tables cả khi replay, App probe+role 23/23. Journal SQLite giới hạn cho ba LAN command tạo bill/sửa số lượng/khóa thanh toán ghi epoch + sequence cùng transaction với bill/audit/receipt; kiểm replay không nhân bản, restart đọc tiếp và epoch sai yêu cầu đồng bộ lại. **Chưa có snapshot/resync hay push, không bao gồm thao tác bill tại POS cục bộ**, cấm xóa lịch sử journal; file backup SQLite chứa bảng khi đã phát sinh command (2026-09-29, Core 42/42). Lệnh tạo bill món đơn giản từ chối sản phẩm có option hoặc danh mục đã tắt/ẩn; lệnh tăng số lượng từ chối sản phẩm mới được gán option (OpenBill 12/12, 2026-09-29). Kiểm lại bàn không bị giữ, bill/audit/receipt không phát sinh sau lỗi, chỉnh danh mục/option rồi thử lại cùng intent và kiểm downstream. **Không đăng ký endpoint vào MAUI, không có LAN bind/UI hay E2E WebView/hai thiết bị**; chưa kiểm licence ký thật end-to-end. Khi tích hợp phải kiểm cả thao tác hợp lệ, thiếu quyền, restart, mất phản hồi/tra receipt, thay giá, downstream history/report và cleanup; manual NOT RUN. Không có config/secret/backup format/installer change; bảng SQLite receipt `lan_plain_bill_create_commands` chỉ tạo khi prototype được gọi, dữ liệu sẽ nằm trong backup SQLite. Không thay đổi quy trình bán cục bộ hiện tại.

> **RETEST REQUIRED — 2026-09-28 gộp/tách/chuyển bill khi bàn bị đổi chủ (Product QA/schema 1):** Sau khi lưu hai bill gắn bàn, thay mã đơn trên bàn của bill nguồn hoặc đích trước khi gộp/tách/chuyển: thao tác phải từ chối và giữ bill, bàn, audit nguyên vẹn. Đối soát rồi thử lại; kiểm quyền/ca, khởi động lại, history/report và cleanup. Core BillOperation+OpenBill 24/24 (4 nhánh SQLite); WebView riêng cho tình huống chiếm bàn này, Android/LAN hai máy và manual chưa chạy. Không đổi schema/config/backup; cập nhật binary và restart.

> **RETEST REQUIRED — 2026-09-28 chuyển bill mất quyền bàn nguồn (Product QA/schema 1):** Nếu mã đơn/trạng thái của bàn nguồn đổi trong lúc chuyển bill, phải từ chối cả việc chuyển bill và giữ bàn đích Trống, không ghi thêm audit; không âm thầm để lại bill gắn cả hai bàn. Tải lại/đối soát trước khi thử lại; kiểm quyền/ca, restart, lịch sử/audit/báo cáo và cleanup. Core BillOperation+DiningTable 21/21, WebView chuyển giỏ và bill split/merge/restart 2/2 (`lan-table-release-20260928.trx`); xung đột trên hai máy/Android/manual NOT RUN. Binary mới/restart, không đổi config/schema/backup. Owner Product QA.

> **RETEST REQUIRED — 2026-09-28 hủy khóa thanh toán (Product QA/schema 1):** Với bill gắn bàn, bắt đầu checkout rồi hủy phiên chưa có giao dịch: chỉ mở bill và xóa phiên rỗng nếu bàn/khu vực vẫn hoạt động, bàn giữ đúng mã đơn và còn Đang phục vụ/Chờ thanh toán. Lưu bill mới/chỉnh bill khi khu vực đã lưu trữ hoặc bàn đang Chờ thanh toán phải bị từ chối, không đổi bàn về Đang phục vụ (2026-09-28; UAT RETEST REQUIRED). Nếu bàn bị đổi mã, bị vô hiệu hoặc Cần dọn, phải từ chối và giữ nguyên bill khóa, phiên thanh toán, audit; đối soát rồi mới thử lại. Kiểm tra quyền/ca, lỗi/retry, restart, lịch sử/báo cáo/audit và cleanup trên profile UAT. Core BillOperation+DiningTable 20/20, Windows WebView lock/back và checkout bàn Paid 2/2 (`lan-payment-release-20260928.trx`); hai máy/Android, manual UAT NOT RUN. Binary mới/restart; không đổi config/schema/backup. Owner Product QA.

> **RETEST REQUIRED — 2026-09-28 lưu lại bill đã có bàn (Product QA/schema 1):** Sau khi bill đã lưu, đổi chủ bàn hoặc trạng thái/khu vực giữa hai lần lưu; lần lưu sau phải bị từ chối dù vẫn chọn cùng bàn, giữ bill/audit/bàn không đổi. Đối soát chủ bàn rồi thử lại; kiểm tra ca/quyền, restart, báo cáo và cleanup. Core OpenBill+BillOperation 20/20; Windows WebView lưu bill/split/merge/restart và checkout lock/back 2/2, nhưng ca từ chối được kiểm bằng SQLite, chưa có UI injection E2E. Manual/Android/hai máy NOT RUN. Không đổi schema/config/backup/installer; cập nhật binary/restart.

> **RETEST REQUIRED — 2026-09-28, LAN bill ownership prototype (Development/schema 1):** Thử sửa số lượng/khóa thanh toán sau khi bàn của bill bị đổi mã đơn, chuyển Chờ thanh toán, hoặc khu vực bị lưu trữ: phải báo conflict, không tạo audit/receipt và không đổi bill; xóa dòng cuối không làm hỏng bill. Khôi phục bàn hợp lệ, thử lại cùng intent, kiểm tra quyền/ca, restart và cleanup. Core 19/19 (gồm race sửa số lượng và khóa thanh toán cùng revision: đúng một lệnh thắng, một audit/receipt), App TLS/SQLite 10/10; Windows/Android hai máy, manual NOT RUN. Đây là probe chưa kích hoạt, không phải thanh toán LAN. Không đổi config/schema/backup/installer; không có binary production mới.

> **RETEST REQUIRED — 2026-09-28, LAN bill quantity/revision prototype (Development/schema 1):** Hai phiên cùng đọc một revision rồi sửa số lượng: chỉ một lệnh được commit; phiên còn lại thấy conflict, tải bill mới và quyết định sửa lại, không tự ghi đè. Thử đổi giá món khi client giữ snapshot cũ, món đã gửi bếp, bill có chiết khấu/options/override, khoá thanh toán, quyền/ca/licence đổi giữa các request, rớt phản hồi và tra lại cùng intent. Chỉ chấp nhận bill revision đã commit; sau restart kiểm số lượng, audit, tồn kho, báo cáo và cleanup. Probe TLS/SQLite 10/10, Core OpenBill 6/6 (gồm hai SQLite connection cạnh tranh); **không phải** E2E hai máy hay realtime UI; service chưa bật, không có payment API. Không có config/secret/installer/backup hoặc restart impact khi probe còn unregistered; bảng receipt thử nghiệm tạo khi command chạy trong profile probe. Owner Product QA; manual NOT RUN.

> **RETEST REQUIRED — 2026-09-27 đối soát bàn sau Paid (Product QA/schema 1):** Khi bàn đổi trạng thái sau khi lưu tiền, bill/đơn Paid phải giữ nguyên, checkout phải hiển thị cảnh báo và không tự xóa mã; kiểm tra quyền/ca, retry, restart, audit/history/report và cleanup. WebView xung đột + happy checkout/restart 2/2 (`lan-postpaid-verified-final.trx`); UAT/manual/hai máy NOT RUN. Không đổi schema/config/backup; binary mới/restart.

> **RETEST REQUIRED — 2026-09-27 checkout giữ quyền bàn (Product QA/schema 1):** Thử bill khác chiếm bàn giữa lúc chọn bàn và thanh toán; checkout phải chặn, không ghi đè mã đơn, không cho xác nhận. Thử trả tiền hợp lệ, restart, quyền/ca, báo cáo/audit, retry và dọn dữ liệu. WebView conflict + paid checkout/restart 2/2 (`lan-checkout-conflict-final.trx`); live/manual/hai máy NOT RUN. Không đổi cấu hình/schema/backup; binary mới/restart.

> **RETEST REQUIRED — 2026-09-27 giỏ chưa lưu đổi bàn (Product QA/schema 1):** Hai trạng thái bàn đổi trong một giao dịch; thử bàn đích vừa có mã đơn hoặc nguồn thay revision, giỏ phải giữ bàn nguồn; sau tải lại chuyển sang bàn trống, kiểm tra quyền/ca, bill gộp-tách (khác luồng), restart, báo cáo/audit và retry. Core 13/13, WebView conflict/recovery + select/restart 2/2; không chứng minh chuyển bill hai thiết bị/manual. Không đổi schema/config/backup; binary mới/restart.

> **RETEST REQUIRED — 2026-09-27 active order code (Product QA/schema 1):** Bàn Occupied/AwaitingPayment đã gắn mã đơn từ chối thao tác cũ làm mất/thay mã; thử chuyển/bỏ bàn với giỏ cũ, kiểm tra giỏ/bill, lỗi/retry, quyền, restart/audit/report. Core 27/27, WebView checkout+transfer 2/2, guest QR→bill 1/1; case chọn bàn/restart NOT PASS do CDP/UI readiness trước thao tác. Android/hai máy/manual NOT RUN; không đổi config/schema/backup, cập nhật binary/restart.

> **RETEST REQUIRED — 2026-09-27 ghi trạng thái bàn sau thanh toán (Product QA/schema 1):** Bàn Cần dọn giữ mã đơn không cho chuyển lại Occupied/Available qua ghi trạng thái cũ. Core bàn/đơn 24/24 (`lan-status-paid-core-20260927.trx`), WebView checkout + chuyển giỏ 2/2 (`lan-status-paid-webview-20260927.trx`); chưa chạy lại gộp/tách bill. Retest tay chuyển/gộp/tách khi thanh toán đồng thời, quyền, lỗi/retry, restart/audit/report và dọn bàn. Không đổi config/schema/backup; binary mới/restart. Owner Product QA.

> **RETEST REQUIRED — 2026-09-27 chuyển bàn (Product QA/schema 1):** Mã đơn nguồn gửi khi chuyển phải khớp giá trị mới nhất (nếu có); nếu mã đơn nguồn/bàn đích thay đổi, thao tác bị từ chối mà không ghi audit hay chuyển bàn. Core 8/8 (`lan-table-remaining-writers-20260927.trx`), Windows WebView chuyển bàn và quản lý bàn 2/2 (`lan-remaining-writers-webview-20260927.trx`). Retest tay chuyển/gộp/tách khi đồng thời thanh toán, quyền, restart, audit/report và xử lý xung đột; chưa có E2E hai máy. Không đổi config/schema; cần binary mới/restart.


> **RETEST REQUIRED — 2026-09-27 bàn/đơn đồng thời (Product QA/schema 1):** Lưu bàn quản lý dùng revision đã đọc và giữ mã đơn; `SetTableStatusAsync` đọc/ghi cùng giao dịch thay vì đọc rồi ghi tách rời. Core bàn 6/6 (`lan-table-writer-final-core-20260927.trx`), Windows WebView CRUD/checkout 2/2 (`lan-writer-ui-code-final-20260927.trx`); **chưa rerun riêng chuyển/gộp/tách bill**. Retest tay chuyển bàn có bill, đồng thời thanh toán và đổi bàn, bàn Cần dọn còn mã đơn, phân quyền, lỗi lưu/xung đột, restart, audit/backup/report và cleanup. Không thêm config/schema/secret; cập nhật binary và khởi động lại. Owner Product QA.

> **2026-09-25 E2E rerun:** Cart 5/5; nhóm FnB dùng chung đầu 26/29, rerun 28/29 (lỗi bootstrap label, isolated 1/1; các lỗi và rerun được liệt kê tại [đợt retest 20 US](RETEST-E2E-20260925.md)). Đây là evidence tự động có giới hạn; giữ manual US02 RETEST REQUIRED.


> **2026-09-25 — RETEST REQUIRED (US02):** Signed subscription gates now hide selected in-page actions and deny the table/customer write interfaces after expiry or on a missing module. Sales promo/coupon/loyalty controls and automatic kitchen dispatch change with the tier; verify Mini/Lite/Standard/Pro, invalid/expired licence, staff permissions, direct store/actions, retry/restart and no partial SQLite writes. Core 31/31 focused (including table/customer denial and kitchen skip), Windows MAUI synthetic signed tier/actions 1/1 (`subscription-actions-second.trx`); raw SQLite and other background writers are **not fully gated**. Historical PASS below is not current evidence. Owner Product QA, dev/schema 1, rebuild/restart desktop, backup before update; no config/secret/schema changes.

**Capability:** US-02 — Chuyển bàn, gộp và tách bill · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: hướng dẫn đã được làm rõ bằng checklist thao tác cụ thể; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US02-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `/open-bills` cho chuyển bàn, gộp và tách bill. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `SalesAccess`, một không có quyền; mở ca nếu màn hình yêu cầu.
- Bật/tắt đúng module được nêu trong từng case; nếu case cần provider/thiết bị thì chỉ dùng sandbox, preview, loopback hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic tối thiểu: Khu A/B, Bàn UAT-02A/B, món Trà UAT 02 giá nhỏ. Không dùng credential/token thật. Trước khi chạy, ghi baseline số order, cash, stock, loyalty, invoice và audit để so sánh sau từng case.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US02-01 | Happy path | Mở `/`; tạo/chuẩn bị Khu A/B, Bàn UAT-02A/B, món Trà UAT 02 giá nhỏ; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công, audit/ledger liên quan có actor và lý do nếu màn hình yêu cầu; bill id/table id/status/line quantity/receipt snapshot; không nhân đôi cash, stock hoặc kitchen ticket. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | RETEST REQUIRED | 2026-09-13: slow observation WebView run passed 3/3 with `POS_RUN_WEBVIEW_E2E=1 POS_E2E_STEP_DELAY_MS=5000 POS_E2E_APP_PATH=C:/tmp/pos-build-datepicker-focus/.../Pos.App.exe` for `Transfer_table_moves_open_cart_to_available_target_table`, `Split_and_merge_recalculate_discount_vat_and_totals`, and `Open_bills_save_split_merge_reopen_and_restart_persist`. Evidence covers table A→B transfer, split preview 48.600 ₫/48.600 ₫, merge back to 97.200 ₫, multiple open bills, split/merge persistence, restart and reopening a saved bill. 2026-09-25: subscription module/action/write change; retest on this build. |
| US02-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | RETEST REQUIRED | Manual 2026-09-13: user confirmed `US02-02 ok`. Automated 2026-09-19: `Bill_split_invalid_quantities_and_stale_preview_do_not_create_partial_bill` passed for zero, over-quantity, move-all and changed-after-preview boundaries while keeping exactly one bill. 2026-09-25: subscription module/action/write change; retest on this build. |
| US02-03 | Disabled/unavailable | Tắt module/toggle/provider sandbox hoặc mô phỏng unavailable được mô tả trong guide; với feature local luôn bật thì ghi không áp dụng và kiểm route/action fail-closed. | UI thể hiện unavailable rõ ràng, không báo thành công giả, không mutation/audit giả; phần bán hàng/local không liên quan vẫn hoạt động nếu có quyền. | RETEST REQUIRED | 2026-09-13: bill/open-bill operations are core selling/payment functionality and intentionally have no feature toggle. Focused WebView run passed 3/3 with `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-build-feature-toggles/.../Pos.App.exe` for `Transfer_table_moves_open_cart_to_available_target_table`, `Split_and_merge_recalculate_discount_vat_and_totals`, and `Open_bills_save_split_merge_reopen_and_restart_persist`, verifying the core flow remains available and persists correctly after the optional-module toggle framework was added. 2026-09-25: subscription module/action/write change; retest on this build. |
| US02-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `/`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | RETEST REQUIRED | 2026-09-13: `WebViewUserTests.Settings_manager_without_sales_access_cannot_open_sales_or_create_an_order` passed with `POS_RUN_WEBVIEW_E2E=1`; a synthetic settings-only user without `SalesAccess` cannot see **Bán hàng**, direct `/` redirects to an allowed page, and no sales cart/search UI is available. 2026-09-25: subscription module/action/write change; retest on this build. |
| US02-05 | Restart/offline | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | RETEST REQUIRED | 2026-09-13: `WebViewFnbRoadmapTests.Open_bills_save_split_merge_reopen_and_restart_persist` passed with `POS_RUN_WEBVIEW_E2E=1`; evidence creates multiple open bills, splits/merges, restarts the app, reopens `/bills`, sees exactly 2 bills, and opens a saved bill back into sales. 2026-09-25: subscription module/action/write change; retest on this build. |
| US02-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; nếu có bản ghi paid/published/posted thì thử sửa cùng version/revision. | Recovery rõ ràng; kết quả đúng một lần; bản ghi bất biến không bị sửa ngầm; không double cash/order/stock/point/invoice/ticket/export. | RETEST REQUIRED | 2026-09-13: `WebViewFnbRoadmapTests.Checkout_locks_open_bill_and_back_releases_empty_payment_session` passed with `POS_RUN_WEBVIEW_E2E=1`; evidence verifies checkout locks an open bill, Back returns to `/bills`, empty payment session can be cancelled safely, and the bill reopens for editing without duplicate payment/order mutation. 2026-09-25: subscription module/action/write change; retest on this build. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/`.
- **Dữ liệu synthetic tối thiểu:** Khu A/B, Bàn UAT-02A/B, món Trà UAT 02 giá nhỏ. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** mở bill tại bàn A, thêm 2 line, chuyển sang bàn B, tách 1 line sang bill mới, gộp lại, thanh toán một bill và giữ bill còn lại. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** bill id/table id/status/line quantity/receipt snapshot; không nhân đôi cash, stock hoặc kitchen ticket. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **lưu revision, bill nguồn/đích và audit; không sửa bill đã khóa thanh toán**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewFnbRoadmapTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Automated evidence — 2026-09-13 requested WebView run

- Historical focused F&B WebView run completed **9/9 passed**. Relevant US-02 coverage includes table transfer, split/merge recalculation, open bills save/split/merge/reopen/restart persistence, and checkout lock/back-release behavior.
- This is automated evidence only; manual UAT rows remain unchanged unless an independent tester signs off.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.