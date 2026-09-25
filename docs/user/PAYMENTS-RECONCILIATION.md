# PayOS payments and daily reconciliation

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
