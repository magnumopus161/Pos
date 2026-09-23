# US-25 — Thanh toán tích hợp và đối soát

**Capability:** US-25 — Thanh toán tích hợp và đối soát · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ (2026-09-23): synthetic Windows MAUI WebView 30/30, report 2/2, denial 1/1, Core 36/36, App contracts 35/35; thêm E2E **profile/database/WebView sạch** từ setup → UI credential → paid → native restart → reconcile/history 1/1 (`us25-clean-profile-bootstrap-final.trx`, cùng một regression 2/2). US25-02/03/04/05/06 có **automated E2E PASS** cho phạm vi phần mềm được mô tả ở bảng dưới; UAT độc lập vẫn `NOT RUN` trừ US25-04 được xác định automated-only. Live merchant/bank E2E đã có opt-in có giám sát nhưng **SKIPPED / NOT RUN** do chưa được cấp test-merchant credentials và không có người chuyển khoản; không tính PASS. Desktop US25 dùng polling HTTPS tới PayOS, **không cung cấp inbound HTTPS webhook/relay**: đây là hạng mục triển khai tương lai chứ không phải bước khả thi của desktop hiện tại (webhook `/api/payments/payos/webhook` thuộc website licence riêng). Manual US25-01/02/03/05/06 vẫn `NOT RUN` cho live settlement, mất mạng thực và ký duyệt độc lập trên máy sạch; profile sạch tự động không thay thế máy sạch độc lập.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US25-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `/payment-reconciliation` cho thanh toán tích hợp và đối soát. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: tài khoản **Quản trị viên hệ thống** tích hợp và một custom role có Settings/reconciliation nhưng không phải built-in administrator; mở ca nếu màn hình yêu cầu.
- Credential PayOS desktop phải được nhập trong trường password và xác nhận bằng mật khẩu hiện tại của built-in administrator. Không tạo biến môi trường PayOS cho desktop; chỉ dùng credential synthetic/test được phê duyệt.
- Bật/tắt đúng module được nêu trong từng case; nếu case cần provider/thiết bị thì chỉ dùng sandbox, preview, loopback hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic tối thiểu: đơn UAT-25 cash + provider sandbox, callback duplicate. Không dùng credential/token thật. Trước khi chạy, ghi baseline số order, cash, stock, loyalty, invoice và audit để so sánh sau từng case.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US25-01 | Happy path | Mở `checkout, provider sandbox, /history reconciliation`; tạo/chuẩn bị đơn UAT-25 cash + provider sandbox, callback duplicate; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Sau khi tạo QR, checkout tự kiểm tra cùng reference và chỉ mở xác nhận khi PayOS trả bằng chứng PAID đúng reference/amount; không cần bấm **Kiểm tra lại**. Dữ liệu persisted, settlement/report khớp provider, duplicate không double cash/order. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | NOT RUN | 2026-09-21 current-tree automated mapping passed for auto-poll verified checkout, exact settlement and both cash/split report variants; independent live merchant/bank UAT remains open. |
| US25-02 | Invalid/boundary | Thử thiếu từng PayOS key/mật khẩu, sai mật khẩu admin, provider trả sai số tiền/reference, kết quả đối soát thiếu lý do; thử thêm host không HTTPS và VND không nguyên qua hợp đồng Core. Không áp dụng mã/tên trùng hay ngày đảo ngược cho màn hình thanh toán. | Lỗi field-local hoặc alert rõ; không lưu credential, order hoặc audit thanh toán một phần. | NOT RUN | **E2E automated PASS:** `us25-credentials-empty-boundary.trx` 1/1 cho ba field trống, sai mật khẩu và persistence; `us25-02-to-06-expanded-final.trx` cho mismatch và lý do đối soát; Core `us25-available-core-20260923.trx` 74/74 cho các hợp đồng provider/VND. Independent UAT chưa ký. |
| US25-03 | Disabled/unavailable | Tắt QR/để trống PayOS credential, kiểm phương thức QR/kết hợp không xuất hiện; tạo QR pending rồi chặn HTTPS bằng proxy dead-loopback chỉ ở process POS, thử kiểm tra lại và bán hàng local. | QR không xác nhận giả; đơn chưa paid, màn hình local còn dùng được; lỗi mạng có thông báo an toàn. | NOT RUN | **E2E automated PASS:** `us25-02-to-06-expanded-final.trx` 35/35 bao gồm disabled/unavailable và `us25-offline-verified.trx` 1/1 cho outbound HTTPS bị chặn. Không phải rút dây mạng vật lý; UAT hiện trường chưa ký. |
| US25-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `checkout, provider sandbox, /history reconciliation`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | PASS (AUTOMATED) | Current-tree 2026-09-21 aggregate passed the `/payment-reconciliation` cashier case; the complete permission retry then passed 24/24 in `us25-permission-retry-current-20260921.trx`, confirming the earlier unrelated `/inventory` login timeout was transient. |
| US25-05 | Restart/offline | Tạo QR pending, khởi động lại POS với HTTPS proxy dead-loopback, xác nhận cùng reference không paid; kiểm order local, sau đó restart process về provider E2E matched và retry đúng reference. | Pending/unknown không tự thành paid; retry sau restart tạo đúng một order và một dòng lịch sử. | NOT RUN | **E2E automated PASS:** `us25-offline-verified.trx` 1/1; chạy process Windows thật, cô lập outbound HTTPS, xác nhận lỗi PayOS và recovery với cùng reference. Máy/merchant thật và ngắt NIC vật lý chưa có UAT độc lập. |
| US25-06 | Failure/retry/recovery | Retry cùng reference sau unavailable/restart, refresh provider hai lần và gửi duplicate evidence; kiểm trạng thái điều tra/audit sau restart. Version/revision không phải thao tác sửa đơn paid từ UI này. | Có đúng một order, settlement và dòng đối soát; audit lý do giữ nguyên, không tự sửa paid order. | NOT RUN | **E2E automated PASS:** `us25-02-to-06-expanded-final.trx` 35/35 gồm duplicate/refresh/restart, `us25-offline-verified.trx` 1/1 cho retry từ lỗi HTTPS, `us25-double-click-first.trx` 1/1 cho hai click xác nhận trong cùng browser task → đúng một paid order và một dòng đối soát. Independent UAT chưa ký. |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `checkout, provider sandbox, /history reconciliation`.
- **Dữ liệu synthetic tối thiểu:** đơn UAT-25 cash + provider sandbox, callback duplicate. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** tạo QR rồi không bấm **Kiểm tra lại**; quan sát POS tự chuyển sang **PayOS đã xác minh giao dịch tự động** và mở nút xác nhận. Tiếp tục kiểm thanh toán success, timeout/unknown, duplicate callback, manual reconcile và refund. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử thiếu API Key, thiếu Checksum Key, thiếu/sai mật khẩu quản trị viên, custom Settings role cố lưu/xóa credential, API host không HTTPS và amount/ref provider không khớp. Giá trị VND không nguyên được chặn ở Core (không có ô chỉnh amount QR trên checkout). Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi settings/credential/audit một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn khi QR còn pending/unknown, mở lại cùng database/profile và trở lại checkout. Kỳ vọng cùng reference được phục hồi, không tạo attempt/order mới; chỉ bằng chứng PAID hợp lệ mới chuyển success. Automated E2E chặn outbound HTTPS của POS bằng proxy dead-loopback và xác nhận fail-closed; UAT trên máy/ngân hàng thật cần thử rút mạng vật lý, đối chiếu tài khoản rồi nối lại trước khi retry. Bán hàng local không liên quan tiếp tục hoạt động.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** idempotency key; unknown không thành paid tự động; settlement/report khớp provider; duplicate không double cash/order. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

2026-09-23: chỉ bổ sung test harness và evidence; **No impact** đến desktop runtime, schema, quyền, installer, deployment/update/backup hoặc operator UI. Có bốn biến **runner UAT opt-in** mới (ghi tại `docs/deployment/CONFIGURATION.md`); không phải cấu hình desktop/portal, không cần restart sản phẩm. Support runbook làm rõ webhook website khác với polling desktop; người chạy UAT chịu trách nhiệm khóa secret, kiểm tiền và hủy link pending khi thất bại.

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **xác minh amount/reference, Unknown an toàn, settlement idempotent**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewPaymentReconciliationTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Automated evidence — 2026-09-13 requested WebView run

- 2026-09-20 PayOS-only checkout: QR provider selection was removed; manual QR and local VietQR are no longer offered or accepted. `TestResults/payos-only-payment-methods-authoritative.trx` passed **16/16** real-MAUI cases across cash, independent-EDC card, verified PayOS QR, cash+PayOS split, unavailable/mismatch/duplicate/missing outcomes, restart recovery, configuration deletion and method visibility. QR has no manual confirmation field or domain fallback.
- 2026-09-20 protected desktop credentials: `TestResults/us25-local-credential-webview-final.trx` passed **3/3** real-MAUI WebView tests. It proves fixed-reference environment values are ignored, wrong administrator password makes no credential change, successful DPAPI-backed save clears secret inputs, status survives native restart, password-confirmed deletion fails closed, and existing settlement/reconciliation flows still pass.
- `TestResults/us25-local-credential-core-final.trx` passed **23/23** focused Core/Data tests for built-in-administrator-only save/delete, wrong-password no-mutation, fixed protected references, persistent actor audit, rejection of editable references, DPAPI roundtrip/non-plaintext storage and PayOS provider/reconciliation contracts. `TestResults/us25-local-credential-ui-contracts.trx` passed **34/34** design/accessibility contracts.
- Earlier migration baseline: `TestResults/us25-payos-downstream-final-20260920.trx` passed **33/33** real-MAUI WebView payment, dynamic-QR, PayOS reconciliation and payment/settings persistence tests. The focused `us25-payos-final-20260920.trx` subset passed **2/2**, covering a PayOS-verified payment settling exactly once, matching reconciliation totals, and a missing provider payment-link resolution/reason surviving native restart.
- `TestResults/us25-payos-provider-final-20260920.trx` passed **14/14** focused provider/reconciliation tests, including PayOS request HMAC, response/webhook signature rejection, exact amount/reference handling and trusted API-host validation. Current PayOS-only Core evidence `payos-only-core-authoritative.trx` passed **58/58**; design/accessibility contracts passed **35/35** in `payos-only-ui-contracts.trx`; responsive provider states passed **2/2** in `payos-only-design-final.trx`; cash/split reports passed **2/2** in `payos-only-report-final.trx`.
- Earlier SePay payment evidence is superseded and must not be used for the current PayOS build. Automated simulation/contract evidence is not live merchant/bank settlement. The desktop has no inbound HTTPS callback relay; only the separate licence website has that endpoint. An approved low-value merchant transfer and independent bank statement reconciliation remain required.

## Production smoke and QR-render evidence — 2026-09-21

- US25-01 through US25-06 automated functional mapping was rerun in `TestResults/us25-01-to-06-current-20260921.trx`. All **33 directly mapped US-25 cases passed**: the four payment/dynamic-QR/reconciliation/settings classes (30), both report variants (2), and the `/payment-reconciliation` permission case (1). The broader command also ran other permission routes and therefore recorded **55 passed / 1 failed** overall; the sole failure was an unrelated `/inventory` login timeout. The complete permission group immediately passed **24/24** in `TestResults/us25-permission-retry-current-20260921.trx`, with 0 failed/skipped. This refreshes automated evidence only; US25-01/02/03/05/06 remain `NOT RUN` for the guide's independent live/manual steps.
- Current-tree rerun at commit `fcfcfd95704e32bb15a4411ba878687c33776c34`: `TestResults/us25-rerun-current-20260921.trx` completed in **4m19s** with **30 passed / 0 failed / 0 skipped**. It used `POS_RUN_WEBVIEW_E2E=1` and the complete focused filter `WebViewPaymentTests|WebViewDynamicQrTests|WebViewPaymentReconciliationTests|WebViewSettingsTests` against the real Windows MAUI WebView. This supersedes the same-count automatic-poll aggregate as the latest functional US-25 evidence; it is still deterministic software evidence, not independent merchant/bank sign-off.
- The earlier downstream design/page-quality selection `TestResults/us25-remaining-e2e-20260921.trx` recorded **3 passed / 6 failed / 0 skipped**: two QR audits found qrcodejs's fallback `<img>` without `alt`, and four `/payment-reconciliation` viewport audits found TitleBarKit forcing generic `system-ui`.
- Those six failures are superseded by `TestResults/next-wave-m1-us25-quality-final-20260922.trx`: **7 passed / 0 failed / 0 skipped**. Unpoly `f439679` makes generated QR canvas/image renderers decorative and gives the fallback image `alt=""`; TitleBarKit `58cb6dd` inherits the loaded host font. Both QR states and `/payment-reconciliation` at 1440/1024/390/320 now pass axe, font and overflow checks. This restores automated page-quality evidence only and does not replace live merchant/bank UAT.
- `TestResults/us25-auto-poll-full-final.trx`: **30 passed / 0 failed / 0 skipped** across the complete current `WebViewPaymentTests`, `WebViewDynamicQrTests`, `WebViewPaymentReconciliationTests` and `WebViewSettingsTests` selection. The focused automatic-poll set passed **6/6** in `us25-auto-poll-focused.trx`. It proves full QR and cash+QR become provider-verified without pressing **Kiểm tra lại**, pending/unknown recovery remains fail-closed across restart, mismatched/unavailable evidence never unlocks checkout, duplicate evidence creates no duplicate order, and the manual button remains fallback coverage.
- `payos-real-ui-and-edc-guidance-authoritative.trx`: **4 passed / 0 failed / 0 skipped**. Checkout renders the provider payload as a generated QR canvas for full QR and cash+QR, keeps confirmation locked until verified, and explains why Integrated EDC without a device connection hides the Card action.
- A credential-redacted production smoke created a real **2.000 ₫** PayOS payment request, received a signed pending response with a 150-character `000201…` EMV QR payload, then cancelled the request successfully.
- A later operator transfer for **5.940 ₫** was independently queried through the PayOS payment-request API and returned `PAID`, exact amount paid, zero remaining and one transaction. It exposed the missing automatic checkout polling and motivated this repair. UI completion and independent merchant sign-off are still required, so manual case statuses remain unchanged.

## Automated rerun — 2026-09-23 (không thay thế manual UAT)

- `tests/Pos.E2E.Tests/TestResults/us25-current-full-functional.trx`: **30 passed / 0 failed / 0 skipped**, `POS_RUN_WEBVIEW_E2E=1`, toàn bộ `WebViewPaymentTests|WebViewDynamicQrTests|WebViewPaymentReconciliationTests|WebViewSettingsTests`. US25-01: PayOS auto-poll, xác minh đúng amount/reference và settlement; US25-02: sai password, provider mismatch/unavailable, lý do đối soát thiếu dưới FieldError; US25-03: thiếu credential, phương thức bị ẩn, unavailable fail-closed; US25-05: native restart với credential, pending/unknown và resolution; US25-06: duplicate evidence không nhân order và refresh hai lần giữ đúng một dòng cùng lý do xử lý. Lần chạy đầu của case bổ sung (`us25-resolution-boundary.trx`) bị race khi checkout phục hồi điều hướng sau login; test chờ màn hình checkout trước khi vào reconciliation và rerun riêng qua 1/1 (`us25-resolution-boundary-final.trx`), sau đó cả nhóm qua 30/30.
- `tests/Pos.E2E.Tests/TestResults/us25-current-reports-permissions.trx`: **2/2**, cash/split report sau restart; `us25-current-denial.trx`: **1/1** cashier không thấy link và direct route bị chặn. Lượt lọc đầu của permission không chọn được test nào, không tính là evidence.
- Bổ sung quality E2E: `tests/Pos.E2E.Tests/TestResults/us25-current-quality.trx` **4/4** cho `/payment-reconciliation` ở 1440/1024/390/320; `us25-current-qr-quality.trx` **2/2** cho QR pending/unknown/error ở 1440/390 (axe, font, clipping và trạng thái nút). Đây là kiểm tra UI, không phải chứng nhận live PayOS.
- `tests/Pos.Core.Tests/TestResults/us25-current-core.trx`: **36/36** các lớp payment configuration/provider reconciliation/payment; `tests/Pos.App.Tests/TestResults/us25-current-app-contracts.trx`: **35/35** design/accessibility contracts.
- **Clean-profile E2E hiện tại:** `tests/Pos.E2E.Tests/WebViewPayOsCleanProfileTests.cs` chạy setup admin, login/open shift, nhập credential giả qua UI, bán hàng, auto-verify, native restart rồi đối soát/history trên cùng một profile mới; `us25-clean-profile-bootstrap-final.trx` **2/2** gồm case mới và regression settlement. Ba lần chạy đầu khi viết case bị lỗi đồng bộ login/onboarding hoặc đọc mã order quá sớm; đã chờ URL, onboarding và `ORD-` trước thao tác, sau đó chạy qua. Đây là profile sạch tự động, không phải dry-run máy sạch độc lập.
- **Live merchant test (chưa chạy):** `WebViewPayOsCleanProfileTests.Approved_live_merchant_transfer_settles_exactly_once_after_bank_payment` mặc định skip (`us25-live-not-run.trx`: **0 passed / 1 skipped**). Chỉ chạy trên máy UAT tách biệt khi chủ merchant phê duyệt số tiền **2.160 ₫** và người chuyển khoản test sẵn sàng, nạp ba credential `POS_E2E_LIVE_PAYOS_*` bằng runner secret store, đặt `POS_E2E_LIVE_PAYOS=1` và `POS_RUN_WEBVIEW_E2E=1`, filter chính xác tên test `Approved_live_merchant_transfer_settles_exactly_once_after_bank_payment`. Test tạo QR thật (không mô phỏng), chờ người test chuyển khoản, xác minh một order/đối soát/restart; nó **không** tự chuyển tiền. Không dùng DB/merchant thật đang vận hành, không chụp màn hình secret, giữ evidence đã redaction. Nếu không chuyển khoản hoặc test timeout, người phụ trách phải hủy payment link pending trong PayOS và đối chiếu không có tiền vào trước khi đóng hồ sơ; test không tự chuyển tiền hoặc tự hủy giao dịch trên provider. Không được coi case PASS trước khi test chạy thành công và người độc lập ký nhận sao kê.
- **HTTPS callback:** desktop US25 không có endpoint inbound để E2E từ PayOS; hợp đồng webhook ký được kiểm ở Core, nhưng một relay công khai cần được thiết kế/triển khai riêng trước khi có bài E2E qua HTTPS. Website licence có endpoint webhook riêng và guide LICWEB; không dùng kết quả website để chứng nhận desktop. Các case còn chờ live settlement, offline vật lý, thiết bị/hardware và ký duyệt độc lập. Full WebView suite ngoài nhóm ảnh hưởng chưa chạy; release cần chạy lại các downstream payment/checkout/report/permission với provider UAT.

## Rerun E2E khả thi tại máy hiện tại — 2026-09-23

- **US25-02/03/04/05/06 automated E2E: PASS** cho invalid/credential, disabled và blocked HTTPS, cashier deny, native restart/recovery, duplicate và audit; `us25-02-to-06-expanded-final.trx` **35/35**, `us25-credentials-empty-boundary.trx` **1/1** (bổ sung sau lượt 35/35), `us25-offline-verified.trx` **1/1**, `us25-double-click-first.trx` **1/1** (bổ sung double-click checkout, sau lượt 35/35); cả ba case mới/thay đổi chạy lại cùng nhau **3/3** trong `us25-02-to-06-new-boundaries-combined.trx`. Kịch bản offline: chỉ chặn outbound HTTPS của process POS bằng dead-loopback proxy, KHÔNG ngắt mạng cả máy; tạo pending reference trong E2E adapter trước đó, thử real PayOS adapter khi HTTPS bị chặn, rồi khởi động lại với adapter deterministic matched trên cùng reference. Nó không xác nhận ngân hàng thật. Test runner đổi environment **chỉ qua restart** của process sở hữu profile, không tác động mạng máy chủ.
- Trạng thái cột checklist là **nghiệm thu độc lập**, không phải trạng thái automated. Theo quy tắc dự án, không đổi US25-02/03/05/06 từ `NOT RUN` sang manual PASS chỉ vì automation. Muốn gộp thành automated-only cần duyệt phạm vi, đặc biệt outage mạng vật lý/live merchant và chữ ký của người không viết tính năng. US25-04 đã được xác định PASS (AUTOMATED).

- `POS_RUN_WEBVIEW_E2E=1`, filter payment/dynamic QR/reconciliation/settings, clean profile, cash/split report và cashier permission: `tests/Pos.E2E.Tests/TestResults/us25-available-e2e-20260923.trx` **55 passed / 2 failed / 0 skipped** (57 selected). Hai lỗi: clean-profile login `WaitForFunctionAsync` quá 10 giây sau native restart; cross-page label audit trả về font-size rỗng ở `/menu-management`. Rerun đúng **hai test bị lỗi**, không bỏ qua: `us25-available-e2e-retry-20260923.trx` **2 passed / 0 failed / 0 skipped**. Đây là kết quả kết hợp, **không phải một lượt aggregate 57/57 sạch**; nếu cần release gate nguyên lượt thì phải chạy lại toàn filter. Không thay đổi production code để che lỗi timeout.
- QR pending/unknown/error ở 1440/390 và đối soát 1440/1024/390/320: `us25-available-quality-20260923.trx` **6/6**. Core `us25-available-core-20260923.trx` **74/74** (filter payment/PayOS/reconciliation); App accessibility/design contracts `us25-available-ui-contracts-20260923.trx` **35/35**.
- Trên runner này **không có** biến live merchant/credential (`POS_E2E_LIVE_PAYOS*`); không có người được duyệt thực hiện chuyển khoản. Không tạo giao dịch thật, không đánh live case PASS, không thay đổi trạng thái manual `NOT RUN`. Synthetic unavailable/restart được chạy, nhưng không gọi là sự cố mạng vật lý, không thay thế người độc lập nghiệm thu máy sạch. Full WebView suite ngoài các nhóm nêu trên không chạy vì thay đổi chỉ liên quan US25.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.
