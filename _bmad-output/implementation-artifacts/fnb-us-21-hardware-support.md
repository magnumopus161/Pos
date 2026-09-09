---
status: in-progress
story: US-21
---

# US-21 — Hardware checks and support diagnostics

## Implemented

- Dedicated `Support.Diagnostics` permission, protected `/support` route and navigation.
- Receipt, label, drawer and TCP endpoint test actions with TEST identifiers, five-second timeout, at most two attempts, understandable Passed/Failed/Unknown result and correlation ID.
- Receipt profile supports file preview and TCP 9100; unimplemented adapters fail explicitly rather than claiming compatibility.
- Redacted rotating JSONL support log (2 MiB, seven retained files).
- ZIP diagnostic bundle with app/runtime/OS version, SQLite schema/integrity/size, redacted device/invoice configuration and correlated redacted logs; no database, backup, token or customer export.
- Existing persisted receipt print-job state/retry remains separate from payment/order persistence; diagnostics never replay payment.
- Hardware compatibility claim policy, explicit uncertified matrix, onsite checklist and support runbooks.

## Remaining acceptance

Physical receipt printer, label printer and cash drawer models are not yet certified. The story remains `in-progress` until exact model/driver/firmware evidence and onsite sign-off are recorded in `docs/deployment/HARDWARE-COMPATIBILITY.md`. Automated file/loopback evidence must not be presented as physical certification.

## Automated evidence

- `tests/Pos.Core.Tests/SupportDiagnosticsTests.cs`: redaction/bundle contents, bounded network pass/failure and fail-closed release evaluation.
- Existing receipt/label/payment tests cover durable print jobs, retries, TCP payload and order/payment deduplication.
- `Paid_order_prints_once_through_real_cross_escpos_tcp_emulator` drives the real MAUI WebView from printer setup through cash payment, configures both endpoints for Windows-1258, sends the production TCP 9100 payload to independent CrossEscPos 1.2.0, verifies exact Vietnamese heading/product/note/financial labels, parses and renders one receipt, verifies init/single cut/no duplicate, and attaches a PNG. `escpos-vietnamese-font-final.trx`: 1/1 passed with no skips; surrounding Settings/receipt cases passed 4/4. This remains software-emulator evidence, not physical-printer certification.
