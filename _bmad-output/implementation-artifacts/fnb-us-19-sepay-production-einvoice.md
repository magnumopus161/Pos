# US-19 — SePay production e-invoice

**Status:** In progress — production-capable implementation complete; live tenant/legal certification pending

**Provider:** SePay eInvoice API v1

**Updated:** 2026-09-08

## Implemented

- `SePayEInvoiceProvider` uses the documented Basic client credential token exchange and caches the 24-hour Bearer token.
- The SQLite configuration stores only environment-variable references for client ID and client secret. Literal credentials, non-HTTPS URLs and hosts outside `sepay.vn` are rejected.
- Settings expose sandbox/production endpoints, provider account, template, series and credential references. A successful provider-account/template health check is fingerprinted; changing any relevant value invalidates production issuance until it is checked again.
- Create payload maps seller configuration, optional buyer identity/contact, item code/name/quantity/unit price, order discount, service charges, VAT, VND payment method, current issue date, template and series.
- `reference_code` is deterministic from the logical order invoice key. SePay `tracking_code` is persisted before status polling.
- Create/status are fail-safe: timeout or ambiguous transport becomes `Unknown`; retries query the saved tracking code. If create timed out before returning tracking, the deterministic reference is queried before another create call.
- A successful status is accepted only when the returned reference matches and invoice detail total exactly equals the immutable paid-order snapshot.
- Invoice number, tax status, PDF and XML URLs are persisted. Order detail can open validated HTTPS PDF/XML links.
- SePay email-log polling records only a masked destination and delivery status. SePay's public v1 API has no proactive resend/SMS endpoint; unsupported actions fail explicitly rather than claiming delivery.
- Void/refund records for issued invoices create a durable correction queue. `/einvoices` provides permission-gated paid-order reconciliation and adjustment/replacement processing. Correction requests use stable references/tracking codes and audit the actor/result.
- Issued invoices are not sent to SePay's draft-delete endpoint. For posted invoices, the implementation uses SePay adjustment or replacement APIs according to the operator's legal/accounting choice.
- Sandbox remains available for deterministic testing and is visibly labelled as non-legal.

## Main files

- `src/Pos.Core/ReceiptCompletion.cs`
- `src/Pos.Core/ReceiptCompletionService.cs`
- `src/Pos.Core/EInvoiceOperations.cs`
- `src/Pos.Data/SePayEInvoiceProvider.cs`
- `src/Pos.Data/ConfiguredEInvoiceProvider.cs`
- `src/Pos.Data/SqliteReceiptInvoiceStore.cs`
- `src/Pos.Data/SqliteEInvoiceOperationsStore.cs`
- `src/Pos.App/Components/Pages/Settings.razor`
- `src/Pos.App/Components/Pages/EInvoiceOperations.razor`
- `src/Pos.App/Components/OrderDetailDialog.razor`

## Automated evidence

- SePay contract tests cover token authentication, create mapping, durable tracking, Unknown reference recovery, exact reference/total verification, adjustment status, provider account/template health and masked email delivery.
- SQLite tests cover invoice/correction reconciliation and restart persistence.
- Receipt completion tests cover timeout → `Unknown` → same-tracking reconciliation without duplicate create.
- Full Core suite checkpoint: **297/297 passed**; final focused HĐĐT/receipt tests after provider-account approval hardening: **14/14 passed**.
- Full App suite: **79/79 passed**; warning-free Debug and Release `Pos.App` builds.
- Related real MAUI WebView groups (US-19, Settings and Navigation): **20/20 passed**, `us19-related-final.trx`; final US-19 + Navigation rerun: **6/6 passed**, `us19-einvoice-navigation-final.trx`.
- `/einvoices` responsive/axe quality cases at 320/390/1024/1440: **4/4 passed**, `us19-einvoice-quality.trx`.
- Final confirmed-action US-19 flow: **1/1 passed**, `us19-einvoice-confirm-final.trx`.
- The US-19 WebView scenario covers visible sandbox legal warning, post-payment reconciliation, issuance, refund correction queue, explicit legal-action confirmation, adjustment completion and restart persistence.

## Production acceptance still required

This story must not be marked Done solely from mocked/sandbox automation. Before enabling `Mandatory` for a real shop:

1. Obtain a SePay production tenant/client credential and configured provider account.
2. Confirm seller registration, invoice type, current-year template/series and provider-managed signing/HSM requirements with SePay/accounting.
3. Run health check and issue a controlled production invoice; verify tax-authority status, amount, PDF/XML lookup and email delivery.
4. Rehearse one legally approved adjustment and one replacement against the tenant; verify original/new references and accounting treatment.
5. Obtain customer/provider sign-off and retain redacted evidence. Do not place credentials or buyer PII in the evidence bundle.

Until those steps pass, feature-matrix status remains **In progress**, and Sandbox output must never be described as a legal invoice.

## Published SePay pricing (checked 2026-09-08)

Source: <https://sepay.vn/sepay-einvoice.html>. Prices are published excluding 8% VAT and may change.

| Package | Invoice quantity | Published price |
|---|---:|---:|
| eInvoice-300 | 300 | 180,000 VND |
| eInvoice-500 | 500 | 240,000 VND |
| eInvoice-1K | 1,000 | 450,000 VND |
| eInvoice-3K | 3,000 | 720,000 VND |
| eInvoice-5K | 5,000 | 900,000 VND |
| eInvoice-10K | 10,000 | 1,610,000 VND |
| eInvoice-20K | 20,000 | 3,000,000 VND |
| eInvoice-50K | 50,000 | 6,500,000 VND |
| eInvoice-200K | 200,000 | 20,000,000 VND |

Optional HSM signing is published at **1,272,000 VND/year**, excluding VAT. No permanent free production issuance tier is advertised; confirm a current quote with SePay.
