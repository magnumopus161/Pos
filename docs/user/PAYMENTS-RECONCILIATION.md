> **LAN cash restart recovery note — 2026-09-30:** This guide covers PayOS local checkout; the LAN Client cash prototype stores only one unresolved cash command in device secure storage before sending it. After restart, recovery must use exact server receipt lookup and must never mark payment successful locally. This does not change PayOS configuration or live merchant evidence; manual payment reconciliation status remains RETEST REQUIRED where already marked.

# PayOS payments and daily reconciliation

> **2026-10-03 — bằng chứng tự động mới (Development/schema 1; Product/Support):** [Bộ native cùng build](../../tests/Pos.E2E.Tests/TestResults/lan-qr-25-current-artifacts-and-downstream.trx#L204) **31/31 PASS, không fail/skip**: 25 case settlement/receipt QR nội bộ, 2 cash/an toàn–mất phản hồi rồi restart, 3 EDC/chia tiền/restart và 1 Client chưa đăng ký. Chỉ ranh giới settlement/receipt tùy chọn đạt **AUTOMATED PASS**; tạo QR, binding provider/merchant, operator UI và vòng đời SecureStorage production vẫn chưa nghiệm thu, không bật cho nhân viên. **UI/quy trình Client–Server chưa nghiệm thu**: prototype Client riêng, gồm bước gửi đơn riêng, phải được thay bằng UI và quy trình giống Server; chỉ nguồn đọc/ghi dữ liệu chuyển sang API remote. Titlebar JS+CSS trên bản publish đồng bộ đã kiểm tra tải thực tế. HTTPS 67/67 và fast Client/role/assets 104/104 là các bộ riêng, không cộng thành nghiệm thu. Cleanup fixture QR đã sửa; 5 case cash/EDC còn thư mục SQLite test chờ cleanup, không phải dữ liệu khách hàng. Không thêm cấu hình/env/secret/schema/định dạng backup. US01/25/33 vẫn **RETEST REQUIRED**; UAT độc lập, máy thật/live provider/Android/signed/hardware còn mở. Giữ yêu cầu và profile gốc khi Unknown; không thu lại, tạo QR mới hoặc xóa dữ liệu. [Giới hạn hiện tại](../testing/LAN-QR-SETTLEMENT-E2E.md). Các checkpoint cũ dưới đây là lịch sử.

> **2026-10-03 — cập nhật chạy bản phát hành thử nghiệm (Development/schema 1; Product/Support):** Đã sửa lỗi đường dẫn JavaScript thanh tiêu đề khiến màn hình bán hàng không render trên bản publish. Cập nhật đồng bộ ứng dụng, thư viện và tài nguyên tĩnh rồi khởi động lại; không chép riêng một file JS để sửa tạm. Không thêm thao tác/cấu hình thanh toán, không đổi secret, schema hay định dạng sao lưu. QR LAN vẫn chưa bật cho nhân viên: giữ nguyên yêu cầu cũ khi chưa rõ kết quả, không thu lại, tạo QR mới hoặc xóa dữ liệu thiết bị. Smoke bản native 1/1 và HTTPS 67/67 đã chạy, nhưng đầy đủ25 QR E2E và cash/auth/restart đang chạy; không phải xác nhận đối soát thực tế. US01/25/33 vẫn **RETEST REQUIRED**; kiểm lại mở màn hình, quyền/ca/licence, mất mạng→khôi phục yêu cầu cũ, một đơn/biên nhận duy nhất, bàn/lịch sử/báo cáo và cleanup sau đối soát. [Bằng chứng/giới hạn hiện tại](../testing/LAN-QR-SETTLEMENT-E2E.md).

> **2026-10-03 — bổ sung đào tạo đối soát QR LAN (Development/schema 1; Product/Support):** Đã có nền tảng biên nhận đơn thanh toán trên máy chủ, nhưng QR Client vẫn chưa bật, không có thao tác mới cho nhân viên. Lỗi chữ ký/cấu hình nhà cung cấp hoặc thiếu biên nhận phải giữ yêu cầu cũ, không thu lại/đổi người bán/xóa dữ liệu để bỏ cảnh báo. Trạng thái phiên Paid chỉ là quan sát tiền; hỗ trợ phải xác nhận đúng đơn và biên nhận commit, bàn/lịch sử/báo cáo khớp trước cleanup. Không đổi credential hoặc quy trình PayOS local. UAT và US01/25/33 vẫn RETEST REQUIRED; [checklist](../testing/LAN-QR-PAYMENT.md).

> **2026-10-03 — hướng dẫn đào tạo LAN (Development/schema 1; Product/Support):** QR trên Client vẫn chưa được bật; adapter đối soát mới chỉ là nền tảng kỹ thuật, không có nút QR mới cho nhân viên. Nếu có yêu cầu QR đang chờ sau khởi động lại, giữ nguyên thiết bị/dữ liệu và liên hệ hỗ trợ để kiểm tra máy chủ cũ. Không thu lại, tạo QR khác, chuyển sang EDC để ghi nhận QR, hoặc xóa dữ liệu ứng dụng. Kết quả thiếu/không rõ/xung đột và trạng thái phiên Paid không thay thế chứng từ đơn đã thanh toán. Không đổi thiết lập PayOS/credential; hướng dẫn local bên dưới không phải tính năng QR LAN. Nghiệm thu thực tế/chạy lại US25/33: RETEST REQUIRED; [giới hạn và checklist](../testing/LAN-QR-PAYMENT.md).

**Applies to:** current development build · **Schema:** 1 · **Owner:** Product/Support · **Last verified:** 2026-09-21 automatic-status WebView regression; independent production sign-off pending

## Configure PayOS

1. Create and verify a payOS organization, connect the receiving bank account, and create a payment channel.
2. Sign in to the POS with the built-in **Quản trị viên hệ thống** account. A custom role with Settings permission is intentionally insufficient.
3. In **Cài đặt → Thanh toán**, bật **QR PayOS**. PayOS là dịch vụ QR duy nhất; ứng dụng không còn QR thủ công hoặc VietQR cục bộ.
4. Keep the API base URL at `https://api-merchant.payos.vn` and enter the channel **Client ID**.
5. Enter the actual **API Key** and **Checksum Key** in the password fields. The values disappear immediately after the save attempt and are never displayed again.
6. Enter the current administrator password, then choose **Lưu thanh toán**. Wrong passwords and non-administrator accounts write neither settings, credentials nor audit rows.
7. Confirm the badge says **Đã cấu hình PayOS**, then perform an approved low-value merchant test. No app restart is required.

The two secrets are encrypted with Windows DPAPI `CurrentUser` in `%LOCALAPPDATA%\BeansAndBills\POS\protected-credentials`; SQLite stores only the fixed non-secret reference names, while credential filenames are SHA-256-derived. They are excluded from POS backup, export and diagnostics. Desktop variables named `PAYOS_PAYMENT_API_KEY`, `PAYOS_PAYMENT_CHECKSUM_KEY`, `POS_PAYOS_API_KEY` or `POS_PAYOS_CHECKSUM_KEY` are not accepted as a substitute for these protected desktop credentials. The similarly named environment variables in the separate licence-portal deployment remain portal-only configuration.

Every successful settings update, credential replacement or credential deletion writes a local audit row with actor, time, provider and action but never the secret. Use **Xóa credential** only after entering the administrator password; PayOS then fails closed until both credentials are saved again. The active PayOS EMV payload is rendered as a scanner-ready black-on-white QR image and is not persisted.

This local-only design prevents a non-administrator POS role from changing payment configuration and prevents user-level environment overrides. It is not a security boundary against someone who controls the same Windows account, can run arbitrary code as that account, or can edit/replace the SQLite database and credential files. Run POS under a dedicated Windows account, deny staff shell/file access, use BitLocker and Windows account controls, and treat account compromise as a credential-rotation incident. A separate backend/HSM remains the stronger option when that threat model is required.

## Configuration and payment flow

```mermaid
flowchart TD
    A[Built-in administrator opens Settings] --> B[Enter Client ID, API Key and Checksum Key]
    B --> C{Current administrator password valid?}
    C -- No --> D[Reject with no settings, credential or audit mutation]
    C -- Yes --> E[Validate PayOS host and HTTPS URLs]
    E --> F[Encrypt secrets with Windows DPAPI CurrentUser]
    F --> G[Store encrypted files outside SQLite]
    G --> H[Store only fixed references and non-secret metadata in SQLite]
    H --> I[Append actor/time/action audit row]
    I --> J[Checkout creates signed PayOS payment link]
    J --> K[Customer scans dynamic VietQR]
    K --> L[POS automatically polls the locally persisted reference]
    L --> M{Signed PAID status, exact reference and amount?}
    M -- No --> N[Keep polling pending or unknown safely; never mark paid]
    M -- Yes --> O[Enable one idempotent payment confirmation]
    O --> P[Daily reconciliation queries each locally known reference]
```

There is no new backend in this design. The desktop calls PayOS over outbound HTTPS. A public webhook, if deployed later, still terminates at a separate HTTPS relay and never opens a listener on the POS workstation.

## Chọn phương thức thanh toán

| Phương thức | POS xác nhận bằng gì | Dùng khi nào | Kiểm tra bắt buộc |
|---|---|---|---|
| **Tiền mặt** | Số tiền khách đưa do thu ngân nhập | Khách trả toàn bộ bằng tiền mặt | Đúng tổng, tiền khách đưa không thiếu, tiền thối đúng; két chỉ mở sau khi lưu thành công nếu đã bật |
| **QR PayOS** | Trạng thái PayOS đã xác minh, đúng mã đơn và đúng số tiền | Khách chuyển khoản toàn bộ | Nút hoàn tất phải khóa khi pending/unknown/mismatch; không có ô hoặc nút xác nhận QR thủ công |
| **Thẻ** | Thu ngân nhập mã duyệt và xác nhận máy EDC độc lập báo thành công | Cửa hàng dùng máy thẻ ngân hàng rời | Số tiền trên EDC đúng, giao dịch thành công, mã duyệt không trống; POS không tự liên lạc với EDC ở chế độ này |
| **Tiền mặt + QR** | Một dòng tiền mặt và một dòng QR PayOS đã xác minh | Khách muốn chia đúng hai phần | Hai phần cộng đúng tổng; phần QR không được xác nhận thủ công hoặc dùng lại khi số tiền đã đổi |

**EDC tích hợp** chỉ xuất hiện ở checkout khi có kết nối terminal thật. Nếu checkout báo chưa có kết nối thiết bị và không hiện **Thẻ**, vào **Cài đặt → Thanh toán**, chọn **EDC độc lập — xác nhận tại quầy**, nhập mật khẩu quản trị viên và lưu. Không dùng chế độ tích hợp như đường tắt xác nhận.

## Take a PayOS payment

1. At checkout choose **QR** and select **Tạo QR**.
2. Confirm that a square black-on-white QR image appears below the amount and reference. Ask the customer to scan it with their banking app and verify the amount shown by the bank.
3. Keep the checkout open. POS starts checking PayOS automatically after about two seconds, then retries with a gradually longer interval. No manual click is required.
4. When PayOS returns a signed `PAID` payment link with the exact reference and amount, POS shows **PayOS đã xác minh giao dịch tự động** and enables **Xác nhận thanh toán**. The operator still completes the order explicitly.
5. **Kiểm tra lại** remains available as a manual recovery action. It is temporarily disabled while an automatic request is in progress, preventing overlapping status calls.
6. **Xác nhận thanh toán** remains disabled while the state is pending, unknown, expired, cancelled, mismatched or has an invalid signature. Do not accept a screenshot or verbal claim as provider evidence and never create a second QR while the original reference is unresolved.

## Daily reconciliation

1. Open **Đối soát thanh toán** with the reconciliation permission.
2. Select the business date and choose **Lấy dữ liệu provider**.
3. The POS queries each locally recorded PayOS payment-link reference; payOS does not expose a general transaction-list endpoint used by this flow.
4. Review matched, missing, amount-mismatch and duplicate rows. A reasoned resolution is an audit note only and never turns missing evidence into a paid transaction.
5. Compare the total with the payOS portal and receiving-bank statement before closing an incident.

## Failure and recovery

- Preserve a pending/unknown payment-link reference. Checkout resumes automatic status checks for that same reference after reopening or restarting; **Kiểm tra lại** is the manual fallback. Do not create repeated payment attempts blindly.
- A valid signed webhook is idempotent by provider transaction/reference. Public webhook ingestion must terminate at a separately deployed HTTPS relay; never expose the desktop POS as a public listener.
- If payOS is unavailable, unrelated local sales remain usable. Use an unaffected payment method according to shop policy.
- If payment succeeds after a timeout, reconcile the original payment link before issuing, cancelling or refunding anything.
- Never edit payment or reconciliation rows directly in SQLite.

## Production limitations

Automated tests use the DEBUG-only `POS_E2E_PAYOS` simulator and do not prove live bank settlement. payOS currently documents no separate sandbox; production readiness therefore requires an approved low-value real transaction, webhook/relay verification if used, portal/bank reconciliation, cancellation/late-payment recovery and merchant-owner sign-off. Provider pricing and terms can change; confirm them before sale or deployment.

### 2026-10-01 — QR query-only recovery (not activated)
`LanQrPaymentRecovery` queries actor/shift-scoped persisted PayOS intent using original order code before reference binding and persisted provider reference afterward. No create/cancel on recovery; unavailable/invalid evidence stays Unknown, CAS conflict stays explicit, no order/table settlement. Core QR/cash/workspace 34/34 PASS (`lan-qr-recovery.trx`), including provider timeout then same-reference recovery and cross-actor no-call. Self-review only; independent review/live provider/WebView/Android/physical/manual NOT RUN. US-25/33 RETEST REQUIRED. No config/secret/schema/backup impact for this increment; no API/UI/DI activation. Next: verified atomic settlement and provider creation orchestration before Client UI.

### 2026-10-01 — QR verified settlement checkpoint (not activated)
Server-only SettleQrAsync requires exact actor/shift preparation receipt, funded provider-confirmed session, unchanged bill revision/snapshot and table ownership. Order, paid bill, table NeedsCleaning, financial side effects, settlement receipt and workspace event commit atomically. Exact retries replay; missing/unsafe state fails closed. Core QR/cash/workspace 38/38 PASS (`lan-qr-settlement-final.trx`), including before/within/after-commit fault + restart proving exactly one order/receipt/event. Self-review only, independent review NOT RUN. API/UI/DI activation, live provider, Android/physical LAN/hardware/signed/manual acceptance NOT RUN; US-25/33 RETEST REQUIRED. Full WebView deferred: no routes/components changed. New additive server table lan_qr_settlement_commands included in normal backup; do not downgrade/erase profile with unresolved QR intents. No new config/env/secret/client storage. Next provider creation orchestration then Client durable recovery/UI. New code depends on existing uncommitted LAN authority work; no isolated compile-safe commit yet.

### 2026-10-01 — QR creation orchestration, server-only
LanQrPaymentCreation persists preparation before provider CreateAsync; only Prepared may create. Replayed queries the original reference, including restart after lost provider response. Concurrent same-intent calls create once. Provider transport/JSON failures remain Unknown; funded session remains distinct from order settlement. Focused QR/cash/workspace 40/40 PASS (`lan-qr-creation.trx`). Self-review only; independent review, live provider, Client QR UI/recovery, WebView, Android, physical LAN, signed packages, hardware and manual UAT NOT RUN. No new configuration/secret/storage/schema from this orchestration increment; no deployment or backup-format impact beyond preceding QR tables. Matching server/client update remains required before activation. US-25/33 RETEST REQUIRED. Full WebView deferred because orchestration is not registered in DI or exposed through routes. Next: durable Client QR intent and exact-receipt recovery; no new QR may be minted to bypass an unresolved intent.

### 2026-10-01 — QR SecureStorage adapter, not activated
ConfiguredLanClient implements ILanQrPaymentIntentStore using versioned bounded codec and injected MAUI ISecureStorage. Save/clear serialized; different exact intent (including changed revision with same ID) cannot replace pending state. Corrupt/blank/wrong-server payload blocks overwrite and clear. Only restored matching command ID clears. Key `pos.lan.client.qr-intent.v1`: Client-local MAUI SecureStorage string, absent default, automatic when future QR caller saves; no operator/env/installer input, endpoint/pin-bound exact command only, no credential/bearer/PII/amount/provider proof/success; no restart required to write, future startup recovery requires updated Client. Adapter/interface not DI-exposed and no caller/API/UI activation yet. App QR storage 8/8 PASS (`lan-qr-storage-final.trx`); storage regressions QR/checkout/bill-edit 30/30 PASS (`lan-payment-storage-regression.trx`). Earlier build timeouts are not evidence; fresh completed build supplied these DLLs. Core codec 7/7, orchestration final 41/41 previously passed. Injected in-memory storage validates logic, NOT device encryption. Self-review only, independent review NOT RUN. No server schema/backup-format/installer impact; never erase pending state during update/rollback. Next competing-intent startup blocking, exact server recovery/API and UI. US-25/33 RETEST REQUIRED; WebView/Android/physical/provider/hardware/signed/manual gates NOT RUN. Full WebView deferred: no QR runtime activation or UI changes in this increment.

### 2026-10-01 — QR startup safety guard
QR intent store is now DI-registered for recovery inspection only, NOT QR creation capability. LAN sales startup reads persisted QR state; Restored/Invalid/ServerMismatch or read failure support-blocks all new writes and preserves storage. Operator must not collect payment again or erase app data; reconcile original server through support until QR API/recovery UI is implemented. App role/page/QR storage regression 110/110 PASS (`lan-qr-startup-guard.trx`); dedicated three-state interaction 3/3 PASS (`lan-qr-startup-interaction.trx`) proves disabled competing checkout, no cash/checkout POST and no clearance. Storage fault regressions previously 32/32 PASS. No new configuration beyond documented qr-intent.v1 SecureStorage key, no schema/backup impact. Update Client/restart to apply startup guard; no QR payment feature activation. Self-review only; independent/WebView/Android/physical/provider/signed/hardware/manual NOT RUN. US-25/33 RETEST REQUIRED. Next server exact-receipt recovery/API, then operator QR UI.
