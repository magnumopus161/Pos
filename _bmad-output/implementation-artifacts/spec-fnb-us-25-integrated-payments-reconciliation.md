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

**Problem:** QR and card payments have a safe local attempt state machine, but provider verification, protected production credentials and provider-to-POS reconciliation require an explicit boundary. Cashiers otherwise rely on manual confirmation.

**Approach:** Add one production-capable PayOS API v2 QR adapter with administrator-managed Windows DPAPI credentials, verified polling and HMAC callback ingestion, plus a permissioned daily reconciliation workflow. Preserve cash and independent EDC, remove manual QR/local VietQR, and never represent unverified evidence as provider-confirmed payment.

## Boundaries & Constraints

**Always:** Use payOS's documented `x-client-id`/`x-api-key` API and HMAC-SHA256 checksum contract. Sign payment-link creation over the documented five canonical fields and verify response/webhook signatures over alphabetically sorted `data` fields. Accept desktop API/checksum keys only through the built-in-administrator UI after current-password verification; encrypt them with Windows DPAPI `CurrentUser` outside SQLite and persist only fixed, non-editable references plus masked metadata. Desktop environment variables must not override these references. Record actor/time/action audit without secret values. Match the locally known payment-link ID/order code, exact VND integer amount, paid status, valid signature, and unique provider transaction ID before success. Keep provider calls outside SQLite transactions; persist attempt/reconciliation mutations idempotently. Require an open cashier session for checkout and dedicated view/resolve permissions for reconciliation. All new UI uses Shadcn components, compact flat styling, Vietnamese copy, and real WebView E2E.

**Ask First:** Adding another provider, accepting plaintext credentials, hosting a public callback listener/relay, or changing paid orders during manual reconciliation.

**Never:** Claim physical/live merchant certification without merchant evidence; log tokens, webhook secrets, raw sensitive payloads, or account numbers; turn timeout/network/mismatch/duplicate responses into success; regress terminal states; retry an uncertain charge under a new reference; remove existing offline/manual payment paths.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|---------------|----------------------------|----------------|
| Verified poll | One signed PayOS payment link matches reference, amount and paid status | Same attempt becomes provider-confirmed once | Duplicate polling/callback is a no-op |
| Uncertain provider | Timeout, unavailable API, no result before expiry, or restart | Pending becomes Unknown/Expired as appropriate; same reference remains recoverable | No replacement attempt or paid order |
| Invalid evidence | Bad HMAC, unsuccessful callback, wrong payment-link reference/amount, reused transaction ID, or duplicate evidence | Payment remains unpaid; reconciliation classifies the discrepancy | Sanitized reason and auditable evidence only |
| Daily reconciliation | Date/provider contains matched, missing, amount-mismatch, and duplicate records | Stable categorized rows and totals survive restart | Manual resolution requires reason/permission and never silently mutates paid orders |
| Provider down | PayOS unavailable while configured | Cash and independent EDC remain usable; QR and cash+QR fail closed | Clear Vietnamese unavailable guidance with no manual QR confirmation |

</frozen-after-approval>

## Code Map

- `src/Pos.Core/Payment.cs` -- existing provider/session state machine; extend configuration, verification provenance, callback validation, reconciliation contracts, monotonic/idempotent rules.
- `src/Pos.Data/PayOsPaymentProvider.cs` -- new HttpClient adapter for official payment-request create/get/cancel endpoints, exact matching, bounded timeout, protected secret resolver and response/webhook HMAC verifier.
- `src/Pos.Data/SqlitePaymentReconciliationStore.cs` -- new immutable provider evidence, reconciliation snapshots, classifications, unique IDs, and reasoned resolution audit.
- `src/Pos.Data/WindowsProtectedCredentialStore.cs`, `src/Pos.Data/SqlitePaymentConfigurationAuditStore.cs` -- DPAPI-protected desktop secrets plus actor/time/action configuration audit; PayOS fixed references never use environment fallback.
- `src/Pos.Data/SqliteOrderStore.cs` -- payment-session/index persistence and uniqueness anchors; expose safe reconciliation inputs without weakening atomic paid commit.
- `src/Pos.App/Components/Pages/Checkout.razor` -- polling/expiry/recovery UX and explicit provider-verified versus manual confirmation labels.
- `src/Pos.App/Components/Pages/Settings.razor` -- provider selection, Client ID, HTTPS redirect URLs, non-redisplayed password fields, current-administrator-password confirmation, protected-credential status and explicit deletion.
- `src/Pos.App/Components/Pages/PaymentReconciliation.razor` -- new date/provider summary, filters, discrepancy rows, details, and reasoned manual resolution.
- `src/Pos.Core/Authentication.cs`, `src/Pos.Core/AuthorizedStores.cs`, `src/Pos.Data/SqliteAuthenticationStore.cs` -- view/resolve permissions, migration defaults, service-layer enforcement.
- `src/Pos.App/MauiProgram.cs`, `src/Pos.App/Components/Layout/NavMenu.razor` -- HttpClient/provider/reconciliation DI and permissioned route.
- `tests/Pos.Core.Tests/PayOsPaymentProviderTests.cs`, `tests/Pos.Core.Tests/PaymentProviderReconciliationTests.cs`, `tests/Pos.E2E.Tests/WebViewPaymentReconciliationTests.cs` -- contract/state/idempotency/security and real non-skipped workflow/restart/permission coverage.
- `_bmad-output/feature-matrix.md`, `tests/Pos.E2E.Tests/COVERAGE.md`, `docs/deployment/CONFIGURATION.md`, `docs/user/PAYMENTS-RECONCILIATION.md` -- evidence, setup, fallback, operations, and truthful certification limits.

## Tasks & Acceptance

**Execution:**
- [x] `src/Pos.Core/Payment.cs` -- define PayOS configuration, verified evidence and reconciliation model/service contracts; harden exact/terminal-state validation.
- [x] `src/Pos.Data/PayOsPaymentProvider.cs` -- implement QR creation plus authenticated polling/HMAC validation with redaction, cancellation semantics, timeout, and deterministic test seams.
- [x] `src/Pos.Data/SqlitePaymentReconciliationStore.cs`, `src/Pos.Data/SqliteOrderStore.cs` -- persist/import/classify evidence and audit resolutions idempotently across restart.
- [x] `src/Pos.Core/Authentication.cs`, `src/Pos.Core/AuthorizedStores.cs`, `src/Pos.Data/SqliteAuthenticationStore.cs`, `src/Pos.App/MauiProgram.cs` -- enforce and wire least privilege.
- [x] `src/Pos.App/Components/Pages/Checkout.razor`, `src/Pos.App/Components/Pages/Settings.razor`, `src/Pos.App/Components/Pages/PaymentReconciliation.razor`, `src/Pos.App/Components/Layout/NavMenu.razor` -- deliver verified/manual/offline checkout and accountant workflow.
- [x] Tests and documentation paths in the Code Map -- cover the matrix, restart, permissions, responsive/a11y states, configuration, fallback, and update the feature matrix.

**Acceptance Criteria:**
- Given valid PayOS evidence, when polling or callback ingestion repeats, then exactly one matching attempt becomes provider-confirmed and one paid order can be committed.
- Given invalid, mismatched, duplicate, expired, or unavailable evidence, when checked, then no attempt is falsely paid and the discrepancy is classified with sanitized diagnostics.
- Given a permitted accountant, when reconciling a day, then matched/missing/amount-mismatch/duplicate results and reasoned resolutions persist; unauthorized UI and direct service calls fail.
- Given provider outage or absent credentials, when checking out, then configured offline/manual methods remain available and visibly distinct from verified settlement.
- Given restart after pending/unknown state or reconciliation, when reopened, then the same reference, terminal state, evidence, and audit remain consistent.

## Spec Change Log

- 2026-09-20 — Human-requested provider renegotiation: replaced the US-25 SePay payment adapter with PayOS payment links, signed API/webhook data, reference-based reconciliation and PayOS-specific deployment/UAT evidence. US-19 SePay eInvoice remains separate and unchanged.

## Design Notes

PayOS is selected because its official production API v2 supports API-key-authenticated per-order payment-link creation/status lookup and signed webhook data with HMAC-SHA256. The desktop app polls only payment-link references already recorded locally because payOS does not expose the general transaction-list contract used by the previous adapter; callback ingestion is a secured domain boundary for a separately deployed relay and does not open a public listener. Live merchant certification remains deployment evidence, not a unit/E2E claim.

## Verification

**Commands:**
- `TestResults/us25-payos-affected-core-final-20260920.trx` -- affected payment/provider/settings Core selection passed 47 / 0 / 0; the provider/reconciliation subset is 14 / 0 / 0 in `us25-payos-provider-final-20260920.trx`.
- `TestResults/us25-payos-ui-contracts-final-20260920.trx` -- design-system/accessibility contracts passed 34 / 0 / 0.
- `dotnet build src/Pos.App/Pos.App.csproj -c Debug --no-restore` -- zero warnings/errors. Release and complete-suite validation are deferred to the broader release gate.
- `TestResults/us25-payos-downstream-final-20260920.trx` -- real-MAUI payment, dynamic-QR, PayOS reconciliation and payment/settings persistence groups passed 33 / 0 / 0; focused reconciliation also passed 2 / 0 / 0 in `us25-payos-final-20260920.trx`.
- `POS_RUN_WEBVIEW_E2E=1 dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-build --filter "FullyQualifiedName~WebViewQualityTests" --logger "trx;LogFileName=us25-page-quality.trx"` -- 93 passed / 0 failed / 0 skipped across 320/390/1024/1440 widths.
- `TestResults/payos-only-payment-methods-authoritative.trx` -- current PayOS-only payment regression passed 16 / 0 / 0 across method visibility, exact settlement, fail-closed provider outcomes, restart and reconciliation; it supersedes legacy local-VietQR/manual-QR evidence.
- Live PayOS merchant settlement and external callback-relay deployment remain explicit onsite certification evidence; deterministic tests do not claim them.

## Suggested Review Order

**Settlement safety**

- Start with verified polling, expiry recovery, and atomic checkout confirmation.
  [`Checkout.razor:409`](../../src/Pos.App/Components/Pages/Checkout.razor#L409)

- Review provider-result invariants, credential validation, and immutable attempt timestamps.
  [`Payment.cs:11`](../../src/Pos.Core/Payment.cs#L11)

- Confirm global attempt indexing and paid-order transaction boundaries.
  [`SqliteOrderStore.cs:533`](../../src/Pos.Data/SqliteOrderStore.cs#L533)

**Provider and callback boundary**

- Inspect PayOS authentication, request/response signatures, exact matching, bounded polling, and signed callback parsing.
  [`PayOsPaymentProvider.cs:27`](../../src/Pos.Data/PayOsPaymentProvider.cs#L27)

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
