# SePay payments and daily reconciliation

**Applies to:** US-25 · **Audience:** deployment, cashier, manager/accountant · **Last verified:** 2026-09-08

## Configure SePay

1. In **Cài đặt → Thanh toán**, choose **SePay**.
2. Enter the HTTPS API base URL, SePay bank-account UUID and VietQR bank code.
3. Enter only the **names** of the environment variables that hold the API token, merchant account number and webhook secret. Never paste secret values into the UI.
4. Provision those variables for the Windows app process, restart the app, then save the settings.
5. Use a least-privilege, read-only SePay token restricted to the configured receiving account.

The POS stores references and masked metadata only. The generated QR image can contain the receiving account while displayed, but its raw payload is not persisted for SePay. The desktop app makes outbound HTTPS requests only. If callbacks are required, terminate public HTTPS in a separately deployed relay and call the signed callback boundary; do not expose the desktop POS as a public webhook server.

## Cashier flow

1. At checkout select **QR**, then **Tạo QR**.
2. Ask the customer to scan the exact amount/reference QR.
3. Select **Kiểm tra lại**. The POS settles automatically only when SePay returns one inbound VND transaction for the configured account, exact reference and exact amount.
4. **Xác nhận thanh toán** remains unavailable while evidence is pending, unknown, expired, duplicated, mismatched or unavailable. Do not create a replacement QR while an uncertain attempt exists.
5. If SePay is unavailable, keep the current attempt for later reconciliation or use an unaffected cash/manual method for a new bill according to shop policy. Never infer success from a screenshot or customer claim.

After a restart, unresolved attempts recover safely. A paid provider session remains locked until the order and all inventory/loyalty/cash effects commit atomically.

## Daily reconciliation

Users with `Payments.Reconciliation.View` open **Đối soát thanh toán**, choose the business date, and select **Lấy dữ liệu provider**. Results are immutable snapshots:

- **Khớp** — one exact provider transaction.
- **Thiếu provider** — POS attempt has no matching provider evidence.
- **Lệch số tiền** — reference matches but amount differs.
- **Trùng giao dịch** — multiple provider transactions share the reference.
- **Không có attempt POS** — provider transaction has no local attempt.

Filters do not change evidence. The business date follows the POS machine's local Windows time zone: provider timestamps with offsets retain their instant, while offset-free timestamps are interpreted locally. Configure the machine to the shop time zone and include cross-midnight behavior in onsite certification. Users with `Payments.Reconciliation.Resolve` may record **Đã điều tra** or **Chấp nhận ngoại lệ** with a mandatory reason. Resolution creates an append-only audit record; it never silently changes a paid order or marks a provider transaction successful.

## Incident procedure

- Preserve the order code, masked provider reference, business date and reconciliation run ID.
- Retry status/reconciliation only after connectivity returns; retries are bounded and idempotent.
- For duplicates, amount mismatches or unexpected transactions, compare the SePay portal/bank statement and escalate to a manager. Do not edit SQLite.
- Rotate a suspected token/webhook secret in the deployment secret mechanism, restart the app and record the incident without copying secret values.
- Live merchant readiness requires an independent sandbox/merchant test for QR scan, real settlement visibility, account scoping, clock/time-zone handling and provider outage recovery. Automated simulation is not certification.
