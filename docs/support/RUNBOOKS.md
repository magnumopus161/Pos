# Support runbooks

**Applies to:** current development build (`src/Pos.Uno`, Windows/Android) plus the licence portal (`src/Pos.Portal.Web`) ·
**Schema:** 1 · **Owner:** Support + Product QA · **Last verified:** 2026-12-12

Triage order: confirm the app version and schema → confirm whether money moved → preserve the profile and any pending intent →
only then act. Never delete a profile, edit SQLite, clear SecureStorage or re-charge to make a symptom disappear.

> The dated development checkpoints that used to fill this file (WebView shell, Unpoly/Shadcn, titlebar kit, LAN prototype
> probes, subscription-pilot candidates) are retired with that stack. Their current state lives in `MEMORY.md`; only
> customer-facing procedures remain here.

## Collect diagnostics

1. Sign in with the support/diagnostics permission and open **Hỗ trợ**.
2. Reproduce only with a `TEST-*` job; never create a customer order to probe hardware.
3. Copy the short correlation ID from the test.
4. Export the redacted diagnostic bundle and attach it through the approved support channel.
5. Do not attach `pos.db3`, a backup file or raw exports unless the data owner explicitly authorises the transfer.

The bundle holds app/runtime/OS versions, schema and integrity status, redacted device configuration and rotated support
events. It excludes the database, credentials, provider tokens and customer data.

If Android crashes before the login screen, relaunch once and copy `startup-crash.log` from the app data profile
(`.../Android/data/com.orkoi.pos/files/.local/share/POS/startup-crash.log`). This startup log is local-only and should be
attached with the bundle/correlation ID.

If logcat reports `IllegalStateException: You need to use a Theme.AppCompat theme` from
`AppCompatDelegateImpl.createSubDecor`, verify the installed package/version and its merged manifest. The launcher
application must use `@style/AppTheme` backed by `Theme.AppCompat.Light.NoActionBar`; a source activity deriving from
Uno `ApplicationActivity` can still require this native Android theme. Also verify the merged manifest names an
application deriving from `Uno.UI.Runtime.Android.NativeApplication` whose `CreateHost()` builds `App` with
`.UseAndroid()`. A resumed activity alone is insufficient: confirm the setup/login screen appears and the splash screen
does not remain stuck. Do not treat an older package's crash as evidence about a newly built package.

## Receipt or label does not print

Confirm the paid order exists, then check paper, power, cable/network and the saved profile. For TCP, run the endpoint test
before another print. Run one marked test; a failed diagnostic may retry once. If the status is **Unknown**, inspect physical
output or the printer queue before retrying so nothing prints twice. Stop after two uncertain attempts, export a bundle and
escalate. Never replay a payment to fix printing — use the persisted print/reprint flow, then confirm with one test and one
supervised reprint.

Known hardware case (2026-12-12): a POS-80C clone reports success from both the Windows spooler and a direct USB write while
the paper stays blank, i.e. the fault is downstream of the app. Ask for a printer self-test (hold FEED while powering on) to
separate a paper/device fault from the host path before touching any configuration.

## Cash drawer does not open

Confirm an authorised user and an open shift, then check the adapter, cabling and printer power. Run the drawer test once. The
pulse travels inside the receipt job, so a printer outage also blocks an auto-open drawer. Never force the drawer or create and
replay a cash payment to test it. An unconfigured adapter must fail safely; that is not a successful hardware test.

## Mobile waiter does not open, or still works after being turned off

Open **Thiết bị phục vụ LAN** (`/waiter-devices`). Waiter support is ready automatically and is independent of guest QR
self-order; there is no duplicate LAN card in Cài đặt. Check the port, the private-LAN firewall, the displayed HTTP address and
both `WaiterAccess` + `SalesAccess` permissions, then fully close and reopen the app if the host is not running. A paired device
does not expire on its own — press **Thu hồi** when it is no longer used. If a revoked device still calls the API, keep a
redacted diagnostic and stop using waiter. Never ask for the employee's token or password. `POS_WAITER_ENABLED` is a controlled
deployment override only.

## Network endpoint unavailable

Enter only `host:port`, `tcp://`, `http://` or `https://` endpoints with no user info, token or password. The test opens TCP
only and sends no sale or customer payload. Test once, check DNS/routing/firewall/VLAN and device power locally, then retry
once. Reachability does not prove printer output or provider success. Stop if a firewall/routing change needs authorisation and
escalate with the correlation ID.

## QR self-order is unreachable or never reaches the kitchen

Confirm the phone and the POS are on the same private/trusted LAN, that `POS_SELF_ORDER_ENABLED=1`, that the URL/IP/port are
right and that Windows Firewall allows private networks only. Open `/health` from a test device; never forward the port to the
internet. If the POS IP changed, update `POS_SELF_ORDER_PUBLIC_URL`, restart and rotate/reprint the QR. New requests must appear
on `/self-orders` immediately after the guest's success screen; if not, press **Làm mới danh sách** once, then collect a
redacted diagnostic and check the app/LAN host. For queued requests, staff confirm or refuse with a reason; with auto-routing,
check the default counter and the bar/kitchen queue. Do not edit SQLite tables, reuse a revoked token, or ask the guest to
resubmit repeatedly. Revoke the QR at once if the image was shared to the wrong table.

## LAN bill, discount or stock state is unavailable

1. Preserve the Client profile, the original bill/revision, the Server endpoint/pin and any unresolved command. Do **not**
   create a replacement bill, collect again, change endpoint/pin, clear SecureStorage or edit SQLite.
2. Reconnect to the original Server and inspect its authoritative bill, the current price/service-charge/promotion/coupon
   rules, the masked customer snapshot, the payment session/order/receipt and any coupon/loyalty reservation. A timeout, a
   disabled button or a paid-looking session is not proof of a committed order.
3. The Server recalculates price rules and automatic promotions only when Promotions is entitled; without it a new draft omits
   automatic promotions and explicit coupon IDs are denied. New loyalty redemption needs Loyalty; customer IDs need
   `CustomersLookup`/`CustomersManage` plus the customer profile module. A loyalty hold cannot be released while an open bill
   still contains its adjustment; a payment in flight or unknown blocks release. Manager recovery needs `PromotionsManage`, an
   open shift and a reason.
4. If a price or discount rule changed, preparation/settlement must refuse before any new order or movement. Reconcile the
   exact receipt first, and release only an empty payment session through the supported Server workflow.
5. With inventory enabled, preparation checks recipes/stock without deducting and settlement records movements atomically with
   the order. A shortage or inactive recipe must refuse before payment. Client-supplied overrides, combos and kitchen-sent line
   changes stay unsupported and must fail closed; never adjust stock or discounts by hand.
6. After a supported retry verify one paid order, one payment receipt, the right discount and inventory/audit rows, and the
   downstream history/report/table state. Confirm the coupon/loyalty reservation was consumed once and no Client database was
   created.
7. Escalate with app version, role, bill/order/command IDs, actor/shift and redacted correlation evidence. Never send a
   database, customer PII, a bearer token, payment credentials or a private endpoint over an unsecured channel.

Unsupported on a LAN Client today: receipt printing from the Server, realtime change events, and an exact-intent receipt for
shared service calls. A Client page must offer **In lại** and honest wording instead of claiming a print happened, and a lost
response needs a reload plus reconciliation.

## Client payment or draft shows "unknown result"

Keep the profile and the persisted intent. Use **Kiểm tra kết quả thanh toán** (payment) or the bill retry action so the Server
performs the exact receipt lookup against the original command ID, table and revision. `Applied/Replayed` clears the pending
intent; a missing receipt, `401` (session/rights revoked), `403` (closed shift, licence or module denial) or an unreachable
Server stays unresolved. A mismatched or missing receipt is *unknown*, never permission to charge again. If the stored intent is
malformed, version-mismatched or belongs to another endpoint/pin, the LAN sales page is intentionally blocked: no create, lock,
tender change, payment, clear or storage removal. Escalate for identity-bound reconciliation.

## Payment or invoice Pending/Unknown (desktop)

Do not charge or issue again. Keep or reopen the original checkout: PayOS status checking resumes for the same safe reference,
and **Kiểm tra lại** is the manual recovery action. If it stays pending/unknown, search the provider by that reference. An
authorised user runs **Đối soát thanh toán** for the business date and classifies the evidence (missing, amount mismatch,
duplicate, unexpected) before any correction; a reasoned resolution is an audit note only and never confirms a payment.
Escalate with the masked reference, order code and reconciliation run ID — never credentials, account numbers or raw payloads.

## QR payment received but the POS shows no order

A full-amount QR payment verified by PayOS **auto-saves the paid order**; cash, card and split still need manual confirmation.
Before instructing a retry, compare the masked reference, amount, provider/bank status and the order history/reconciliation. If
the order exists, do not charge or create a new QR — reprint from the order instead. If the provider shows PAID with no order,
keep the profile and session and retry only that paid session through the recovery action; otherwise escalate for a transaction
fix. Never mark an order paid by hand. Manual QR and local VietQR are not fallbacks in this build.

## `Không thể xác minh với PayOS` / `Phản hồi tra cứu PayOS không đúng định dạng` / `Chữ ký PayOS không hợp lệ.`

These messages do not by themselves prove wrong keys; older builds used one generic text for network failure, HTTP errors,
non-`00` replies, malformed JSON and unexpected shapes. Reuse the **same** pending reference and press **Kiểm tra lại**; never
create another link or ask for another transfer. Record only app version, local time, masked reference and the new message:
`401/403` points at channel credentials or authorization, `404` at the wrong link/channel, `5xx`/network at connectivity, and a
provider code at an API rejection. Compare the exact amount and reference with the merchant dashboard and the bank statement.
For an invalid-signature report, verify in the dashboard that Client ID, API Key and Checksum Key belong to the same channel;
never disable signature checks. If credentials were pasted into a chat, ticket or log, treat them as compromised and rotate.

## PayOS credential missing or rejected

Do not add or change Windows environment variables for the desktop POS. Confirm the operator signed in with the built-in
**Quản trị viên hệ thống** account, open **Cài đặt → Thanh toán** and check the protected-credential badge. Re-enter both
provider keys together and confirm with the current administrator password; values are cleared after each attempt and never
redisplayed. A wrong password or a non-administrator attempt must change no setting, credential or audit row. If DPAPI
decryption fails after a Windows account/profile move, re-enter both credentials under the account that runs POS and run an
approved low-value test. Credential files are deliberately excluded from backups; restoring a database never restores keys.

## E-invoice: issue, unknown, or wrong credentials

Credentials are entered at **Cài đặt → Máy in & HĐĐT → Cấu hình credential** and encrypted with Windows DPAPI for the running
user; the database keeps only a non-secret reference. Any credential change invalidates the previous **Kiểm tra HĐĐT** result.
For `Provider đang xử lý` / `Chưa rõ` / `Lỗi`, re-check the existing tracking reference — never create a second invoice. Cancel
through **Điều chỉnh** or **Thay thế**, never by deleting a draft. An issued invoice needs the provider adjustment path; a
bank/EDC refund belongs in the provider portal and is reconciled manually.

## Table or area reports a duplicate name

Area names are compared after trimming and case folding, and table names follow the same rule inside one area. Check both the
active and the archived record before renaming. An older database may already contain duplicates; back up, rename through the
**Bàn** screen and retry. Never delete or edit SQLite directly. This check changes no schema, configuration or backup/rollback
procedure.

## Menu reports a duplicate name or options look wrong

Category, product, option-group and combo names stay unique across active **and archived** items. Look for the same name in the
archive, then restore it or — with approval and a backup — delete it permanently and retry once. Never bypass the check with
whitespace or casing, and never edit SQLite. If a bulk option assignment fails, keep the dialog, confirm at least one group and
one product are selected, then retry once; check each product's badge before removing. Archiving a group removes current
assignments but never rewrites a paid order's snapshot. If the UI and data disagree after a restart, stop editing the menu,
record the version and export a redacted diagnostic.

## Recipe sale blocked, or gross margin shows no cost

Never bypass a blocked sale by editing SQLite or deleting stock movements. Check every product/variant and combo-component
recipe for an inactive ingredient, insufficient quantity and a consistent canonical unit — this build does not convert
`kg↔g` or `l↔ml`. Correct the recipe/import through the UI and retry the original order once. A failed preflight creates no sale
movement; if a partial movement exists, stop selling and escalate with the order code.

A zero unit cost is trustworthy only with a valid receipt movement (including an approved zero-cost/free-goods receipt). Stock
created by count or adjustment without receipt cost stays **missing cost**; obtain the approved purchase cost instead of
inserting a fake receipt. Refund/void adds immutable reversal movements linked to the original order, and retrying the same
correction must not add a second reversal.

## Manager approval fails or an override audit is disputed

Never ask for or record a manager password in screenshots, tickets or logs. Confirm the manager account and role are active and
hold the exact `Pricing.Override` or `Inventory.Override` permission; the UI deliberately returns one generic error for both
wrong credentials and missing permission. Retry by reopening the dialog and entering a reason plus current credentials.
Approval is one-time and quantity/context bound: an approved line cannot be increased without a new approval. For a dispute,
keep the order code and read the immutable override audit (requester, approver, reason, before/after). Never edit the order,
movement or SQLite rows.

## Customer cannot buy a licence

Guest one-time checkout is closed: `/portal` holds no purchase form and the backend cannot create a one-time order. The
implementation bundle on `/pricing` is a contact-only service quote, not licence checkout or a perpetual right; confirm hardware
compatibility, scope, VAT and the year-two renewal rate before promising anything. Subscription signup/payment is **pilot off** by
default, so direct the customer to `/contact`, never to a manual bank transfer. Historical paid/pending orders can still be
looked up. If the portal fails to start after a price change, check all four `Portal.SubscriptionPrices` monthly/yearly entries
against the last approved configuration and restart. Never ask for passwords, OTPs, card/bank passwords or identity tokens.

## Customer paid but has no licence

1. Ask for the order reference and the payment time only; never bank credentials or screenshots with unrelated personal data.
2. Open `/admin` and find the order.
   - **Chờ thanh toán** with money confirmed in the provider/bank report: press **Xác nhận đã nhận tiền**. The licence is
     issued immediately and the customer downloads it at `/don-hang` with the reference and their phone number.
   - **Sai số tiền**: the provider reported a different amount than the published price. Reconcile against the report, then
     refund or collect the difference. Never edit the order amount.
   - No money visible in any report: treat it as a payment incident and escalate with the order reference, provider reference
     and timestamp.
3. If the download link was lost, use **Tải license** on the order row and send it over the approved channel — the link carries
   the order token, so only the buyer may receive it.
4. If an old licence will not import, compare its signed plan/limits with the order snapshot and the app's **Hỗ trợ** page; for
   a subscription order compare the stored amount with PayOS, not today's price configuration.
5. A package reported as **Chưa xác định** means an unknown package code: re-issue from the order after confirming the catalogue.

## Payment webhook is not arriving (licence portal only)

The desktop POS has no inbound webhook; it verifies payment status with outbound signed HTTPS requests. Never point the portal
callback at a desktop POS. Confirm the webhook URL matches the one printed on `/admin`
(`https://<host>/api/payments/payos/webhook`) and is reachable over HTTPS. Then read the host log:

- `Rejected payment notification` — signature verification failed: `POS_PAYOS_CHECKSUM_KEY` does not match the merchant
  dashboard.
- Nothing logged — the request never arrived: check DNS, TLS, reverse proxy and firewall.
- `Payment notification for unknown order code` — the payment belongs to another environment, or the database was restored from
  an older copy.

Never mark an order paid without provider or bank evidence. After fixing the configuration, ask the provider to resend, or
confirm the order manually in `/admin`.

## Licence signing key is missing or mismatched

If startup logs `POS_LICENSE_PRIVATE_KEY_PEM does not match POS_LICENSE_PUBLIC_KEY_PEM`, the key was replaced without updating
the app verifier and new licences would not import. Restore the correct pair, or deploy the new public key (shown on `/admin`)
to every installation before issuing again. A lost private key leaves existing licences working — the desktop verifies offline
— but new licences need a new pair and an app update. Follow the key custody steps in
[LICENSE-PORTAL-HOSTING.md](../deployment/LICENSE-PORTAL-HOSTING.md) and never paste key material into a ticket.

## `.bblicense` will not import

An empty file, invalid JSON, bad signature, reversed dates or a downgrade shows under the file field on **Hỗ trợ** with
`aria-invalid` and does not replace a verified licence. Collect the app version, the error type and a masked licence id; never
accept a private key, a PII-bearing file or a raw payload. Re-select the file from the trusted release channel, verify the
public key matches the portal, and retry once with the same file. Never disable the verifier or issue a licence by hand. Note
that licence enforcement was removed on 2026-10-27: an expired licence displays its state but blocks no sale, so a "licence
expired" complaint usually means an old build.

## Windows MSIX cannot be installed / signature warning

The `1.0.0.999` package in `artifacts/windows-uat` is signed by an ephemeral UAT-only self-signed certificate and must never be
sent to a customer; a trust warning after the runner removes its certificate is expected. Customer delivery is intended for the
Microsoft Store, and no Store identity or certified artifact exists yet — do not tell customers to install the UAT package, buy a
PFX or trust a test certificate. For any future direct distribution, verify the certified publisher, SHA-256 and
`package-evidence.json`, sign with approved trust and run an independent install/update/rollback rehearsal. A missing protection
tool, an unexpected ReadyToRun image or an installer trust failure must block release. Never ask for, share, log or commit PFX
passwords or private keys.

## Reset a UAT app to first-run setup

Only on an approved test profile. Confirm a verified backup, then run `./scripts/reset-pos-local-profile.ps1` from the release
checkout; it stops the app and archives the whole local profile instead of deleting it. Relaunch and verify `/setup`. If the
reset was accidental, stop the app, move the new profile aside and restore the timestamped directory from
`%LOCALAPPDATA%\OrkoiPos\ResetArchives` unchanged — treat that archive as restricted shop data. Never reset to repair
uncertain production data, bypass a licence or replace a backup/restore rehearsal.

## Crash, power loss, database/migration/restore or disk failure

Stop new sales if the state is uncertain. Preserve the data directory, confirm free disk space and follow
[BACKUP-RESTORE](../deployment/BACKUP-RESTORE.md). Do not delete SQLite journals, downgrade the schema blindly or replace the
live database with an unvalidated copy. A rejected or corrupt restore must leave the live database unchanged and create no
pending-restore artefact. Restart once, verify, then retry with a checksum-verified package. After recovery verify login, shift,
the latest paid order, reports, user assets and a new backup.

## Store-setup wizard, data-onboarding import or rollback failure

The eight-step `/store-setup` wizard is guidance, not a sales lock. If a step or linked module is unavailable, use **Vào bán
hàng**, keep the local profile and return through **Nhập dữ liệu → Hướng dẫn thiết lập**; progress resumes after restart. If it
resets repeatedly, export a redacted diagnostic instead of editing the `onboarding_progress` table.

Stop importing when preview and commit counts differ or any row errors. Keep the source CSV and redacted validation output. Only
CSV template version 1 is supported (no XLSX) and the duplicate policy (`Từ chối`/`Bỏ qua`/`Cập nhật`) must be explicit before
commit. A failed commit creates no partial batch. Roll back the newest dependent batch first; if rollback is dependency-blocked,
preserve all batches and escalate rather than forcing deletion.

## Offline branch report rejected, or totals look duplicated

Keep every `.posreport` unchanged. Confirm all files belong to the same organization and that each branch period is disjoint: a
second export for the same branch and exact period is a duplicate, and partially overlapping periods are rejected. Each
aggregation is stateless, so select the complete intended pack again after a restart. A checksum error means the content changed
after export — re-export at the branch and transfer it through the approved internal channel; SHA-256 is tamper evidence, not
sender authentication. Never recompute a hash by hand or edit totals. For a period crossing a month, set the date in the
calendar and confirm the date shown on the trigger before exporting.

## End-of-shift discrepancy

Do not rewrite paid orders or ledger entries. Recount cash, inspect the authorised immutable movements and record the approved
correction with its reason. Escalate an unresolved difference to the manager and confirm the close-shift report afterwards.

## Disk full or backup failed

Update, backup and migration may be blocked; continuing risks recoverability. If the close-shift screen reports that the shift
closed but the post-close backup failed, do not close it again — check the shift report, fix the destination and run a manual
backup. Stop new sales if database writes are failing. Check free space and destination permissions without deleting
`%LOCALAPPDATA%\OrkoiPos\POS`, SQLite sidecars, a pending restore or the newest verified backup. For OneDrive/Google Drive,
distinguish "the POS wrote a local file" from "the provider uploaded it": confirm the cloud client is signed in and not paused,
quota-limited or erroring, wait for sync, then confirm the file on the provider's site. Remove only clearly disposable exports or
previews under the owner's policy, retry the backup once and verify checksum/integrity. If space still cannot meet the migration
preflight, stop and escalate with the free-space figure and a redacted diagnostic.

## Diagnostic and log storage

Two bounded log sets exist: hardware probe logs rotate at 256 KiB, keep five files and expire after 14 days; broader support
diagnostic logs rotate at 2 MiB and keep seven rotated files. Both are redacted before write/export. If either directory grows
unexpectedly, preserve one bundle, stop the app, archive it securely and investigate before deleting anything.

## Android USB receipt printer not printing

Confirm the Android receipt profile is `UsbCom`, not `Tcp9100` or `WindowsRaw`. Check `adb shell dumpsys usb` for a printer-class USB interface. The first test should request Android USB device permission; accept it and run the test again. If no printer appears, check the OTG cable/hub and printer power. If permission was denied, reconnect the device and retry the test. Capture the app version and redacted logcat after another failure.

## Escalation minimum

Include location, app version, OS build, exact device model/firmware/driver, connection, timestamp, correlation ID,
expected/actual result and a redacted bundle. Never paste passwords, API keys, full phone numbers, customer email or raw
database content into a ticket. External support contacts are deployment-specific and belong in the signed go-live evidence.
