---
title: 'US-25 Integrated Payments and Provider Reconciliation'
type: 'feature'
created: '2026-09-08'
status: 'done'
review_loop_iteration: 0
context:
  - AGENTS.md
baseline_commit: '8a78d18cbddf0a15bdb245b403a6e3dc5dcf0b93'
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** QR, wallet, and card payments have a safe local attempt state machine, but VietQR polling is deliberately non-verifying, credentials have no production boundary, and accountants cannot compare provider transactions with POS attempts. Cashiers still rely on manual confirmation.

**Approach:** Add one production-capable SePay API v2 QR adapter with environment-referenced credentials, verified polling and HMAC callback ingestion, plus a permissioned daily reconciliation workflow. Preserve offline cash/manual QR/independent EDC and never represent unverified evidence as provider-confirmed payment.

## Boundaries & Constraints

**Always:** Use SePay's documented bearer API and HMAC-SHA256 contract (`X-SePay-Signature = sha256(HMAC(secret, timestamp + "." + rawBody))`, ±5-minute replay window). Store only secret-reference names and masked metadata in SQLite/logs; resolve secret values from process environment. Match inbound transfer direction, configured bank-account UUID, exact POS reference token, VND integer amount, and unique provider transaction ID before success. Keep provider calls outside SQLite transactions; persist attempt/reconciliation mutations idempotently. Require an open cashier session for checkout and dedicated view/resolve permissions for reconciliation. All new UI uses Shadcn components, compact flat styling, Vietnamese copy, and real WebView E2E.

**Ask First:** Adding another provider, accepting plaintext credentials, hosting a public callback listener/relay, or changing paid orders during manual reconciliation.

**Never:** Claim physical/live merchant certification without merchant evidence; log tokens, webhook secrets, raw sensitive payloads, or account numbers; turn timeout/network/mismatch/duplicate responses into success; regress terminal states; retry an uncertain charge under a new reference; remove existing offline/manual payment paths.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|---------------|----------------------------|----------------|
| Verified poll | One inbound SePay transaction matches account, reference, amount, currency semantics | Same attempt becomes provider-confirmed once | Duplicate polling/callback is a no-op |
| Uncertain provider | Timeout, unavailable API, no result before expiry, or restart | Pending becomes Unknown/Expired as appropriate; same reference remains recoverable | No replacement attempt or paid order |
| Invalid evidence | Bad HMAC/timestamp, outbound transfer, wrong account/reference/amount, reused transaction ID, or duplicate matches | Payment remains unpaid; reconciliation classifies the discrepancy | Sanitized reason and auditable evidence only |
| Daily reconciliation | Date/provider contains matched, missing, amount-mismatch, and duplicate records | Stable categorized rows and totals survive restart | Manual resolution requires reason/permission and never silently mutates paid orders |
| Provider down | SePay unavailable while configured | Cash/manual QR/manual wallet/independent EDC remain usable and visibly manual | Clear Vietnamese offline guidance |

</frozen-after-approval>

## Code Map

- `src/Pos.Core/Payment.cs` -- existing provider/session state machine; extend configuration, verification provenance, callback validation, reconciliation contracts, monotonic/idempotent rules.
- `src/Pos.Data/SePayPaymentProvider.cs` -- new HttpClient adapter for official `GET /v2/transactions`, exact matching, bounded timeout, environment secret resolver, HMAC raw-body verifier.
- `src/Pos.Data/SqlitePaymentReconciliationStore.cs` -- new immutable provider evidence, reconciliation snapshots, classifications, unique IDs, and reasoned resolution audit.
- `src/Pos.Data/SqliteOrderStore.cs` -- payment-session/index persistence and uniqueness anchors; expose safe reconciliation inputs without weakening atomic paid commit.
- `src/Pos.App/Components/Pages/Checkout.razor` -- polling/expiry/recovery UX and explicit provider-verified versus manual confirmation labels.
- `src/Pos.App/Components/Pages/Settings.razor` -- static provider selection and non-secret SePay account/API/webhook secret references; never accept secret values.
- `src/Pos.App/Components/Pages/PaymentReconciliation.razor` -- new date/provider summary, filters, discrepancy rows, details, and reasoned manual resolution.
- `src/Pos.Core/Authentication.cs`, `src/Pos.Core/AuthorizedStores.cs`, `src/Pos.Data/SqliteAuthenticationStore.cs` -- view/resolve permissions, migration defaults, service-layer enforcement.
- `src/Pos.App/MauiProgram.cs`, `src/Pos.App/Components/Layout/NavMenu.razor` -- HttpClient/provider/reconciliation DI and permissioned route.
- `tests/Pos.Core.Tests/PaymentProviderReconciliationTests.cs`, `tests/Pos.E2E.Tests/WebViewPaymentReconciliationTests.cs` -- contract/state/idempotency/security and real non-skipped workflow/restart/permission coverage.
- `_bmad-output/feature-matrix.md`, `tests/Pos.E2E.Tests/COVERAGE.md`, `docs/deployment/CONFIGURATION.md`, `docs/user/PAYMENTS-RECONCILIATION.md` -- evidence, setup, fallback, operations, and truthful certification limits.

## Tasks & Acceptance

**Execution:**
- [x] `src/Pos.Core/Payment.cs` -- define SePay configuration, verified evidence and reconciliation model/service contracts; harden exact/terminal-state validation.
- [x] `src/Pos.Data/SePayPaymentProvider.cs` -- implement QR creation plus authenticated polling/HMAC validation with redaction, cancellation semantics, timeout, and deterministic test seams.
- [x] `src/Pos.Data/SqlitePaymentReconciliationStore.cs`, `src/Pos.Data/SqliteOrderStore.cs` -- persist/import/classify evidence and audit resolutions idempotently across restart.
- [x] `src/Pos.Core/Authentication.cs`, `src/Pos.Core/AuthorizedStores.cs`, `src/Pos.Data/SqliteAuthenticationStore.cs`, `src/Pos.App/MauiProgram.cs` -- enforce and wire least privilege.
- [x] `src/Pos.App/Components/Pages/Checkout.razor`, `src/Pos.App/Components/Pages/Settings.razor`, `src/Pos.App/Components/Pages/PaymentReconciliation.razor`, `src/Pos.App/Components/Layout/NavMenu.razor` -- deliver verified/manual/offline checkout and accountant workflow.
- [x] Tests and documentation paths in the Code Map -- cover the matrix, restart, permissions, responsive/a11y states, configuration, fallback, and update the feature matrix.

**Acceptance Criteria:**
- Given valid SePay evidence, when polling or callback ingestion repeats, then exactly one matching attempt becomes provider-confirmed and one paid order can be committed.
- Given invalid, mismatched, duplicate, expired, or unavailable evidence, when checked, then no attempt is falsely paid and the discrepancy is classified with sanitized diagnostics.
- Given a permitted accountant, when reconciling a day, then matched/missing/amount-mismatch/duplicate results and reasoned resolutions persist; unauthorized UI and direct service calls fail.
- Given provider outage or absent credentials, when checking out, then configured offline/manual methods remain available and visibly distinct from verified settlement.
- Given restart after pending/unknown state or reconciliation, when reopened, then the same reference, terminal state, evidence, and audit remain consistent.

## Spec Change Log

## Design Notes

SePay is selected because its official production API v2 supports bearer-authenticated transaction polling by account/date/reference/amount and its webhook documentation specifies HMAC-SHA256 over the timestamp plus raw body. The desktop app will use polling directly; callback ingestion is a secured domain boundary for a separately deployed relay and does not open a public listener. Live merchant certification remains deployment evidence, not a unit/E2E claim.

## Verification

**Commands:**
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore` -- all tests pass with no skips.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore` -- design-system/accessibility contracts pass.
- `dotnet build Pos.slnx -c Release --no-restore` -- zero warnings/errors.
- `POS_RUN_WEBVIEW_E2E=1 dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-build --filter "FullyQualifiedName~WebViewPaymentReconciliationTests" --logger "trx;LogFileName=us25-payment-reconciliation-reviewed.trx"` -- 2 passed / 0 failed / 0 skipped.
- `POS_RUN_WEBVIEW_E2E=1 dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-build --filter "FullyQualifiedName~WebViewQualityTests" --logger "trx;LogFileName=us25-page-quality.trx"` -- 93 passed / 0 failed / 0 skipped across 320/390/1024/1440 widths.
- `TestResults/us25-dynamic-qr-final.trx` -- legacy unknown/manual QR recovery regression passed 1 / 0 / 0 after the provider-funded open-bill commit repair.
- Live SePay merchant settlement and external callback-relay deployment remain explicit onsite certification evidence; deterministic tests do not claim them.

## Suggested Review Order

**Settlement safety**

- Start with verified polling, expiry recovery, and atomic checkout confirmation.
  [`Checkout.razor:409`](../../src/Pos.App/Components/Pages/Checkout.razor#L409)

- Review provider-result invariants, credential validation, and immutable attempt timestamps.
  [`Payment.cs:11`](../../src/Pos.Core/Payment.cs#L11)

- Confirm global attempt indexing and paid-order transaction boundaries.
  [`SqliteOrderStore.cs:533`](../../src/Pos.Data/SqliteOrderStore.cs#L533)

**Provider and callback boundary**

- Inspect SePay authentication, exact matching, bounded polling, and signed callback parsing.
  [`SePayPaymentProvider.cs:27`](../../src/Pos.Data/SePayPaymentProvider.cs#L27)

- Follow callback verification into idempotent provider-confirmed session persistence.
  [`PaymentReconciliation.cs:101`](../../src/Pos.Core/PaymentReconciliation.cs#L101)

- Verify durable evidence survives settlement validation failures without duplicate funding.
  [`SqlitePaymentReconciliationStore.cs:62`](../../src/Pos.Data/SqlitePaymentReconciliationStore.cs#L62)

**Reconciliation and authorization**

- Review date-scoped matching, discrepancy classification, and immutable reconciliation snapshots.
  [`SqlitePaymentReconciliationStore.cs:108`](../../src/Pos.Data/SqlitePaymentReconciliationStore.cs#L108)

- Check reasoned-resolution validation and audit persistence.
  [`SqlitePaymentReconciliationStore.cs:184`](../../src/Pos.Data/SqlitePaymentReconciliationStore.cs#L184)

- Inspect the compact permission-aware accountant workflow.
  [`PaymentReconciliation.razor:1`](../../src/Pos.App/Components/Pages/PaymentReconciliation.razor#L1)

- Confirm production composition wires provider, webhook, and reconciliation services.
  [`MauiProgram.cs:139`](../../src/Pos.App/MauiProgram.cs#L139)

**Evidence and operations**

- Review adapter, callback, authorization, persistence, and accounting regression coverage.
  [`PaymentProviderReconciliationTests.cs:10`](../../tests/Pos.Core.Tests/PaymentProviderReconciliationTests.cs#L10)

- Review real WebView settlement and restart-persistent discrepancy workflows.
  [`WebViewPaymentReconciliationTests.cs:8`](../../tests/Pos.E2E.Tests/WebViewPaymentReconciliationTests.cs#L8)

- Check operational setup and credential-reference constraints.
  [`CONFIGURATION.md:18`](../../docs/deployment/CONFIGURATION.md#L18)

- Confirm final capability status and evidence links.
  [`feature-matrix.md:78`](../feature-matrix.md#L78)
