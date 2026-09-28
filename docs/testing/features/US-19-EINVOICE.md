# US-19 — Hóa đơn điện tử production

> 2026-09-26: selected Xinvoice sandbox/settings Windows WebView 2/2 plus focused Core selection 39/39 ([evidence](NOT-RUN-AUTOMATION-20260926.md)); these do **not** issue legal invoices. US19-01/02/03/05/06 remain NOT RUN for approved live issuer/tenant, failure/recovery and independent legal UAT.

> **2026-09-25 E2E rerun:** EInvoice 2/2 (`us-retest-19-20-23-24-25-20260925.trx`), mock/sandbox only; [chi tiết](RETEST-E2E-20260925.md). Live Xinvoice/tax/legal và manual US19 RETEST REQUIRED/NOT RUN, không phát hành hóa đơn pháp lý dựa trên test này.

> **RETEST REQUIRED — 2026-09-25 Debug draft-only candidate:** Bản Debug chỉ POST `/invoices/draft` khi chọn Xinvoice; không cấp `xinvoice:invoice:issue` cho Custom App dùng thử. Chỉ cấp `xinvoice:invoice:draft` và `xinvoice:invoice:read`, xoay vòng secret đã lộ và nhập secret mới trực tiếp trên máy test. Bản Release vẫn gọi `/invoices/issue`: **KHÔNG test bằng credentials thật khi chưa có bên bán hợp lệ, người duyệt và nghiệp vụ thuế xác nhận**. Dùng profile UAT riêng, sao lưu, thanh toán đơn không thuế/chiết khấu/phí bằng dữ liệu được chủ tenant cho phép; xác minh đúng một nháp trên Xinvoice, nháp chưa gửi CQT, POS báo “chờ duyệt”, không có số hóa đơn/record issued; tra trạng thái, khởi động lại, thử quyền thiếu, timeout và không gửi trùng. Nếu API trả lỗi/thiếu metadata, giữ Unknown và đối soát thủ công; không tự phát hành. Mock Core không thay live/independent UAT; kiểm thử hợp pháp và điều chỉnh vẫn NOT RUN. Owner Product QA, schema 1.

**Capability:** US-19 — Hóa đơn điện tử production · **Applies to:** current development build · **Schema:** 1 · **Owner:** Product QA · **Last verified:** Chưa được người độc lập xác minh

> Trạng thái chứng cứ: hướng dẫn đã được làm rõ bằng checklist thao tác cụ thể; phần ký xác nhận bên dưới còn trống. Không dùng tài liệu này để suy ra chứng nhận production, provider, thiết bị hoặc máy sạch.

## Cách dùng checklist

1. Điền thông tin lượt chạy bên dưới; dùng một database/profile UAT riêng.
2. Chạy các case `US19-01` trở đi theo thứ tự; không bỏ qua precondition và cleanup.
3. Mỗi case chỉ nhận một trạng thái: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` hoặc `RETEST REQUIRED`.
4. Ghi evidence/issue ngay trên đúng dòng case. Automated PASS không thay thế manual UAT.

| App version/commit | Database/profile | Tester | Ngày giờ |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Phạm vi

Kiểm thử thủ công `/einvoices và /settings` cho hóa đơn điện tử production. Ngoài phạm vi: thay đổi quyền/default, dùng dữ liệu thật, hoặc tuyên bố GA. Nguồn cấu hình duy nhất là [CONFIGURATION.md](../../deployment/CONFIGURATION.md).

## Điều kiện tiên quyết

- Windows và WebView2 theo [hướng dẫn cài đặt](../../deployment/INSTALL-WINDOWS.md); profile/database kiểm thử tách biệt và đã backup.
- Hai tài khoản synthetic: một có quyền `Invoices.Issue / Invoices.Manage`, một không có quyền; mở ca nếu màn hình yêu cầu.
- Bật/tắt đúng module được nêu trong từng case; nếu case cần provider/thiết bị thì chỉ dùng sandbox, preview, loopback hoặc thiết bị test đã được phê duyệt.
- Ghi app version, schema, commit và giờ bắt đầu; không chụp secret, SĐT/email thật hoặc endpoint nội bộ.

## Dữ liệu kiểm thử

Dùng dữ liệu synthetic tối thiểu: đơn paid UAT-19 có tax/customer synthetic. Không dùng credential/token thật. Trước khi chạy, ghi baseline số order, cash, stock, loyalty, invoice và audit để so sánh sau từng case.

## Kịch bản kiểm thử

| ID | Nhóm | Các bước phải làm | Kết quả mong đợi | Trạng thái | Evidence / Issue |
|---|---|---|---|---|---|
| US19-01 | Happy path | Mở `/history, invoice settings/provider sandbox`; tạo/chuẩn bị đơn paid UAT-19 có tax/customer synthetic; thực hiện đúng happy path trong mục Chi tiết thực thi bắt buộc; refresh hoặc mở lại record sau khi lưu. | Dữ liệu persisted, UI báo thành công, audit/ledger liên quan có actor và lý do nếu màn hình yêu cầu; provider id/status stored; pending/unknown không coi là success; invoice payload không lộ secret; correction gắn order gốc. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc. | NOT RUN | ____ |
| US19-02 | Invalid/boundary | Chạy các lỗi bắt buộc trong mục Invalid/boundary: field trống, mã/tên trùng, giá trị âm/sai đơn vị, ngày/giờ đảo ngược, revision/status cũ hoặc record disabled/archived nếu feature hỗ trợ. | Mỗi lỗi bị chặn bằng thông báo tiếng Việt field-local hoặc alert rõ ràng; không ghi một phần; baseline tài chính/tồn kho không đổi. | NOT RUN | ____ |
| US19-03 | Disabled/unavailable | Tắt module/toggle/provider sandbox hoặc mô phỏng unavailable được mô tả trong guide; với feature local luôn bật thì ghi không áp dụng và kiểm route/action fail-closed. | UI thể hiện unavailable rõ ràng, không báo thành công giả, không mutation/audit giả; phần bán hàng/local không liên quan vẫn hoạt động nếu có quyền. | NOT RUN | ____ |
| US19-04 | Permission denial | Đăng nhập tài khoản thiếu quyền ghi trong Điều kiện tiên quyết; kiểm navigation, direct URL trên `/history, invoice settings/provider sandbox`, và thử submit/action nếu nút còn hiện do cache. | Link/action bị ẩn hoặc Access denied; không đọc/ghi dữ liệu nhạy cảm, không tạo mutation/audit. | RETEST REQUIRED | 2026-09-25: Xinvoice change invalidates previous route evidence. Historical 2026-09-13: `POS_RUN_WEBVIEW_E2E=1 POS_E2E_APP_PATH=C:/tmp/pos-e2e-us27-05/... dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --filter FullyQualifiedName~WebViewUserTests.Cashier_has_no_privileged_navigation_and_direct_route_is_denied ...` expanded permission run passed 23/23 for `/einvoices` protected route/direct navigation; cashier link hidden and direct URL redirected to access denied. |
| US19-05 | Restart/offline | Sau khi có dữ liệu hợp lệ, đóng app hoàn toàn, mở lại cùng database/profile; ngắt mạng nếu flow không cần provider; mở lại record/order/export đã ghi. | Dữ liệu local phục hồi; trạng thái pending/unknown không tự chuyển success; retry sau restart không nhân đôi order/ledger/ticket/export. | NOT RUN | ____ |
| US19-06 | Failure/retry/recovery | Double-click submit hoặc retry cùng idempotency key/dữ liệu sau lỗi an toàn; nếu có bản ghi paid/published/posted thì thử sửa cùng version/revision. | Recovery rõ ràng; kết quả đúng một lần; bản ghi bất biến không bị sửa ngầm; không double cash/order/stock/point/invoice/ticket/export. | NOT RUN | ____ |

## Chi tiết thực thi bắt buộc

Dùng phần này để thay thế các bước chung chung trong bảng trên; không đánh `PASS` nếu chưa chạy đủ bước tương ứng.

- **Màn hình/route cần mở:** `/history, invoice settings/provider sandbox`.
- **Dữ liệu synthetic tối thiểu:** đơn paid UAT-19 có tax/customer synthetic. Ghi lại mã record/order/bill/export để đối chiếu lại sau restart.
- **Happy path:** phát hành invoice sandbox, retry khi timeout, correction/cancel/refund nếu có. Sau mỗi thao tác lưu, refresh route hoặc mở lại record để xác nhận dữ liệu persisted.
- **Invalid/boundary:** thử ít nhất 5 lỗi phù hợp màn hình: field bắt buộc trống, mã/tên trùng, giá trị âm hoặc không đúng đơn vị VND nguyên, ngày/giờ đảo ngược, trạng thái/version/revision cũ, record đã bị archive/disable. Kỳ vọng lỗi field-local hoặc alert rõ ràng, không ghi một phần.
- **Disabled/unavailable:** nếu feature có toggle/provider/hardware thì tắt hoặc dùng sandbox timeout; nếu là tính năng local luôn bật, ghi rõ "không áp dụng" và chỉ kiểm route permission. Không được coi mất mạng/provider lỗi là thành công giả.
- **Permission denial:** đăng nhập tài khoản thiếu quyền ghi trong guide, kiểm cả link navigation, direct URL và action submit. Kỳ vọng Access denied/ẩn action và không có mutation/audit giả.
- **Restart/offline:** đóng app hoàn toàn sau khi lưu dữ liệu hợp lệ, mở lại cùng database/profile, ngắt mạng nếu flow không cần provider. Kỳ vọng dữ liệu local phục hồi và trạng thái pending/unknown không tự chuyển success.
- **Failure/retry/recovery:** double-click submit hoặc retry cùng dữ liệu/key sau lỗi an toàn. Kỳ vọng idempotent, không tạo bản ghi/ledger/order/ticket/export trùng.
- **Đối chiếu downstream:** provider id/status stored; pending/unknown không coi là success; invoice payload không lộ secret; correction gắn order gốc. Nếu lệch receipt/report/audit/cash/stock/loyalty/invoice thì đánh `FAIL`, lưu evidence đã redaction và dừng các case phụ thuộc.

## Ảnh hưởng liên quan

Đối chiếu receipt, report, audit, cash, stock, loyalty và invoice. Dự kiến: **sandbox không phải hóa đơn pháp lý; production cần tenant chứng nhận**. Miền không liên quan phải giữ nguyên; nếu lệch baseline thì fail, lưu diagnostic đã redaction và dừng.

## Dọn dẹp

Hoàn tất hoặc hủy record synthetic theo lifecycle; không xóa ledger bất biến. Phục hồi toggle/provider test, xóa preview/export tạm sau khi giữ evidence, xác minh database integrity và đóng ca test. Không restore đè khi còn payment Pending/Unknown.

## Automated test mapping

- Project: `tests/Pos.E2E.Tests`; filter: `FullyQualifiedName~WebViewEInvoiceTests` với `POS_RUN_WEBVIEW_E2E=1`.
- Chạy test affected area trong `tests/Pos.Core.Tests` và `tests/Pos.App.Tests`.
- Lệnh/evidence gần nhất: xem [COVERAGE.md](../../../tests/Pos.E2E.Tests/COVERAGE.md); skipped là **chưa chạy**.
- Manual UAT bổ sung, không thay thế automated tests hoặc external certification.

## Xinvoice candidate — 2026-09-25 (NOT APPROVED FOR LIVE ISSUANCE)

Cài đặt chỉ cho chọn Xinvoice hoặc Sandbox; adapter SePay đã được gỡ khỏi binary, không thể phát hành/tra cứu tự động từ POS nữa. Hồ sơ, hóa đơn và credential SePay lịch sử không bị xóa. Nếu còn yêu cầu SePay Pending/Unknown, đối soát trên cổng SePay **trước khi chuyển cấu hình**; không phát hành lại cùng đơn bằng Xinvoice. Chỉ cấu hình Xinvoice sau khi đăng ký hộ kinh doanh/doanh nghiệp, hoàn tất điều kiện thuế và nhận `app_id`/`app_secret` từ Casso qua kênh bảo mật; không nhập khóa mẫu hoặc khóa thật vào tài liệu. Sao lưu DB và giữ profile Windows (DPAPI) trước nâng cấp; rollback binary cũ không được dùng để phát hành lại đơn đã thử qua Xinvoice.

Adapter mới dùng `POST /oauth/token`, `POST /xinvoice/v1/invoices/issue`, `GET /xinvoice/v1/invoices/{id}` theo tài liệu công khai. Chỉ tự gửi đơn **mới**, 1–500 dòng, thuế/chiết khấu/phí bằng 0 và tổng dòng = tổng thanh toán. Với timeout, crash hoặc response không có ID: trạng thái Unknown, **không tự POST lần nữa**; người quản lý so khớp metadata `posOrderCode`/`posRequestId` trên cổng Xinvoice và liên hệ Casso. `processing` được poll bằng UUID đã lưu; `valid` chỉ được xác nhận khi UUID, metadata mã đơn/yêu cầu, số hóa đơn và tổng tiền khớp. Cấu hình kết nối chỉ xác minh quyền đọc, **không xác nhận mẫu/ký hiệu hoặc quyền phát hành**. PDF/XML, gửi lại email và điều chỉnh/thay thế chưa được kết nối trong POS; thực hiện trên cổng nhà cung cấp theo hướng dẫn thuế. Xinvoice có thể gửi email tự động sau khi cơ quan thuế xác nhận nếu cấu hình email hợp lệ; không coi việc phát hành là bằng chứng đã gửi.

**Các case US19-01/02/03/04/05/06: RETEST REQUIRED (2026-09-25)** vì provider, cấu hình, quyền tác vụ phát hành và đường hồi phục đã đổi. Chạy đầy đủ happy path, dữ liệu không được hỗ trợ, credential lỗi, HTTPS timeout trước/sau POST, UUID sai, số tiền lệch, restart khi Unknown, hai lần click, không quyền, PDF/XML và điều chỉnh trên cổng. Không có tài khoản Xinvoice thật nên phát hành/sửa sai/email thực tế, Xinvoice phát hành sau restart và independent tester **NOT RUN**. Core Xinvoice/receipt/operations/docs 19/19, App contracts 17/17, Windows WebView cài đặt fail-closed và sandbox 2/2 có `POS_RUN_WEBVIEW_E2E=1`; không chứng minh phát hành pháp lý. Các PASS lịch sử dưới đây chỉ là evidence của bản cũ. Dọn dữ liệu synthetic trên profile riêng; không xóa chứng từ hoặc audit đã phát hành.

Ảnh hưởng triển khai: thay desktop binary, không thay SQLite schema; sao lưu trước và không xóa bảo mật SePay lịch sử. Ảnh hưởng đào tạo: báo kế toán xử lý Unknown/điều chỉnh trên cổng, không retry. Support: lưu mã đơn/ID request/UUID, không log token/PII; mở ticket với Casso nếu không đối soát được. Giá dịch vụ/hợp đồng và pháp lý phải xác nhận với Casso; **không mở Mandatory cho khách trước UAT thật**.

## Focused E2E rerun — 2026-09-25

With `POS_RUN_WEBVIEW_E2E=1`, current Debug Windows MAUI WebView Xinvoice selection/sandbox persistence passed **2/2** (`tests/Pos.E2E.Tests/TestResults/other-us19-einvoice-current.trx`), and cashier `/einvoices` navigation/direct-route denial passed **1/1** (`other-us19-denial-current.trx`). This does not issue a production invoice, verify a Casso tenant, or close US19-01…06 manual UAT; all remain `RETEST REQUIRED` after the provider change. The full WebView suite was not run; these filters cover the changed provider surface and permission route.

## Automated evidence — refreshed 2026-09-22

- `TestResults/signoff-preflight-us19-us20-us21-current-20260922.trx`: the current real Windows MAUI WebView selection for `WebViewEInvoiceTests|WebViewDistributionTests|WebViewHardwareSupportTests` passed **6/6**, 0 failed/skipped. The e-invoice case covers explicit non-legal sandbox labeling, issue/reconciliation persistence, partial-refund correction and native process restart.
- A stale e-invoice locator was updated to the current Vietnamese warning/action labels; no product behavior was weakened.
- This is sandbox/automated evidence only; production e-invoice provider issuance/correction/retry still requires provider UAT.

## Bằng chứng thủ công

| Tester độc lập | Ngày/giờ | App/schema/commit | OS/profile | Thiết bị/provider/config | Kết quả | Evidence đã redaction |
|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Người phê duyệt: ____ · Issue/giới hạn: ____ · Chữ ký: ____

## Giới hạn đã biết

Chưa có dry-run độc lập trên máy/profile/database sạch trong thay đổi này. Production provider, signed installer, native DPI và physical hardware cần sign-off riêng trong [GO-LIVE-CHECKLIST.md](../../deployment/GO-LIVE-CHECKLIST.md) và [KNOWN-ISSUES.md](../../release/KNOWN-ISSUES.md). Không suy rộng từ sandbox, preview, loopback hoặc E2E.
