# SePay e-invoice

**Applies to:** app 1.0.0, schema 1 · **Owner:** Product Operations / Support · **Last reviewed:** 2026-12-12

> The provider integration is software-complete against the sandbox; live tenant issuance, tax-authority acceptance and
> provider/customer sign-off are still open. See [`../release/KNOWN-ISSUES.md`](../release/KNOWN-ISSUES.md).

## First-time configuration

1. In SePay eInvoice, create or read the `client_id`, `client_secret`, provider account and the active template/serial
   (`mẫu số` / `ký hiệu`).
2. Open **Cài đặt → Máy in & HĐĐT** and choose **Cấu hình credential**.
3. Enter the Client ID and Client secret, then **Lưu credential**. Windows DPAPI encrypts them for the Windows user running
   the POS; the app never displays them again and the database keeps only a non-secret reference.
4. Choose the mode **Tùy chọn** (optional) or **Bắt buộc** (required), the provider **SePay eInvoice**, and the correct
   sandbox/production environment.
5. Enter the provider account ID, template and serial.
6. Press **Kiểm tra HĐĐT**. Save or enable production only when the check confirms the account, template and serial are live.

Credentials can be replaced or deleted on the same screen; after any change, run **Kiểm tra HĐĐT** again. Older deployments
that used environment variables must move to this screen. Changing any SePay or tax-code field invalidates the previous check,
so re-check before issuing.

## Issuing and handling errors

- From a paid order's detail, enter the buyer details and choose **Phát hành HĐĐT**.
- `Provider đang xử lý`: wait, then **Kiểm tra lại HĐĐT**; never create a second invoice.
- `Chưa rõ`: the network or provider may have accepted the request. Use the re-check action; the POS reuses the existing
  tracking/reference before sending another create.
- `Lỗi`: read the message, fix configuration or data, then handle it in **Hóa đơn điện tử**.
- After issuing, the PDF/XML can be opened over HTTPS and the delivery e-mail checked.

## Reconciliation

Open **Hóa đơn điện tử** (needs `Invoices.Manage`):

- Match paid orders against the provider request/record within at most 31 days.
- Work through orders that are not requested, in progress, failed or unknown.
- Handle the queue produced by cancellations/refunds with **Điều chỉnh** (adjust) or **Thay thế** (replace) once accounting
  confirms the business case.
- Never delete a draft to "cancel" an issued invoice. Every correction keeps the reference/tracking and an audit row naming
  the operator.

## Boundaries

- Sandbox evidence is never production evidence, and a provider outage must not block a paid sale: the invoice can be issued
  later from the queue.
- Never share credentials, tax codes or buyer personal data in tickets, screenshots or logs.
