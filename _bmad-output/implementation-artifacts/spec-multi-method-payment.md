---
status: in-progress
feature: Multi-method payment
source:
  - _bmad-output/specs/spec-multi-method-payment/SPEC.md
  - _bmad-output/specs/spec-multi-method-payment/stories.md
updated: 2026-09-07
---

# Multi-method payment

## Outcome

Continued the local multi-method payment implementation by adding a dynamic VietQR provider abstraction and checkout recovery controls for provider-backed QR attempts while preserving the existing safe offline/manual payment flow.

## Delivered in the latest increment

- Added `IPaymentProviderRegistry` as the deployment boundary for QR and integrated EDC adapters. Checkout no longer directly constructs a concrete provider.
- Added persisted EDC mode configuration. Independent EDC remains explicitly manual; integrated EDC is hidden when the deployment has no adapter instead of pretending automatic confirmation is available.
- Added an integrated-EDC checkout contract that sends the immutable remaining amount and stable idempotency key, persists the attempt before completion, polls the same reference, and requires a verified provider success before local completion.
- Hardened provider success so it requires a matching VND amount and non-empty unique provider transaction ID. Terminal provider lines no longer incorrectly count toward the two-successful-allocation limit, allowing a deliberate retry after a proven failure/cancellation.
- Added durable `CashDrawerEvent` persistence for Payment/Manual/Test actions, including actor, work session, order, timestamp and sanitized device result. Authorization/device failures are audited without allowing an audit failure to roll back an already-saved payment.
- Added `VietQrPaymentProvider` implementing `IPaymentProvider` for local dynamic QR creation with amount, VND currency, merchant account, order reference, expiry, safe metadata, and masked account metadata.
- Extended provider results and payment attempts to persist safe metadata, including generated QR payloads.
- Added manual resolution for pending/unknown provider attempts with `PaymentSession.ConfirmAttemptManually`, so a cashier can check the external bank/provider state and complete the same attempt/reference without creating a duplicate charge line.
- Checkout QR mode now supports `Tạo QR`, shows amount/reference/payload/recovery guidance, exposes `Kiểm tra lại`, and stores the pending attempt before payment completion.
- Split cash+QR checkout can now create the dynamic QR for exactly the remaining amount after the cash allocation, then manually resolve the same pending/unknown QR attempt after external verification instead of adding a duplicate transfer line.
- Provider polling for local VietQR returns `Unknown` with Vietnamese guidance instead of pretending automatic settlement is available.
- Added focused tests covering dynamic VietQR payload generation, local-poll unknown status, persisted QR payload metadata, and manual completion of a pending provider attempt.

## Previously delivered foundation

- Cash tender/change, QR/card/e-wallet manual confirmation, cash+QR split, payment sessions/lines/attempts, idempotency/concurrency persistence, configurable enabled methods, save-before-print checkout, receipt/history payment-line snapshots, and cash-drawer-after-save hook.

## Validation

- Core suite: **221 passed / 0 failed / 0 skipped** (including payment lifecycle and durable drawer recreation).
- App suite: **73 passed / 0 failed / 0 skipped**.
- App build: **0 warnings / 0 errors**.
- Focused real WebView payment, QR, checkout-edge and Settings groups: **38 passed / 0 failed / 0 skipped** (`multi-method-payment-focused-final.trx`).

## Remaining scope

The feature remains partial/in progress until deployment/vendor contracts are supplied for verifiable VietQR/bank polling or callback relay, MoMo/ZaloPay/VNPay and a certified integrated EDC adapter. Provider secret storage and an administrator reconciliation UI for unknown/mismatched external statuses also remain. Local/manual cash, independent EDC, wallet, split payment, recovery, durable drawer audit and adapter-safe checkout behavior are implemented.
