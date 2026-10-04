# Authoritative checkout session — next implementation slice

2026-10-04. Development/schema 1/protocol 2. Core contract and atomic Data preparation store implemented, **not feature-accepted**. No Client capability activated. Optional HTTPS exposure is the next step; existing tender still rejects saved sessions.

Evidence: preparation + gateway + checkout component **46/46 PASS**, 0 skipped (`checkout-preparation-first.trx`), including 24 preparation cases for exact replay, immutable read-only receipt, CAS/ownership, concurrency, raw settings/policy refusal and rollback. Initialization stage telemetry is non-sensitive (`starting`, bill-save, catalogue-validation, session-open, ready/error); isolated rapid-confirm native **1/1 PASS** (`checkout-initialization-stage.trx`), not a replacement for failed broader runs. Lazy additive `lan_checkout_preparation_commands` ledger is included by normal database backup; no schema-version bump or new customer setting.

## Preparation command

```csharp
LanPrepareCheckoutCommand(Guid CommandId, string BillId, int ExpectedBillRevision,
    string? ExpectedTableId, string? ExpectedTableRevision);
```

No caller cart, total, order code, session, settings, actor or shift. Substitute current bearer actor/name/open shift. Persist exact normalized command and immutable safe result keyed by UUID + actor + shift before returning. Compare full intent before current CAS; changed intent conflicts. Receipt lookup is read-only and never runs initialization, provider calls or interruption recovery. Missing receipt means unresolved, not rejected.

One SQLite transaction validates stored bill/table/area ownership and observed revisions, rejects existing paid order/conflicting session, restores/prices from Server state, creates empty payment session, locks bill, marks table AwaitingPayment, writes audit/workspace hints and original receipt. Reuse internal SqliteOrderStore.SaveSession and OpenBill partial helpers, not sequential public LockAsync/SavePaymentSessionAsync/SetTableStatusAsync calls. SaveSession already advances bill revision; avoid double advancement.

Optional routes: POST `/api/v1/payments/session/prepare` and `/prepare/receipt`, fresh SalesCheckout/open shift/Sales entitlement on both; Tables entitlement derived from stored association (conservative Tables requirement is acceptable temporarily). Never use Server UI AuthSession/Authorized stores for remote bearer operations.

## Projection and durable Client intent

Expose allowlisted method flags, card mode and implemented operation availability, not full PaymentSettings. Never send provider merchant/accounts/API endpoints/secret references/webhook configuration or arbitrary SafeMetadata. Safe session identity/version/status/total/paid/remaining and bill/table revisions; later explicitly selected attempt status/reference/expiry/verification/QR payload only.

Client persists endpoint/pin/actor/shift-bound exact intent before POST. Lost reply/cancellation stays Unknown: original receipt lookup before any resend, no new UUID. Preparation receipt is immutable v1 even after session advancement; separate authorized read/resume returns current version.

## Critical incompatibility found in existing tender

Existing LockAsync locks only bill, creating no PaymentSession and not marking table AwaitingPayment. Existing PayCash/PayCheckout rejects **any saved session** then creates a new paid session. Preparation therefore cannot simply call existing tender afterward.

Next tender command must include expected session ID/version and mutate the same authoritative stored session atomically with order/bill/table/ledger/audit/receipt. Do not remove the old guard without replacing CAS, ownership and exact intent checks. No remote SavePaid(Order, PaymentSession).

## Required subsequent work

- Current cash/tender support excludes options, line notes, combos and adjustments; draft hydration supports assigned options/notes. Upgrade completion policy before claiming parity.
- Combo/customer/pricing/promotion/inventory policies need authoritative hydration and supported settlement. Missing contracts are incompleteness, not approved Client-specific feature omissions.
- Coupons: durable atomic reserve/release/consume; local instance holds are not a remote protocol.
- Deposit: bound booking/permission, authoritative concurrent balance/hold, versioned advance and final liability consumption.
- Provider: pre-POST durable queryable intent, immutable merchant/origin/clientID/credential-generation binding and query-only Unknown recovery. Generic EDC lacks a defined pre-POST lookup protocol.
- Completion: durable canonical order read and separately claimed receipt/invoice/print jobs; distinguish completion from authorized explicit reprint.
- Native E2E: same Server/Client route/controls/actions, invalid/boundary/permissions/shift/licence, actor transition, CAS concurrency, lost reply/restart, downstream audit/report/table/ledger, no Client business SQLite.

Do not switch Client sales/checkout routes until preparation, advancement/tender, release and completion work together and pass applicable native feature coverage.
