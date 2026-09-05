---
status: in-progress
feature: Multi-method payment
source:
  - _bmad-output/specs/spec-multi-method-payment/SPEC.md
  - _bmad-output/specs/spec-multi-method-payment/stories.md
updated: 2026-09-05
---

# Multi-method payment

## Outcome

Continued the local multi-method payment implementation by adding a dynamic VietQR provider abstraction and checkout recovery controls for provider-backed QR attempts while preserving the existing safe offline/manual payment flow.

## Delivered in this increment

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

- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj`: 136 passed.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj`: 34 passed.
- `dotnet test`: 170 passed, 3 E2E skipped.
- The only warnings observed were `NU1900` from NuGet vulnerability-feed timeouts.

## Remaining scope

The feature remains partial/in progress until production provider integrations are supplied: verifiable VietQR/bank polling or callback relay, MoMo/ZaloPay/VNPay adapters, integrated EDC adapters, provider secrets storage, durable cash-drawer audit log, and reconciliation UI for unknown/mismatched external statuses.
