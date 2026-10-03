> **RETEST REQUIRED — 2026-10-03 asynchronous route admission/render fix:** The shared router now binds admission to the captured route/URI and discards stale asynchronous completions. Retest Local/Server/Client login/logout, rapid allowed/denied navigation, permission/shift revocation, restart/outage recovery, protected deep links and downstream sales/checkout/bills/orders/history/report navigation; Client must never instantiate local business pages or create SQLite. Current native rerun is pending; earlier PASS is historical, not current manual acceptance. Cover invalid/disabled/licence denial and reconcile pending intents before cleanup. Owner Product QA; schema 1/protocol 2; no customer config/schema/backup-format change. [Coverage/evidence](../LAN-INTERACTION-REGRESSION.md).

> **RETEST REQUIRED — 2026-10-03 shared draft/catalog continuation:** new draft creation consumes only the current actor/shift-owned reservation and observed table revision in the same bill/audit/receipt/workspace transaction. Retest occupied/disabled/archived/stale/other-actor tables, competing command IDs, timeout/restart exact receipt, transfer/release and downstream checkout/cleaning. Shared session/catalog/settings also changed; 31/31 below is historical prototype evidence, not current acceptance. Same-page Server/Client parity still incomplete. No new customer config/backup archive format; additive Server draft ledger must be backed up. Owner Product QA.
>
> **Historical automated checkpoint — 2026-10-03 (Development/schema 1; Product QA):** [Same-artifact native run](../../../tests/Pos.E2E.Tests/TestResults/lan-qr-25-current-artifacts-and-downstream.trx#L204) **31/31 PASS, 0 failed/0 skipped**: 25 optional QR settlement/receipt cases, cash safe/lost-reply restart 2, EDC safe/split/lost-reply restart 3, unenrolled Client 1. Only the **optional settlement/receipt boundary is AUTOMATED PASS**; production QR create/provider binding/operator UI/SecureStorage remains unaccepted and fail-closed. **Client/Server UI/workflow parity is NOT ACCEPTED**: replace the separate Client prototype with the same Server operational UI, changing only data access to remote APIs. Published titlebar JS+CSS use `_content/BlazorHybrid.TitleBarKit`; native pages verified actual stylesheet rules. HTTPS 67/67 and fast Client/role/assets 104/104 are separate evidence, not summed. QR fixture's own-pool cleanup is resolved; five cash/EDC cases passed but still left pending isolated SQLite cleanup, not customer data. Manual US01/25/33 remains **RETEST REQUIRED**; independent UAT/physical/live/Android/signed/hardware gates stay open. No product env/schema/secret/backup-format change. Historical failures below are retained; [current gate](../LAN-QR-SETTLEMENT-E2E.md).

> **RETEST REQUIRED — 2026-10-03 published native shell / QR gate (Development/schema 1; Product QA):** Shared title-bar module now uses the published Razor-library asset path; this affects opening table/sales routes on all native role builds. Retest login→table selection→bill lock→payment→NeedsCleaning→authorized cleanup, narrow/desktop layout and restart with matched binaries/assets; retain permission/shift/licence denial, unknown-response same-intent recovery and downstream history/report checks. [Native published smoke](../../../tests/Pos.E2E.Tests/TestResults/lan-qr-titlebar-publish-smoke.trx) 1/1 and [HTTPS contracts/guards](../../../tests/Pos.App.Tests/TestResults/lan-qr-https-final-contracts.trx) 67/67 supersede the earlier startup-import failures only; full25 QR E2E plus cash/auth/restart is still running, not accepted. No manual/physical/Android/signed evidence or production QR activation. [Current feature gate](../LAN-QR-SETTLEMENT-E2E.md); [authorized test-environment scope](../LAN-QR-CERTIFICATE-ENVIRONMENT.md). No configuration/schema/backup-format change.

> **RETEST REQUIRED - 2026-10-01 LAN saved-bill merge (Development/schema 1):** retest both bill/table observed revisions, source close/release, target ownership/exact money/notes/options, policy/permission/licence denial, concurrent sources, lost reply/modal/restart/reassigned-source receipt, kitchen routing/no resend, audit/workspace/report and cleanup. [Merge acceptance guide](../LAN-BILL-MERGE.md). Product QA; manual/independent NOT RUN. Core 59/59 + App 119/119 do not restore manual PASS.

> **RETEST REQUIRED - 2026-10-01 LAN saved-bill transfer (Development/schema 1):** retest source/target ownership and observed revisions, explicit selection after conflict, save-before-POST, modal/restart/lost-response/reassigned-source recovery, permissions/licence/shift, kitchen routing without resend, audit/workspace/report and cleanup. [Transfer acceptance guide](../LAN-BILL-TRANSFER.md). Owner Product QA; manual/independent evidence NOT RUN. Core 76/76 + App 115/115 do not restore manual PASS.

> **RETEST REQUIRED - 2026-10-01 LAN final-line void (Development/schema 1):** unpaid one-line void/table release now uses explicit confirmation, bill/table CAS, exact durable intent and atomic audits/events. Owner Product QA; manual/independent evidence NOT RUN. Run happy/cancel, unsafe/permission/licence denial, stale/concurrent, lost reply/restart/reassigned table, storage failure, downstream audit/financial and cleanup cases in [final-line acceptance guide](../LAN-FINAL-LINE-VOID.md). Core 60/60 and App 110/110 do not restore manual PASS.

> **RETEST REQUIRED — 2026-09-30 unsaved-cart reservation:** Table selection now creates an actor/shift-bound reservation with revision CAS; moving or releasing it is atomic and bill create consumes it. Retest two users racing one table, lost reserve/move/release response, restart/recovered cart, closed shift/permission/licence denial, workspace refresh, cleanup and stale revisions on Local, Windows LAN and Android. Focused Core/App automation passed; WebView/physical/manual/signed-package NOT RUN.
> **RETEST REQUIRED — 2026-09-30 LAN workspace writer closure:** Area save/archive/restore/delete and payment-lock release now publish same-transaction LAN workspace refetch events; focused Core/App tests passed, but manual table/area management, LAN client refresh, two-device/Android/signed package and stale/lost-response table flows remain NOT RUN.
> **RETEST REQUIRED — 2026-09-30 LAN cash lost-response restart evidence:** Focused Windows role-binary WebView E2E (`restart_e2e_impl-lan-cash-lost-response-rerun6.trx`) confirms the post-restart recovered cash receipt leaves the paid LAN table `NeedsCleaning` and bill `Paid` without duplicate cash movements. Manual table cleanup, physical/two-device LAN, stale/conflict recovery, Android and signed-package UAT remain NOT RUN.
> **RETEST REQUIRED — 2026-09-30 focused LAN cash WebView evidence:** Windows Server+Client cash E2E passed 1/1 (`cash_e2e-lan-cash-webview-pass.trx`) and asserts the paid LAN table moves to `NeedsCleaning` with the bill `Paid`. Manual table cleanup, physical/two-device LAN, stale/conflict recovery, Android and signed-package UAT remain NOT RUN; do not restore manual PASS from this automation alone.

> **RETEST REQUIRED — 2026-09-30 LAN cash settlement:** LAN cash payment now settles a paid table to `NeedsCleaning` in the same transaction as order/session/bill/cash ledger. Retest table status, retained paid order code, conflict/stale bill, close-shift/report and cleanup flows on real Server/Client before restoring any PASS. Focused automated LAN cash tests passed; manual/two-device/WebView NOT RUN.

> **RETEST REQUIRED — 2026-09-30 LAN mark-clean authorization follow-up (Product QA/schema 1):** Remote NeedsCleaning→Available cleanup intentionally requires `DiningManage` for both command and exact-intent receipt, even when a cashier has `SalesAccess`/`SalesCheckout`; bill lock remains `SalesCheckout`. Removing `DiningManage` must return `401` and revoke the bearer, while closed shift/expired licence return `403` without logout. Retest table cleanup permission denial, manager success, lost-response receipt lookup with the same command ID, stale revision 409, restart/relogin and audit/table state. Focused App host/shell tests 27/27 (`lan-revocation-implementation.trx`); no checkout WebView, physical LAN, signed package or manual UAT.

# US-01 — Bàn và khu vực

> **RETEST REQUIRED — 2026-10-03 QR explicit settlement/receipt (Development/schema 1; Product QA):** Optional QR settlement route can commit authoritative Paid order and table NeedsCleaning; query-only funding must leave table unchanged. Retest ownership/conflict, permissions/shift/licence, original-command receipt after restart/lost reply, single table audit/event, downstream history/report and reconciled cleanup. Core 132/132 and non-HTTPS App 124/124 do not restore manual PASS; attempted HTTPS lifecycle fails certificate import before route. No operator QR activation; [checklist/evidence](../LAN-QR-PAYMENT.md).

> **RETEST REQUIRED — 2026-09-28 store-only LAN plain-bill reservation (Product QA/schema 1):** Command tạo bill món đơn giản trên bàn Available dùng revision để chuyển bàn thành Occupied và gắn mã đơn trong cùng transaction với bill/audit/receipt. Core liên quan 39/39; opt-in Windows HTTPS loopback probe xác thực actor/ca/Sales+Tables cả trên replay (App probe+role 23/23), nhưng MAUI/UI chưa đăng ký command và không có LAN bind, nên manual và E2E hai máy NOT RUN. Khi bật, thử hai nhân viên cùng chọn bàn, stale revision, món ngừng bán, thiếu quyền/ca/licence, mất phản hồi và retry cùng intent; kiểm bàn/bill/audit sau restart, backup/restore và cleanup. Chưa có thay đổi thao tác bàn cục bộ; không thêm config/backup format/installer; bảng receipt chỉ được tạo trên profile chạy prototype.

> **RETEST REQUIRED — 2026-09-28 lưu lại bill trên bàn đổi chủ (Product QA/schema 1):** Bàn gắn với bill cũ bị đổi mã đơn/trạng thái hoặc khu vực bị lưu trữ trước khi lưu chỉnh sửa: không được giành lại bàn, không thay bill/audit; sau đối soát thử lại, kiểm tra restart/quyền/ca/report và cleanup. Core 20/20; WebView bill + checkout 2/2 (không bao gồm UI conflict injection); manual/hai máy NOT RUN. Không đổi schema/config/backup/installer, cần restart binary mới.

> **RETEST REQUIRED — 2026-09-28 lưu bill khi bàn đang Chờ thanh toán/khu vực lưu trữ (Product QA/schema 1):** Lưu bill phải báo xung đột, không đổi bàn về Đang phục vụ, không ghi bill/audit; đối chiếu quyền/ca, reload/retry sau đối soát, restart và dọn dữ liệu thử. Core 23/23; WebView checkout/bill 3/3 (`lan-bill-table-state-20260928.trx`); thủ công/hai máy NOT RUN. Không đổi config/schema/backup, binary mới/restart.

> **RETEST REQUIRED — 2026-09-28 chuyển bill khi bàn nguồn bị chiếm (Product QA/schema 1):** Nếu bàn nguồn đổi mã đơn hoặc trạng thái trước khi chuyển, cả bill và bàn đích phải giữ nguyên; không ghi audit chuyển. Kiểm lại quyền/ca, retry sau đối soát, restart, lịch sử/report và cleanup. Core BillOperation+DiningTable 21/21; WebView chuyển giỏ và bill split/merge/restart 2/2 (`lan-table-release-20260928.trx`); hai máy/Android/manual NOT RUN. Binary mới/restart, config/schema/backup không đổi. Owner Product QA.

> **RETEST REQUIRED — 2026-09-28 hủy checkout giữ quyền bàn (Product QA/schema 1):** Nếu bàn đổi mã đơn, bị vô hiệu/lưu trữ, khu vực bị lưu trữ hoặc bàn Cần dọn trong khi bill khóa thanh toán, thao tác hủy phiên rỗng phải từ chối mà không đổi bàn/bill/audit hoặc mất payment session. Đối soát, thử lại sau khôi phục hợp lệ; kiểm tra restart, quyền/ca, audit/báo cáo và cleanup. Core BillOperation+DiningTable 20/20, WebView hủy bình thường và checkout bàn Paid 2/2; xung đột trên hai máy/Android/manual NOT RUN. Binary mới/restart; config/schema/backup không đổi. Owner Product QA.

> **RETEST REQUIRED — 2026-09-27 bàn xung đột sau Paid (Product QA/schema 1):** Thanh toán đã lưu nhưng bàn đổi trạng thái thì không ghi đè; giữ Paid, báo cần đối soát bàn trên checkout. Kiểm thử quyền/ca, retry/restart, dọn bàn/đơn, audit/report/cleanup. WebView conflict + happy checkout/restart 2/2 (`lan-postpaid-verified-final.trx`); manual/live/hai máy NOT RUN. Không đổi config/schema/backup; binary mới/restart.

> **RETEST REQUIRED — 2026-09-27 đổi bàn của giỏ chưa lưu (Product QA/schema 1):** Khi bàn đích vừa nhận đơn hoặc revision thay đổi, bàn nguồn và giỏ phải giữ nguyên; sau tải lại, chuyển sang bàn còn trống phải cập nhật đồng thời hai bàn, giữ trạng thái qua restart. Kiểm tra quyền, ca, lỗi/retry, audit/report, Android/hai thiết bị và cleanup. Core 13/13, Windows WebView switch conflict/recovery + select/restart 2/2 (`lan-cart-switch-core.trx`, `lan-cart-switch-and-select.trx`); manual/Android NOT RUN. Không đổi schema/config/backup; binary mới/restart.

> **RETEST REQUIRED — 2026-09-27 active order code (Product QA/schema 1):** Chọn/bỏ/chuyển bàn khi Occupied hoặc AwaitingPayment còn mã đơn phải từ chối ghi đè/xóa mã; kiểm tra giỏ vẫn khớp bàn, lỗi/retry, restart, audit và dọn sau thanh toán. Core hai kết nối 27/27; WebView checkout+transfer 2/2, guest QR→bill 1/1, nhưng case chọn bàn/restart NOT PASS vì WebView2 CDP/UI readiness trước khi vào luồng. Không đổi config/schema/backup; bản cập nhật cần restart, Android/hai máy/manual NOT RUN.

> **RETEST REQUIRED — 2026-09-27 probe LAN/ca (Product QA/schema 1):** Thử idempotency cùng command ID khi đổi ca: không được dọn lại hoặc tạo audit thứ hai. Pinned HTTPS/SQLite probe 5/5 (`lan-shift-replay-verified-20260927.trx`), nhưng endpoint chưa đăng ký trong sản phẩm và chưa test hai máy/Android. Không đổi schema/config/backup; khi phát hành cần binary mới/restart. Retest bàn sau thanh toán, quyền, ca, retry/restart và audit tại cửa hàng.

> **RETEST REQUIRED — 2026-09-27 bàn Cần dọn (Product QA/schema 1):** Ghi trạng thái muộn không được xóa/đổi mã đơn còn gắn trên bàn Cần dọn. Core bàn/đơn 24/24 (`lan-status-paid-core-20260927.trx`), WebView checkout + chuyển bàn 2/2 (`lan-status-paid-webview-20260927.trx`). Retest tay trạng thái bàn, thanh toán rồi chọn bàn/chuyển bàn/hủy giỏ, quyền, lỗi đồng thời, restart, audit/history và dọn bàn; không có E2E hai máy. No config/schema/backup impact, cập nhật binary/restart. Owner Product QA.

> **RETEST REQUIRED — 2026-09-27 bổ sung bảo vệ chuyển/khôi phục bàn (Product QA/schema 1):** Khôi phục/xóa bàn kiểm tra lại trạng thái ngay trong giao dịch; chuyển bàn từ chối mã đơn nguồn cũ/mã đơn bàn đích và tăng revision cả hai bàn. Core 8/8 (`lan-table-remaining-writers-20260927.trx`), Windows WebView chuyển bàn + CRUD/khôi phục 2/2 (`lan-remaining-writers-webview-20260927.trx`). Retest tay chuyển đơn đang mở, mã đơn đổi đồng thời, khôi phục/xóa và phân quyền, restart/audit/backup và đối chiếu báo cáo. Không có cấu hình/schema mới; cập nhật binary/khởi động lại; LAN hai thiết bị chưa chạy.


> **RETEST REQUIRED — 2026-09-27 sửa bàn sau thanh toán (Product QA/schema 1):** Màn quản lý nay lưu đúng revision/mã đơn đã đọc; SQLite từ chối bản sửa cũ, không cho lưu bàn Trống/Lưu trữ nếu mã đơn còn gắn bàn Cần dọn. Sửa tên/số ghế hợp lệ vẫn giữ mã đơn. Core bàn 6/6 (`lan-table-writer-final-core-20260927.trx`), Windows WebView `POS_RUN_WEBVIEW_E2E=1` CRUD và thanh toán→sửa tên→chặn lưu trữ 2/2 (`lan-writer-ui-code-final-20260927.trx`). Retest thủ công bàn trống/có khách/chờ trả/cần dọn, bản đọc cũ, lưu trữ/khôi phục, restart, quyền, backup/restore, audit/history và hai máy trước triển khai. Các thao tác cục bộ khác chưa nhận expected revision; không coi LAN đã hoàn thành. Không thêm config/env/schema/secret/backup format; cập nhật binary và khởi động lại. Owner Product QA.

> **2026-09-27 optional LAN mark-clean probe (Product QA, Development/schema 1):** Separate test-only Windows loopback command now proves NeedsCleaning → Available with current Sales+Tables entitlement, open shift, revision and durable command ID. Real TLS/SQLite App tests 5/5 (`lan-paid-guard-final-20260927.trx`) include lost-reply replay/reopen, competing distinct commands (one commit), exactly one actor/shift StatusChanged audit, conflicting revision, paid-order/same-table verification and missing/mismatched/cancelled/refunded order plus still-active bill/non-Paid payment session denial. Checkout retains a paid order code on NeedsCleaning; the probe now verifies and clears it atomically. Pinned loopback HTTPS + real SQLite cash `SavePaidAsync` using synthetic payment data passed; downstream Core dining/order-store 20/20 (`lan-paid-downstream-core-20260927.trx`); this is **not** a checkout→cleanup WebView flow; Windows first-run WebView 1/1 does not use this endpoint. The management SaveTable path now checks the revision, but other local status/transfer/restore writers still lack caller-supplied revisions; test/resolve all writer paths before enabling LAN. There is no product registration, client UI, actual LAN or Android integration. Existing US01 manual **RETEST REQUIRED** remains. When enabled in a future build, retest direct table UI and two devices for staff/shift/expired/permission denial, stale revision 409, double click/lost response/restart, no payment/order mutation, backup/restore of the command ledger and cleanup. No present operator config or default customer schema impact; do not represent this prototype as delivered table synchronization.

> **2026-09-27 read-only LAN tables probe (Product QA/schema 1):** test-only Windows HTTPS loopback endpoint exports active area/table display fields only after fresh employee/shift and live sales/tables licence checks; no order code and no UI or LAN binding. App real TLS/SQLite 2/2 with synthetic licence status, Windows startup 2/2 (UI does not call endpoint). **No impact to current table UI/manual workflow**, but existing US01 RETEST REQUIRED from earlier subscription/pagination work is not cleared; when an actual client ships, test paid tiers, closed shift, role revocation, archived tables, privacy, outage and real signed licence across two hosts. No new config, secret, schema, backup, installer or runtime restart requirement.

> **2026-09-25 E2E rerun:** bàn/khách hàng trong nhóm AuthTablesCustomersRegression 10/11; lỗi không thuộc bàn là URL setup cũ, đã sửa test và rerun 1/1. Chi tiết TRX: [đợt retest 20 US](RETEST-E2E-20260925.md). Kiểm thử tự động không thay thế manual US01 RETEST REQUIRED.

> **2026-09-25 UI retest:** `/tables` bỏ icon mũi tên trái đứng ngoài nút **Trước**. US01-01 đã RETEST REQUIRED; kiểm danh sách 2+ trang, trang đầu/cuối, đổi lọc, desktop/màn hẹp và bàn phím. Static App contract 20/20; WebView tạo bàn/restart đã qua 1/1 trước khi thêm assert icon, nhưng rerun với assert icon lỗi CDP timeout lúc restart (assert icon chạy trước lỗi). Không xem rerun là PASS; manual phân trang chưa xác nhận. Owner Product QA; dev/schema 1, không đổi dữ liệu/cấu hình/backup; cập nhật desktop và khởi động lại.


> **2026-09-25 — RETEST REQUIRED (US01):** Signed subscription gates now hide selected in-page actions and deny the table/customer write interfaces after expiry or on a missing module. Sales promo/coupon/loyalty controls and automatic kitchen dispatch change with the tier; verify Mini/Lite/Standard/Pro, invalid/expired licence, staff permissions, direct store/actions, retry/restart and no partial SQLite writes. Core 31/31 focused (including table/customer denial and kitchen skip), Windows MAUI synthetic signed tier/actions 1/1 (`subscription-actions-second.trx`); raw SQLite and other background writers are **not fully gated**. Historical PASS below is not current evidence. Owner Product QA, dev/schema 1, rebuild/restart desktop, backup before update; no config/secret/schema changes.

**Capability:** US-01 — Bàn và khu vực · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: hướng dẫn đã được làm rõ bằng checklist thao tác cụ thể; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.
>
> **Kết quả retest — 2026-09-11:** người dùng xác nhận US01-01 OK sau khi sửa title và chuẩn hóa footer/phân trang `/tables` theo trang **Quản lý món**.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US01-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công trang `/tables` cho khu vực và bàn; kết hợp `/` để xác nhận vận hành bán hàng. Ngoài phạm vi: thay đổi quyền mặc định, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Các tài khoản synthetic tách biệt: một có `DiningManage`, một chỉ có `SalesAccess`, và một không có các quyền này; mở ca nếu màn hình yêu cầu.
- Bật/tắt đúng module được nêu trong từng case; nếu case cần provider/thiết bị thì chỉ dùng sandbox, preview, loopback hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic tối thiểu: Khu UAT-01, bàn UAT-01A/B, station Bếp/Bar UAT-01. Không dùng credential/token thật. Trước khi chạy, ghi baseline số order, cash, stock, loyalty, invoice và audit để so sánh sau từng case.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US01-01 | Happy path | Mở `/tables, /`; tạo/chuẩn bị Khu UAT-01 và bàn UAT-01A/B; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công, audit/ledger liên quan có actor và lý do nếu màn hình yêu cầu; khu vực còn bàn bị chặn xóa; status bàn/bill/order snapshot khớp; không double order/cash. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | RETEST REQUIRED | Người dùng xác nhận OK ngày 2026-09-11 sau khi sửa title và chuẩn hóa phân trang `/tables`. 2026-09-25: subscription module/action/write change; retest on this build. |
| US01-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | RETEST REQUIRED | Người dùng xác nhận US01-02 OK ngày 2026-09-20 sau sửa lỗi chặn tên khu vực/bàn trùng đã chuẩn hóa. Automated evidence: focused Core 5/5 và WebView `Dining_blank_and_duplicate_names_are_rejected_without_partial_rows` passed. 2026-09-25: subscription module/action/write change; retest on this build. |
| US01-03 | Disabled/unavailable | Tắt module/toggle/provider sandbox hoặc mô phỏng unavailable được mô tả trong guide; với feature local luôn bật thì ghi không áp dụng và kiểm route/action fail-closed. | UI thể hiện unavailable rõ ràng, không báo thành công giả, không mutation/audit giả; phần bán hàng/local không liên quan vẫn hoạt động nếu có quyền. | RETEST REQUIRED | Không áp dụng: hiện ứng dụng không có feature toggle Bàn. Availability của `/tables` được kiểm soát bằng quyền. 2026-09-25: subscription module/action/write change; retest on this build. |
| US01-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `/tables, /`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | RETEST REQUIRED | 2026-09-11: focused WebView permission/navigation run passed 9/9, gồm `Cashier_has_no_privileged_navigation_and_direct_route_is_denied` và các case `Settings_route_and_management_routes_require_permissions`; không skipped. 2026-09-25: subscription module/action/write change; retest on this build. |
| US01-05 | Restart/offline | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | RETEST REQUIRED | 2026-09-11: WebView E2E `Dining_table_area_create_select_and_restart_persistence` và `Dining_table_checkout_transitions_and_takeaway_flow_persist` passed; khu vực/bàn, trạng thái đang phục vụ và trạng thái sau thanh toán được phục hồi qua restart. Đây là luồng local, không có online dependency cần ngắt mạng. 2026-09-25: subscription module/action/write change; retest on this build. |
| US01-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; nếu có bản ghi paid/published/posted thì thử sửa cùng version/revision. | Recovery rõ ràng; kết quả đúng một lần; bản ghi bất biến không bị sửa ngầm; không double cash/order/stock/point/invoice/ticket/export. | RETEST REQUIRED | 2026-09-11: WebView E2E `Dining_area_and_table_crud_archive_restore_and_confirm_delete` passed; Hủy thao tác xóa giữ nguyên dữ liệu, mở lại và xác nhận xóa thành công đúng một lần, dialog đóng và không còn bản ghi bàn/khu vực. 2026-09-25: subscription module/action/write change; retest on this build. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/tables, /`.
- **Dữ liệu synthetic tối thiểu:** Khu UAT-01, bàn UAT-01A/B. Ghi mã record/order/bill để đối chiếu lại sau restart.
- **Happy path:** tạo khu vực, tạo bàn, archive/restore/xóa an toàn, mở bill tại bàn, chuyển trạng thái bàn qua paid order. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử field bắt buộc trống, mã/tên/SĐT trùng, giá trị âm hoặc không đúng VND nguyên/số nguyên, ngày/giờ đảo ngược nếu có, record archived/disabled. Kỳ vọng lỗi rõ và không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle thì tắt rồi xác nhận UI fail closed; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và kiểm route permission thay thế.
- **Permission denial:** đăng nhập tài khoản thiếu quyền, kiểm link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không mutation.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng profile/database, ngắt mạng nếu flow không cần provider.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket trùng.
- **Đối chiếu downstream:** khu vực còn bàn bị chặn xóa; status bàn/bill/order snapshot khớp; không double order/cash. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **lưu khu vực, bàn, trạng thái và snapshot bàn trên đơn**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

Thay đổi 2026-09-19 chỉ bổ sung kiểm tra tên khu vực duy nhất toàn cửa hàng và tên bàn duy nhất trong cùng khu vực sau chuẩn hóa khoảng trắng/hoa-thường. **Không đổi schema, environment/config, installer, backup hoặc restart requirement.** Database cũ có thể đã có tên trùng; không tự migration/xóa dữ liệu, quản lý phải backup và đổi tên qua UI trước khi sửa tiếp.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewFnbRoadmapTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Evidence 2026-09-11: `POS_RUN_WEBVIEW_E2E=1 dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-build --filter "FullyQualifiedName~Dining_table_area_create_select_and_restart_persistence|FullyQualifiedName~Dining_area_and_table_crud_archive_restore_and_confirm_delete|FullyQualifiedName~Dining_table_checkout_transitions_and_takeaway_flow_persist"` — **3/3 passed**, không skipped.
- Permission evidence 2026-09-11: focused `Cashier_has_no_privileged_navigation_and_direct_route_is_denied|Settings_route_and_management_routes_require_permissions` WebView run — **9/9 passed**, không skipped.
- Lệnh/evidence tổng quát: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| Người dùng UAT | 2026-09-11; impacted 2026-09-19 | current development build · schema 1 · commit pending | Windows · local UAT profile | Local POS; không có provider/feature toggle Bàn/bếp | Retest required | US01-01 giữ evidence cũ; US01-02 phải chạy lại sau thay đổi chặn tên khu vực/bàn trùng chuẩn hóa. Focused Core/WebView đã pass nhưng không thay thế manual sign-off. |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.
## 2026-09-30 LAN workspace v2 impact

Status impact: RETEST REQUIRED for LAN table visibility/cleaning from Client. Table state is now included in the atomic workspace snapshot and table mutations append workspace events; retest direct table status visibility, mark-clean receipt recovery and stale cursor resync.
