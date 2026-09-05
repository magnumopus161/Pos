---
title: 'Receipt printing and e-invoice completion flow'
type: 'feature'
created: '2026-09-05'
status: 'done'
review_loop_iteration: 0
baseline_commit: '90254a9d08fb395f9ad47ddab6409cf0d13a51f3'
context:
  - '{project-root}/_bmad-output/specs/spec-receipt-printing-and-einvoice/SPEC.md'
  - '{project-root}/_bmad-output/specs/spec-receipt-printing-and-einvoice/stories.md'
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** Checkout currently saves an order and directly calls a file-preview receipt printer, so printer failures, reprints, invoice requests, buyer data, provider status, and audit are not durable or recoverable. The receipt/e-invoice SPEC requires payment completion to become an idempotent post-payment workflow with independent visible statuses for payment, receipt printing, and e-invoice issuance/delivery.

**Approach:** Introduce durable receipt snapshots, print jobs, printer configuration/test, e-invoice configuration, invoice requests/records/delivery, and audit in core/data, then wire checkout, history/detail, and settings UI to those services. Ship provider-agnostic local/sandbox adapters only; production provider/device integrations must remain configurable and health-checked rather than hard-coded.

## Boundaries & Constraints

**Always:** Persist the paid order before any print, cash-drawer, or e-invoice I/O; use idempotency keys so one completion creates at most one auto-print job and one logical invoice request; re-render/reprint from immutable snapshots; keep print and invoice status separate from order payment state; do not hold SQLite transactions while touching printers/network/provider adapters; protect printer settings with `Settings.Manage`, receipt reprint with `Receipts.Reprint`, invoice issue/resend with `Invoices.Issue`, and invoice management/config with `Invoices.Manage`; use Shadcn components and the existing compact flat visual system for UI.

**Ask First:** Adding a real production HĐĐT provider SDK/API, storing real credentials/certificates, enabling destructive invoice correction/cancel operations, or introducing new NuGet packages beyond those already available.

**Never:** Do not hard-code XP-Q805KL or MISA as the only implementation; do not store plaintext secrets, private keys, raw PII payloads, or card-sensitive data in SQLite/logs; do not claim legal/tax compliance or tax-authority acceptance unless a validated provider response says so; do not retry `Unknown` printer/provider outcomes in an infinite loop; do not rollback `Paid` or create a second payment because print/invoice failed.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|--------------|---------------------------|----------------|
| Payment completion | Valid cart, active cashier/work session, successful order save | Order stays `Paid`; durable receipt snapshot, auto-print job, audit, and optional/mandatory invoice request are created once | If order save fails, no job/request/drawer/cart clear and checkout shows save error |
| Duplicate confirm/restart | Same order/completion processed again | Existing print job/request are reused by idempotency key; no duplicate auto-print or invoice request | Surface existing latest status |
| Healthy printer | Auto-print enabled and file-preview adapter healthy | Job transitions `Queued -> Sending -> Printed`; receipt files are emitted and checkout can clear/navigate | Display persistent receipt status |
| Printer failure/timeout | Adapter returns failed or unknown | Order remains `Paid`; job records attempts, safe error, timestamp, and `Failed`/`Unknown` | Failed can retry with limit; Unknown requires user verification before manual reprint |
| Reprint from history | Authorized user opens paid order detail | New reprint job uses old snapshot, links original job, marks receipt `BẢN IN LẠI`, increments reprint count, and audits actor/session | Disable button while sending; show durable success/failure |
| Buyer info optional | Optional mode and buyer declines | Decision is saved/audited; no invoice request is created | UI shows `HĐĐT chưa yêu cầu` |
| Buyer info mandatory | Mandatory mode and buyer omits info | One invoice request is created with configured default buyer behavior | Bad config leaves request/config status actionable, not `Issued` |
| Provider issue/status | Sandbox provider issues or reports status | Request snapshots seller/buyer/items/tax/payment, validates totals, stores provider reference/lookup URL/QR and delivery state | Timeout becomes `Unknown`; duplicate response reconciles existing invoice |
| Delivery resend | Issued invoice with failed email/SMS | Resend uses same invoice record, not a new issue request | Delivery failure does not move invoice out of `Issued` |

</frozen-after-approval>

## Code Map

- `src/Pos.Core/Order.cs` -- immutable order snapshot exists, but no completion version, receipt snapshot contract, print job, invoice, delivery, or audit models yet.
- `src/Pos.Core/Receipt.cs` -- text renderer for 58/80mm receipts; extend to accept receipt snapshot, seller/footer/contact QR, payment lines, and reprint marker while preserving line-width tests.
- `src/Pos.Core/EscPos.cs` -- ESC/POS byte builder and legacy `IReceiptPrinter.PrintAsync(Order)`; replace/extend with render/send result contracts, printer profiles, and keep cash drawer outside generic receipt payload.
- `src/Pos.Data/FilePreviewReceiptPrinter.cs` -- current test printer writes `.txt` and `.bin`; reuse as the file-preview transport and make clear it is development/test only.
- `src/Pos.Data/SqliteOrderStore.cs` -- order persistence and date queries; add SQLite rows/stores for receipt snapshots, print jobs, e-invoice requests/records/deliveries/audit while preserving old order round trips.
- `src/Pos.Core/Catalog.cs` and `src/Pos.Data/SqliteCatalogStore.cs` -- `ISettingsStore` currently stores VAT only; extend settings for seller, printer, receipt footer/contact QR, and e-invoice configuration.
- `src/Pos.Core/Authentication.cs` -- add `Receipts.Reprint`, `Invoices.Issue`, and `Invoices.Manage` definitions; administrator should include them by `EveryPermission`.
- `src/Pos.Core/AuthorizedStores.cs` -- add wrappers/authorization checks for new stores/services and extend settings methods without relying on hidden UI controls.
- `src/Pos.App/MauiProgram.cs` -- DI currently registers `FilePreviewReceiptPrinter`; register new durable stores/services/adapters here.
- `src/Pos.App/Components/Pages/Checkout.razor` -- currently saves then directly prints and clears cart only after print; change to save order, run completion service, display payment/print/invoice statuses, and clear cart after payment commit.
- `src/Pos.App/Components/OrderDetailDialog.razor` -- currently calls `Printer.PrintAsync(Order)` for reprint; switch to permissioned durable reprint/status/issue/resend actions.
- `src/Pos.App/Components/Pages/TransactionHistory.razor` -- existing history entry point for paid order detail; surface persistent print/invoice summaries if available.
- `src/Pos.App/Components/Pages/Settings.razor` -- add compact `Máy in & hóa đơn` settings sections for seller, printer profile/test, file preview warning, e-invoice mode/provider/sandbox health/delivery.
- `tests/Pos.Core.Tests/ReceiptTests.cs` and `tests/Pos.Core.Tests/SqliteOrderStoreTests.cs` -- extend guardrails for immutable snapshots, width safety, print jobs, settings, idempotency, and invoice lifecycle.
- `tests/Pos.App.Tests/RedesignedSurfacesTests.cs` -- existing bUnit-style UI/service fakes include `IReceiptPrinter`; update for new completion/reprint abstractions and status rendering.

## Tasks & Acceptance

**Execution:**
- [x] `src/Pos.Core/Authentication.cs` -- add receipt/e-invoice permissions and Vietnamese labels/descriptions -- makes authorization role-configurable.
- [x] `src/Pos.Core/ReceiptCompletion.cs` (new) -- add receipt snapshot, printer profile, print job/result, e-invoice config/request/record/delivery, audit, and service interfaces -- creates stable contracts without device/provider coupling.
- [x] `src/Pos.Core/Receipt.cs`, `src/Pos.Core/EscPos.cs` -- render from immutable receipt snapshot, include seller/footer/contact QR fields, reprint marker/count, safe payment labels, 58/80 widths, and separate cash drawer command abstraction -- preserves bill correctness and drawer safety.
- [x] `src/Pos.Data/SqliteOrderStore.cs` and/or new `src/Pos.Data/SqliteReceiptInvoiceStore.cs` -- persist snapshots, print jobs, invoice requests/records/deliveries/audit with idempotent create/update/query methods -- enables recovery after restart.
- [x] `src/Pos.Data/FilePreviewReceiptPrinter.cs` -- adapt file preview to new printer send contract, write readable and raw payload files, expose failed/unknown-safe results, and flag it as non-production -- keeps automated tests hardware-free.
- [x] `src/Pos.Core/Catalog.cs`, `src/Pos.Data/SqliteCatalogStore.cs`, `src/Pos.Core/AuthorizedStores.cs` -- extend settings storage and authorization for seller, printer, receipt, and e-invoice configuration -- supports admin configuration and health checks.
- [x] `src/Pos.Core/ReceiptCompletionService.cs` (new) -- implement checkout completion, idempotent auto-print, bounded retry/reprint, optional/mandatory invoice request, sandbox provider issue/status/delivery, monotonic state transitions, and audit -- coordinates post-payment work without rolling back orders.
- [x] `src/Pos.App/MauiProgram.cs` -- register durable stores, completion service, file-preview printer adapter, sandbox provider, and authorized wrappers -- wires app runtime.
- [x] `src/Pos.App/Components/Pages/Checkout.razor` -- replace direct print call with completion service, clear cart after order commit, and display independent payment/print/e-invoice statuses and actionable warnings -- matches cashier flow requirements.
- [x] `src/Pos.App/Components/OrderDetailDialog.razor`, `src/Pos.App/Components/Pages/TransactionHistory.razor` -- add permissioned durable reprint, invoice issue/status check/resend UI, old-snapshot rendering, disabled sending buttons, and persistent status messages -- supports recovery from history.
- [x] `src/Pos.App/Components/Pages/Settings.razor` -- add compact Shadcn settings for seller/footer/contact QR, printer profile/test, file-preview warning, e-invoice mode/provider/seller identity/secret reference/signing/delivery and health status -- enables admin setup.
- [x] `tests/Pos.Core.Tests/*.cs`, `tests/Pos.App.Tests/*.cs` -- add/update tests covering the matrix, receipt widths, idempotency, state transitions, authorization, settings persistence, sandbox provider, and UI status flows -- proves no regressions.

**Acceptance Criteria:**
- Given order saving fails, when checkout confirmation is attempted, then no print job, invoice request, cash drawer action, cart clear, or success status occurs.
- Given a paid order completion is processed multiple times, when completion is retried or the app restarts, then there is still at most one auto-print job and one logical invoice request for that completion.
- Given file-preview printer is healthy, when payment commit completes, then the print job becomes terminal successful and readable/raw receipt artifacts are written from the immutable snapshot.
- Given printer send fails or times out after payment commit, when checkout/history is displayed, then the order remains paid and a persistent `Failed` or `Unknown` receipt status with safe retry/reprint guidance is visible.
- Given a user lacks `Receipts.Reprint`, `Invoices.Issue`, `Invoices.Manage`, or `Settings.Manage`, when they attempt the matching action through UI or service, then authorization blocks it.
- Given an old order is reprinted after menu/seller settings changed, when receipt content is rendered, then old item/seller/payment/tax snapshot values are used and the bill is marked as a reprint.
- Given optional e-invoice mode and buyer declines, when checkout completes, then the decision is stored/audited and no invoice request is created.
- Given mandatory e-invoice mode and buyer info is absent, when checkout completes, then one invoice request is created using configured default buyer behavior and never skipped just because the buyer declined details.
- Given the sandbox provider returns a verified matching issue response, when invoice status is applied, then the invoice becomes `Issued`, stores reference/number/lookup, and delivery can be sent/resend without issuing a second invoice.
- Given provider timeout or duplicate response, when recovery/status check runs, then the existing idempotency/reference is queried or reconciled without duplicate issuance.
- Given settings are in file-preview or unhealthy provider mode, when admin views settings, then the UI clearly avoids claiming production printer/invoice readiness.

## Spec Change Log

## Design Notes

Implement this as a provider/device-neutral foundation: file preview and sandbox invoice provider are acceptable production-code adapters for development/testing, but production readiness must come from configuration health, not from hard-coded device/vendor assumptions. Prefer small interfaces and monotonic state methods over a single broad manager; the completion service should orchestrate durable rows and call adapters outside persistence-critical sections. Keep all new UI in Vietnamese and visually consistent with existing compact cards/dialogs.

## Verification

**Commands:**
- `dotnet test` -- expected: all existing and new tests pass.
- `dotnet build` -- expected: 0 errors and no new warnings.

**Manual checks:**
- In checkout, confirm a paid order shows separate payment, receipt, and HĐĐT statuses and does not lose the order on print/invoice failure.
- In settings, verify `Máy in & hóa đơn` labels file preview as development/test and does not claim production readiness without health check.
- In history/order detail, verify reprint and invoice actions are disabled or hidden when the account lacks the required permission.

## Suggested Review Order

**Completion orchestration**

- Start here: payment completion coordinates durable print and invoice work.
  [`ReceiptCompletionService.cs:21`](../../src/Pos.Core/ReceiptCompletionService.cs#L21)

- Status reads are side-effect-free for history/detail recovery views.
  [`ReceiptCompletionService.cs:12`](../../src/Pos.Core/ReceiptCompletionService.cs#L12)

- Manual reprint remains permissioned and snapshot-based.
  [`ReceiptCompletionService.cs:51`](../../src/Pos.Core/ReceiptCompletionService.cs#L51)

- Manual invoice issue uses one logical idempotent request.
  [`ReceiptCompletionService.cs:64`](../../src/Pos.Core/ReceiptCompletionService.cs#L64)

**Durable contracts and persistence**

- Core records define snapshots, jobs, provider requests, delivery, and audit.
  [`ReceiptCompletion.cs:187`](../../src/Pos.Core/ReceiptCompletion.cs#L187)

- SQLite store owns durable receipt, print, invoice, delivery, and audit rows.
  [`SqliteReceiptInvoiceStore.cs:83`](../../src/Pos.Data/SqliteReceiptInvoiceStore.cs#L83)

- Receipt rendering now works from immutable snapshots.
  [`Receipt.cs:18`](../../src/Pos.Core/Receipt.cs#L18)

- Printer adapter contract sends snapshots and returns terminal-safe outcomes.
  [`EscPos.cs:99`](../../src/Pos.Core/EscPos.cs#L99)

**Cashier and recovery UI**

- Checkout saves payment before post-payment print/provider I/O.
  [`Checkout.razor:305`](../../src/Pos.App/Components/Pages/Checkout.razor#L305)

- Order detail shows persisted statuses before retry/issue actions.
  [`OrderDetailDialog.razor:179`](../../src/Pos.App/Components/OrderDetailDialog.razor#L179)

- History lists print and HĐĐT status summaries beside payment status.
  [`TransactionHistory.razor:401`](../../src/Pos.App/Components/Pages/TransactionHistory.razor#L401)

- Settings include file-preview warning and an explicit printer test action.
  [`Settings.razor:225`](../../src/Pos.App/Components/Pages/Settings.razor#L225)

**Wiring and tests**

- Runtime DI wires store, completion service, printer, and sandbox provider.
  [`MauiProgram.cs:47`](../../src/Pos.App/MauiProgram.cs#L47)

- Core tests cover idempotency, failures, snapshots, and permissions.
  [`ReceiptCompletionTests.cs:6`](../../tests/Pos.Core.Tests/ReceiptCompletionTests.cs#L6)

- Review notes record findings patched during the review pass.
  [`review-summary-receipt-printing-and-einvoice.md:1`](review-summary-receipt-printing-and-einvoice.md#L1)
