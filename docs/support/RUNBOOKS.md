# Support runbooks

**Applies to:** current development build · **Owner:** Support · **Schema:** 1 · **Last reviewed:** 2026-09-11

For every incident, record app version, Windows build, device model/firmware/driver, safe status, timestamp and correlation ID. Never request or attach a database, backup, password, token, customer contact, tax detail or private endpoint through an unsecured channel.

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

## Network endpoint unavailable

Enter only `host:port`, `tcp://`, `http://` or `https://` endpoints without user info, token or password. The test opens TCP only and sends no sale/customer payload. Test once, check DNS/routing/firewall/VLAN and device power locally, then retry once. Reachability does not prove printer output or provider success. Stop if firewall/routing changes need authorization and escalate with the correlation ID.

## QR tự gọi món không truy cập hoặc không vào bếp

Xác nhận điện thoại và POS ở cùng private/trusted LAN, `POS_SELF_ORDER_ENABLED=1`, URL/IP/port đúng và Windows Firewall chỉ cho phép private network. Mở `/health` từ một thiết bị thử; không forward port ra Internet. Nếu IP POS đã đổi, cập nhật `POS_SELF_ORDER_PUBLIC_URL`, khởi động lại và rotate/in lại QR. Với request đang chờ, nhân viên xác nhận hoặc từ chối có lý do; với auto-routing, kiểm tra quầy mặc định và hàng đợi bar/bếp. Không sửa bảng SQLite, không dùng lại token đã thu hồi, và không yêu cầu khách gửi lại liên tục. Thu hồi QR ngay nếu ảnh QR bị chia sẻ sai bàn.
## Cloud sync pending, retrying or stale

Confirm the local paid order/report first; cloud status never determines whether a sale succeeded. In **Cài đặt → Dashboard từ xa & cloud sync**, record only the safe state, pending count and timestamps—never the endpoint or secret. If disabled intentionally, take no action. If retrying, verify the cloud `/health`, DNS/TLS/firewall and that the referenced environment variable exists on the POS and matches the cloud secret; restart only after an approved environment change. Use **Đồng bộ ngay** once after recovery. A restart must retain pending events, and a successful run must reduce the queue without doubling dashboard revenue. If the dashboard is over 15 minutes stale after one controlled retry, preserve POS/cloud logs without credentials, stop changing configuration and escalate to Deployment. Local sales continue unless a separate POS incident exists.

## Commercial account registration cannot complete

Ask for the on-screen correlation ID and approximate time only. Do not ask for passwords, provider one-time codes, authorization callback URLs, access/refresh/ID tokens, client secrets, full email addresses or provider screenshots unless they are redacted. If the message says email verification is required, guide the customer to verify email at the identity provider and retry. If the provider is unavailable or the callback failed, retry once after checking Commercial Web health, PostgreSQL connectivity and OIDC provider status. Stop after one retry, preserve server logs with secret redaction, and escalate to Deployment/Security with the correlation ID. No desktop POS sale, payment, license, hardware or local SQLite recovery action is required for this incident.

## Payment or invoice Pending/Unknown

Do not charge or issue again. Search the provider/device using the existing safe reference, then use the product status/recovery flow. For SePay, an authorized user should run **Đối soát thanh toán** for the business date and classify missing, amount-mismatch, duplicate or unexpected evidence before any correction. A reasoned resolution is an audit note only and must not be treated as payment confirmation. Escalate if state remains unknown; include only the masked reference, order code and reconciliation run ID, never credentials, account numbers or raw callback payloads.

## Menu báo trùng tên hoặc tùy chọn không đúng

Tên danh mục, món, nhóm tùy chọn và combo được giữ duy nhất trên cả mục đang dùng và mục **Đã lưu trữ**. Tìm mục cùng tên trong danh sách đã lưu trữ; khôi phục hoặc, khi đã có phê duyệt và backup phù hợp, xóa vĩnh viễn rồi thử lại một lần. Không sửa trực tiếp SQLite và không đổi tên bằng khoảng trắng/chữ hoa để lách kiểm tra. Nếu áp tùy chọn hàng loạt thất bại, giữ dialog, kiểm tra còn chọn ít nhất một nhóm và một món, sau đó retry một lần; kiểm tra badge trên từng món để tránh gỡ nhầm. Lưu trữ nhóm sẽ gỡ assignment hiện tại nhưng không sửa snapshot đơn đã thanh toán. Nếu UI và dữ liệu lệch nhau sau restart, dừng chỉnh menu, ghi app/schema/version và xuất diagnostic đã redaction trước khi escalation.

## Crash, power loss, database/migration/restore or disk failure

Stop new sales if state is uncertain. Preserve the data directory, confirm free disk, and follow the backup/restore guide. Do not delete SQLite journals, downgrade the schema blindly or replace the live database with an unvalidated copy. Escalate with app/schema version and redacted diagnostics. After recovery, verify login, shift, latest paid order, reports and backup.

## End-of-shift discrepancy

Do not rewrite paid orders or ledger entries. Recount cash, inspect authorized immutable movements and record the approved correction/reason. Escalate unresolved differences to the manager and confirm the close-shift report afterward.

## Disk full or backup failed

**Impact:** update/backup/migration may be blocked; continuing can risk recoverability. Nếu màn hình kết ca báo **ca đã kết thành công nhưng backup sau kết ca thất bại**, không kết ca lại: kiểm tra report ca trước, sau đó xử lý điểm đến và chạy backup thủ công. Stop new sales if database writes are failing. Check free space and approved backup destination permissions without deleting `%LOCALAPPDATA%\BeansAndBills\POS`, SQLite sidecars, pending restore, or the newest verified backup. Remove only separately identified disposable exports/previews under owner policy, then retry backup once and verify checksum/integrity. If free space cannot meet migration preflight or backup still fails, stop and escalate with app/schema, free-space figure, error and redacted diagnostic. Confirm recovery with a new verified backup before update or destructive work.

## Diagnostic/log storage

Two bounded log sets exist: hardware probe logs rotate at 256 KiB, retain five files and expire after 14 days; broader support diagnostic logs rotate at 2 MiB and retain seven rotated files. Both are redacted before write/export. If either support directory grows unexpectedly, preserve one bundle, stop the app, archive securely and investigate before deletion.

## Escalation minimum

Include location, app version, Windows build, exact device model/firmware/driver, connection, timestamp, correlation ID, expected/actual result and redacted bundle. Never paste passwords, API keys, full phone numbers, customer email or raw database content into a ticket.

**Impact review:** US-30 adds documentation validation only; it does not change incident severity, runtime recovery, retention or support authorization. External support contacts remain deployment-specific and must be recorded in signed go-live evidence.
