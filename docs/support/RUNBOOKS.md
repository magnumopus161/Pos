# Support runbooks

**Applies to:** current development build · **Owner:** Support · **Schema:** 1 · **Last reviewed:** 2026-09-20

For every incident, record app version, Windows build, device model/firmware/driver, safe status, timestamp and correlation ID. Never request or attach a database, backup, password, token, customer contact, tax detail or private endpoint through an unsecured channel.

## QR customer web — Razor UI review (2026-09-14)

Owner: Support; applies to current development build, schema unchanged. See [operator steps](../user/TABLE-QR-SELF-ORDER.md) and [US-13 evidence](../testing/features/US-13-TABLE-QR-SELF-ORDER.md).

- Missing styles/controls: verify matching app + bundled `wwwroot` assets; reload the guest page only after checking whether its request already arrived. Never resolve CSP errors by adding `unsafe-eval`.
- Lost response after sending: keep the same page/payload and retry; edits are locked until a result is known. Staff checks requests before asking the guest to start again.
- After staff confirms and the request shows **Đã vào bill**, use **Mở bill đang mở**, select the matching `QR-…` code, then **Mở bill bán hàng** to add items or proceed to payment. Do not ask the guest to submit again just because the request left the pending state.
- No impact on backup/schema/financial contracts. Real Safari and physical Wi-Fi still require UAT; desktop automated evidence is not phone certification.

## Custom title bar does not drag or window controls fail

The Windows caption is rendered by the vendored `BlazorHybrid.TitleBarKit`; this changes no database schema, environment variable, backup format, licence, payment or rollback contract. Confirm the app version and Windows build, then test drag on the icon/title region, double-click maximize/restore, each caption button, right-click system menu and resize border. Repeat at the customer's DPI/scale and high-contrast setting. If close is unavailable, use the Windows taskbar/system menu once; do not terminate the process during an active payment or database write. Restart once and retest. If native chrome is still unresponsive or duplicated, stop operational use, capture a redacted diagnostic plus screenshot, and escalate with Windows scale and monitor layout. Deployment must initialize/update git submodules before building; never copy a different library revision into `vendor` manually.

## Collect diagnostics

1. Sign in with `Support.Diagnostics` permission and open **Hỗ trợ**.
2. Reproduce only with a `TEST-*` job; do not create a customer order to probe hardware.
3. Copy the short correlation ID shown by the test.
4. Export the redacted diagnostic bundle and attach it through the approved support channel.
5. Do not attach `pos.db3`, backup files or raw customer exports unless the data owner explicitly authorizes the transfer.

The bundle contains app/runtime/OS version, database schema and integrity status, redacted device configuration and rotated support events. It excludes the database, credentials, provider tokens and full customer data.

## Receipt or label does not print

Confirm the paid order exists, then check paper/media, power, cable/network and the saved profile. For TCP, run the network endpoint test before another print. Run one marked test; a failed diagnostic may retry at most once. If status is **Unknown**, inspect physical output or the device queue before retrying to prevent duplicates. Stop after two uncertain attempts, export a redacted bundle and escalate. Never replay payment to repair printing; use the persisted print/reprint flow. Confirm recovery with one test and one supervised reprint.

## Cash drawer does not open

Confirm an authorized user and open shift, then verify adapter/wiring and printer power. Run the drawer test once. Never force the drawer or create/replay a cash payment to test it. An unconfigured adapter must return a safe failure; it is not a successful hardware test. If status remains uncertain after one controlled retry, escalate and record the exact model/configuration.

## Mobile waiter không mở được hoặc vẫn truy cập sau khi tắt

Mở route quản trị riêng **Thiết bị phục vụ LAN** (`/waiter-devices`). US28 sẵn sàng tự động và độc lập với công tắc QR tự gọi món; không còn card cấu hình LAN trùng lặp trong Settings. Kiểm tra port, private-LAN firewall, địa chỉ HTTP hiển thị và hai quyền `WaiterAccess` + `SalesAccess`, rồi đóng hoàn toàn/mở lại app nếu host không chạy. Thiết bị đã ghép không tự hết hạn; khi không còn dùng phải bấm **Thu hồi**. Nếu thiết bị đã thu hồi mà vẫn gọi API được, lưu diagnostic đã redaction và dừng dùng waiter. Không yêu cầu token/mật khẩu của nhân viên trong ticket. `POS_WAITER_ENABLED` chỉ là override triển khai có kiểm soát.

## Network endpoint unavailable

Enter only `host:port`, `tcp://`, `http://` or `https://` endpoints without user info, token or password. The test opens TCP only and sends no sale/customer payload. Test once, check DNS/routing/firewall/VLAN and device power locally, then retry once. Reachability does not prove printer output or provider success. Stop if firewall/routing changes need authorization and escalate with the correlation ID.

## QR tự gọi món không truy cập hoặc không vào bếp

Xác nhận điện thoại và POS ở cùng private/trusted LAN, `POS_SELF_ORDER_ENABLED=1`, URL/IP/port đúng và Windows Firewall chỉ cho phép private network. Mở `/health` từ một thiết bị thử; không forward port ra Internet. Nếu IP POS đã đổi, cập nhật `POS_SELF_ORDER_PUBLIC_URL`, khởi động lại và rotate/in lại QR. Request mới phải tự xuất hiện trên `/self-orders` ngay sau khi khách gửi thành công; nếu không, bấm **Làm mới danh sách** một lần để phục hồi rồi thu thập diagnostic đã redaction và kiểm tra app/LAN host. Với request đang chờ, nhân viên xác nhận hoặc từ chối có lý do; với auto-routing, kiểm tra quầy mặc định và hàng đợi bar/bếp. Không sửa bảng SQLite, không dùng lại token đã thu hồi, và không yêu cầu khách gửi lại liên tục. Thu hồi QR ngay nếu ảnh QR bị chia sẻ sai bàn.
## Customer cannot buy a Pos licence

The licence website (`src/Pos.Portal.Web`) has no accounts, so there is no registration to fail. Open `/portal`: if it shows **Chưa bật được bước thanh toán**, the host is missing the signing key or the payment credentials — check the startup log for `Licence purchase is not fully configured`, fix the environment values and restart. Information pages are unaffected, and the customer keeps selling in the local app meanwhile.

Never ask the customer for passwords, OTP codes, card numbers, bank passwords or identity provider tokens. To sell by hand, set `POS_PAYMENT_PROVIDER=manual` with `POS_PORTAL_BANK_TRANSFER_INFO`, or take the transfer yourself and confirm it in `/admin`.

## Customer paid but has no licence

1. Ask for the order reference (`POS-XXXXXX`) and the payment time only. Do not ask for bank credentials or screenshots containing unrelated personal data.
2. Open `/admin` and find the order.
   - **Chờ thanh toán** with the money confirmed in the provider/bank report: press **Xác nhận đã nhận tiền**. The licence is issued immediately and the customer downloads it from `/don-hang` with the order reference and their phone number.
   - **Sai số tiền**: the provider reported a different amount than the published price. Reconcile against the provider report, then refund or collect the difference. Never edit the amount on the order.
   - **Sai số tiền** or **Chờ thanh toán** with no money: do not issue anything; ask the customer to complete the payment.
   - Money not visible in any report: treat it as a payment incident and escalate to Deployment with the order reference, provider reference and timestamp.
3. If the customer lost the download link, use the **Tải license** button on the order row and send it through the approved support channel. The link carries the order token, so send it only to the buyer.
4. If the licence will not import, compare **Hỗ trợ** in the app with `/pricing` and `PortalPlanCatalog`. `PortalPricingTests` keeps both price lists equal, so a mismatch means the file is wrong, not the published price.
5. If the app reports **Chưa xác định** for the package, the licence carries an unknown package code: re-issue from the order after confirming the catalogue still matches.

## Payment webhook is not arriving

This section applies **only to the licence portal** (`src/Pos.Portal.Web`). Desktop US25 has no inbound webhook endpoint; it verifies payment-link status by outbound signed HTTPS requests to PayOS. Do not configure the portal callback URL as a desktop POS relay. The new supervised US25 live E2E is opt-in; its default skipped status is not certification. Failed/timed-out tests require human verification and cancellation of any pending PayOS link in the approved test merchant account.

Confirm the provider's webhook URL is exactly the one printed on `/admin` (`https://<host>/api/payments/payos/webhook`) and that it is reachable over HTTPS from the provider. Check the host log:

- `Rejected payment notification` — the notification failed signature verification: `POS_PAYOS_CHECKSUM_KEY` does not match the merchant dashboard value.
- Nothing logged at all — the request never reached the host: check DNS, TLS certificate, reverse-proxy rules and firewall.
- `Payment notification for unknown order code` — the payment belongs to another environment (for example a sandbox pointing at production), or the orders database was restored from an older copy.

Never mark an order paid without evidence from the provider or bank. After fixing the configuration, ask the provider to re-send the notification, or confirm the order manually in `/admin`.

## Licence signing key is missing or mismatched

If the startup log reports `POS_LICENSE_PRIVATE_KEY_PEM does not match POS_LICENSE_PUBLIC_KEY_PEM`, the key was replaced without updating the app's verifier: licences issued now would not import. Restore the correct key pair, or deploy the new public key (`/admin` shows it) to every installation before issuing again. If the private key is lost, the previously issued licences keep working — the desktop verifies signatures offline — but new licences require a new key pair and an app-side verifier update. Follow the key custody steps in [LICENSE-PORTAL-HOSTING.md](../deployment/LICENSE-PORTAL-HOSTING.md) and never paste key material into a ticket.

## PayOS desktop credential missing or rejected

Do not add or change Windows environment variables for the desktop POS. Confirm the operator is signed in with the built-in **Quản trị viên hệ thống** account, open **Cài đặt → Thanh toán**, and check the protected-credential badge. Re-enter both provider keys together and confirm with the current administrator password; values are cleared after every attempt and are never redisplayed. A wrong password or non-administrator attempt must create no setting, credential or audit mutation. If DPAPI decryption fails after a Windows-account/profile move, delete/re-enter both credentials under the Windows account that runs POS, then perform an approved low-value test. Credential files are intentionally absent from POS backups; restoring a database never restores the keys. Never copy encrypted credential files between Windows users, edit fixed references in SQLite, or include secret values in diagnostics/tickets.

## PayOS QR unavailable after an update

Manual QR and local VietQR are not fallback methods in the desktop POS. Confirm **Cài đặt → Thanh toán** shows PayOS configured and QR enabled. If an older non-PayOS configuration was present, the update intentionally disables QR and cash+QR; the built-in administrator must save both PayOS keys and complete the approved low-value validation. Cash and independent-EDC card remain available according to shop policy. Never restore an old build or mark QR paid to bypass PayOS verification. Resolve any existing Pending/Unknown reference before creating another payment.

## Payment or invoice Pending/Unknown

Do not charge or issue again. Keep or reopen the original checkout: PayOS status checking resumes automatically for the same safe reference, and **Kiểm tra lại** is available only as a manual recovery action. If it remains pending/unknown, search the provider using that reference. An authorized user should run **Đối soát thanh toán** for the business date and classify missing, amount-mismatch, duplicate or unexpected evidence before any correction. A reasoned resolution is an audit note only and must not be treated as payment confirmation. Escalate if state remains unknown; include only the masked reference, order code and reconciliation run ID, never credentials, account numbers or raw callback payloads.

## Bàn/khu vực báo trùng tên

Tên khu vực được so sánh sau khi bỏ khoảng trắng thừa và không phân biệt hoa/thường; tên bàn áp dụng cùng quy tắc trong phạm vi một khu vực. Xác nhận bản ghi đang dùng và cả bản ghi đã lưu trữ trước khi đổi tên. Database cũ có thể đã chứa tên trùng từ phiên bản trước; hãy backup, đổi tên qua màn **Bàn**, rồi thử lại. Không xóa hoặc sửa SQLite trực tiếp. Thay đổi kiểm tra này không đổi schema, cấu hình hay quy trình backup/rollback.

## Menu báo trùng tên hoặc tùy chọn không đúng

Tên danh mục, món, nhóm tùy chọn và combo được giữ duy nhất trên cả mục đang dùng và mục **Đã lưu trữ**. Tìm mục cùng tên trong danh sách đã lưu trữ; khôi phục hoặc, khi đã có phê duyệt và backup phù hợp, xóa vĩnh viễn rồi thử lại một lần. Không sửa trực tiếp SQLite và không đổi tên bằng khoảng trắng/chữ hoa để lách kiểm tra. Nếu áp tùy chọn hàng loạt thất bại, giữ dialog, kiểm tra còn chọn ít nhất một nhóm và một món, sau đó retry một lần; kiểm tra badge trên từng món để tránh gỡ nhầm. Lưu trữ nhóm sẽ gỡ assignment hiện tại nhưng không sửa snapshot đơn đã thanh toán. Nếu UI và dữ liệu lệch nhau sau restart, dừng chỉnh menu, ghi app/schema/version và xuất diagnostic đã redaction trước khi escalation.

## Recipe sale blocked or gross margin reports missing cost

Do not bypass a blocked sale by editing SQLite or deleting stock movements. Check every product/variant or combo-component recipe for an inactive ingredient, insufficient quantity and a consistent canonical unit. This release does not convert `kg↔g` or `l↔ml`; correct the recipe/import through the UI, then retry the original order once. A failed preflight should create no sale movement; if any partial movement exists, stop sales and escalate with the order code and redacted diagnostics.

A zero unit cost is reliable only when the ingredient has a valid receipt movement (including an approved zero-cost/free-goods receipt). Stock created by count/adjustment without receipt cost remains **missing cost**. Preserve the original movement and obtain the approved purchase cost rather than inserting a fake receipt. Refund/void must add immutable reversal movements linked to the original order; retrying the same correction must not add another reversal.

## Reset a UAT app to first-run setup

Use only on an approved test profile. First create or confirm a verified backup, then run `./scripts/reset-pos-local-profile.ps1` from the release/support checkout. It stops the app and archives the complete local profile instead of deleting it, while preserving signed licence/trial state in the new profile. Relaunch and verify `/setup`. If reset was accidental, stop the app, move the new profile aside, and restore the timestamped directory from `%LOCALAPPDATA%\BeansAndBills\ResetArchives` unchanged. Treat that archive as restricted shop data. Never use reset to repair uncertain production data, bypass licensing, or replace backup/restore rehearsal.

## Crash, power loss, database/migration/restore or disk failure

Stop new sales if state is uncertain. Preserve the data directory, confirm free disk, and follow the backup/restore guide. Do not delete SQLite journals, downgrade the schema blindly or replace the live database with an unvalidated copy. A rejected/corrupt restore must leave the live database unchanged and no pending restore artifact; restart once and verify that state before retrying with a checksum-verified package. Escalate with app/schema version and redacted diagnostics. After recovery, verify login, shift, latest paid order, reports, user assets and a new backup.

## Store-setup wizard, data-onboarding import or rollback failure

The eight-step `/store-setup` wizard is guidance, not a sales lock. If a step or linked module is unavailable, use **Vào bán hàng**, preserve the local profile and return later through **Nhập dữ liệu → Hướng dẫn thiết lập**; progress should resume after restart. If it repeatedly resets, capture a redacted diagnostic bundle and escalate—do not edit the `onboarding_progress` SQLite table.

Stop importing if preview/commit counts differ or any row reports an error. Keep the source CSV and redacted validation output; do not edit SQLite. Confirm CSV template version 1 and explicit duplicate policy (`Reject`, `Skip`, or `Update`); XLSX is not accepted in this release. A failed commit must create no partial batch/entities. Roll back the newest dependent batch first; if rollback is dependency-blocked, preserve all batches and escalate rather than forcing deletion. After retry/restart, verify wizard progress, batch history and affected catalogue/inventory records, then restore the feature-toggle baseline.

## Manager approval fails or an override audit is disputed

Do not ask for or record the manager password in screenshots, tickets or logs. Confirm the manager account is active, its role is active, and it has the exact `Pricing.Override` or `Inventory.Override` permission; the UI intentionally returns one generic error for wrong credentials and missing permission. Retry by reopening the dialog and entering a reason plus current credentials. Approval is one-time and quantity/context-bound: a stock-approved line cannot be increased without another approval. For disputes, preserve the order code and inspect the immutable PriceOverride/InventoryOverride audit for requester, approver, reason and before/after price or approved quantity. Do not edit the order, movement or SQLite rows manually.

## Offline branch report rejected or totals look duplicated

2026-09-23: malformed, empty and >8 MB files now appear by their original names in the error alert while other valid files continue to aggregate; a nonexistent file cannot be selected in the browser picker and is rejected at the service/import boundary. If a period crosses a month, select the date in the Calendar and verify the date shown on the trigger **before** export; do not edit a report file to correct dates. The earlier combined import → restore/native restart exits `-1073741189` were traced to an external SQLite handle held by the E2E test process; Windows could not replace the live database. The test now configures identity via the app UI and the combined scenario passes (`br09-complete-e2e-final.trx` 6/6). For a real restore, close all external SQLite readers/processes first, preserve source files and verified backup, then follow the approved restore procedure. Independent two-branch clean-profile dry-run is still required before release; do not rehearse on production data. No config, schema, secret-store, installer, restart requirement, or data-path impact from the change itself; preexisting release rehearsal requirements still apply.

Keep all original `.posreport` files unchanged. Confirm every file belongs to the same organization and that each branch period is disjoint; a second export for the same branch and exact period is treated as a duplicate, while partially overlapping periods are rejected. Each aggregation is stateless, so select the complete intended pack again after restart rather than assuming prior imports were remembered. A checksum error means the content changed after export; re-export at the branch and transfer through the approved internal channel. SHA-256 is tamper-evidence, not sender authentication. Never recalculate the hash by hand or edit totals. Preserve rejected filenames, app/schema/commit and redacted screenshots for escalation.

## End-of-shift discrepancy

Do not rewrite paid orders or ledger entries. Recount cash, inspect authorized immutable movements and record the approved correction/reason. Escalate unresolved differences to the manager and confirm the close-shift report afterward.

## Disk full or backup failed

**Impact:** update/backup/migration may be blocked; continuing can risk recoverability. Nếu màn hình kết ca báo **ca đã kết thành công nhưng backup sau kết ca thất bại**, không kết ca lại: kiểm tra report ca trước, sau đó xử lý điểm đến và chạy backup thủ công. Stop new sales if database writes are failing. Check free space and approved backup destination permissions without deleting `%LOCALAPPDATA%\BeansAndBills\POS`, SQLite sidecars, pending restore, or the newest verified backup. Với OneDrive/Google Drive, phân biệt rõ **POS đã tạo file local** với **provider đã upload**: kiểm tra cloud client đã đăng nhập, không bị pause/quota/network error, chờ sync hoàn tất rồi xác nhận file trên website provider; không yêu cầu OAuth/token của khách hàng. Remove only separately identified disposable exports/previews under owner policy, then retry backup once and verify checksum/integrity. If free space cannot meet migration preflight or backup still fails, stop and escalate with app/schema, free-space figure, error and redacted diagnostic. Confirm recovery with a new verified backup before update or destructive work.

## Diagnostic/log storage

Two bounded log sets exist: hardware probe logs rotate at 256 KiB, retain five files and expire after 14 days; broader support diagnostic logs rotate at 2 MiB and retain seven rotated files. Both are redacted before write/export. If either support directory grows unexpectedly, preserve one bundle, stop the app, archive securely and investigate before deletion.

## Escalation minimum

Include location, app version, Windows build, exact device model/firmware/driver, connection, timestamp, correlation ID, expected/actual result and redacted bundle. Never paste passwords, API keys, full phone numbers, customer email or raw database content into a ticket.

**Impact review:** US-30 adds documentation validation only; it does not change incident severity, runtime recovery, retention or support authorization. External support contacts remain deployment-specific and must be recorded in signed go-live evidence.
