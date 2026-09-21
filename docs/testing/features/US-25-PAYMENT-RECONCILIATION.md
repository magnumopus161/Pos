# US-25 — Thanh toán tích hợp và đối soát

**Capability:** US-25 — Thanh toán tích hợp và đối soát · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: hướng dẫn đã được làm rõ bằng checklist thao tác cụ thể; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.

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
| US25-01 | Happy path | Mở `checkout, provider sandbox, /history reconciliation`; tạo/chuẩn bị đơn UAT-25 cash + provider sandbox, callback duplicate; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Sau khi tạo QR, checkout tự kiểm tra cùng reference và chỉ mở xác nhận khi PayOS trả bằng chứng PAID đúng reference/amount; không cần bấm **Kiểm tra lại**. Dữ liệu persisted, settlement/report khớp provider, duplicate không double cash/order. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | NOT RUN | Automated regression passed; independent manual UAT remains open. |
| US25-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | NOT RUN | ____ |
| US25-03 | Disabled/unavailable | Tắt module/toggle/provider sandbox hoặc mô phỏng unavailable được mô tả trong guide; với feature local luôn bật thì ghi không áp dụng và kiểm route/action fail-closed. | UI thể hiện unavailable rõ ràng, không báo thành công giả, không mutation/audit giả; phần bán hàng/local không liên quan vẫn hoạt động nếu có quyền. | NOT RUN | ____ |
| US25-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `checkout, provider sandbox, /history reconciliation`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | PASS (AUTOMATED) | 2026-09-13: `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-e2e-us27-05/... dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --filter FullyQualifiedName~WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied ...` expanded permission run passed 23/23 for `/payment-reconciliation` protected route/direct navigation; cashier link hidden and direct URL redirected to access denied. |
| US25-05 | Restart/offline | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | NOT RUN | ____ |
| US25-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; nếu có bản ghi paid/published/posted thì thử sửa cùng version/revision. | Recovery rõ ràng; kết quả đúng một lần; bản ghi bất biến không bị sửa ngầm; không double cash/order/stock/point/invoice/ticket/export. | NOT RUN | ____ |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `checkout, provider sandbox, /history reconciliation`.
- **Dữ liệu synthetic tối thiểu:** đơn UAT-25 cash + provider sandbox, callback duplicate. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** tạo QR rồi không bấm **Kiểm tra lại**; quan sát POS tự chuyển sang **PayOS đã xác minh giao dịch tự động** và mở nút xác nhận. Tiếp tục kiểm thanh toán success, timeout/unknown, duplicate callback, manual reconcile và refund. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: thiếu một trong hai PayOS key, sai mật khẩu quản trị viên, custom Settings role cố lưu/xóa credential, API host sai, số tiền không đúng đơn vị VND nguyên, trạng thái/version/revision cũ. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi settings/credential/audit một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn khi QR còn pending/unknown, mở lại cùng database/profile và trở lại checkout. Kỳ vọng cùng reference được phục hồi, tự kiểm tra lại theo PayOS, không tạo attempt/order mới; chỉ bằng chứng PAID hợp lệ mới chuyển success. Khi mất mạng, trạng thái vẫn fail-closed và bán hàng không liên quan tiếp tục hoạt động.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** idempotency key; unknown không thành paid tự động; settlement/report khớp provider; duplicate không double cash/order. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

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
- Earlier SePay payment evidence is superseded and must not be used for the current PayOS build. This remains automated simulation/contract evidence only; payOS has no separate sandbox in this workflow, so an approved low-value merchant transaction, portal/bank reconciliation and external HTTPS callback relay still require independent sign-off.

## Production smoke and QR-render evidence — 2026-09-21

- `TestResults/us25-auto-poll-full-final.trx`: **30 passed / 0 failed / 0 skipped** across the complete current `WebViewPaymentTests`, `WebViewDynamicQrTests`, `WebViewPaymentReconciliationTests` and `WebViewSettingsTests` selection. The focused automatic-poll set passed **6/6** in `us25-auto-poll-focused.trx`. It proves full QR and cash+QR become provider-verified without pressing **Kiểm tra lại**, pending/unknown recovery remains fail-closed across restart, mismatched/unavailable evidence never unlocks checkout, duplicate evidence creates no duplicate order, and the manual button remains fallback coverage.
- `payos-real-ui-and-edc-guidance-authoritative.trx`: **4 passed / 0 failed / 0 skipped**. Checkout renders the provider payload as a generated QR canvas for full QR and cash+QR, keeps confirmation locked until verified, and explains why Integrated EDC without a device connection hides the Card action.
- A credential-redacted production smoke created a real **2.000 ₫** PayOS payment request, received a signed pending response with a 150-character `000201…` EMV QR payload, then cancelled the request successfully.
- A later operator transfer for **5.940 ₫** was independently queried through the PayOS payment-request API and returned `PAID`, exact amount paid, zero remaining and one transaction. It exposed the missing automatic checkout polling and motivated this repair. UI completion and independent merchant sign-off are still required, so manual case statuses remain unchanged.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.
