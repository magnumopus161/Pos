# Shared sales workflow contract — one UI, two data adapters

Owner: Development / Product QA · Status: **DESIGN (not implemented)** · 2026-10-03
Source requirement: user correction "one source base, built as Server and Client, only the data access differs". Original basis: `SPEC.md:133-142,149,152,190`, `ADR-001-AUTHORITY-AND-CONTRACT.md:60-66`.

## Principle

`OrderScreen`, `OpenBills` and `Checkout` stay single pages. They call role-neutral workflow interfaces. The Server composition binds them to in-process authoritative services; the Client composition binds the same interfaces to pinned HTTPS commands. The page never decides price, total, order code, paid state, table ownership or receipt.

```
OrderScreen / OpenBills / Checkout  (shared Razor)
        │ role-neutral interfaces (Pos.Core)
        ├── Server: in-process adapter ── existing domain services ── SQLite
        └── Client: pinned HTTPS adapter ── same server services ──── SQLite (Server only)
```

## Interfaces to extract (one per page responsibility)

| Interface | Server adapter | Client adapter | Server-side authority |
|---|---|---|---|
| `ISalesCatalogReader` | `LocalLanSalesCatalogReader` ✅ | `LanClientSalesCatalogSource` + read-only stores ✅ | sellable filter, options, combos, VAT, toggles |
| `ISalesBillWorkspace` (save draft → bill, hydrate bill when unchanged) | `OpenBillWorkspace` ✅ | `LanSalesBillWorkspace` ✅ (`POST /api/v1/bills/draft` + `/receipt`, `POST /api/v1/bills/sales-snapshot`) | order code allocation, pricing from IDs, table reservation consumption, revision |
| `ISalesOrderCodeIssuer` | `OrderStoreCodeIssuer` ✅ | `LanClientOrderCodeIssuer` (refuses to mint locally) ✅ | the only authority that may allocate an order code |
| `ICheckoutGateway` (open/recover, deposit, QR, EDC, provider check, commit, complete, release) | `LocalCheckoutGateway` extraction in development, acceptance pending | ❌ not implemented (needs the server commands below) | Required: totals, tender/change, provider binding and atomic settlement; extraction still has post-commit table/drawer effects |
| `ICustomerSalesService`, `IPromotionSalesService`, `IKitchenSalesService`, `ICupLabelService` | existing stores | one query/command each | PII policy, coupon reservation, kitchen routing, printer attached to Server |

Rules for every new command: immutable `CommandId`, observed revision, actor and shift substituted from the bearer (never from the payload), exact-intent receipt route, durable Client intent saved **before** POST, `null`/network failure = Unknown (query the original intent first), `401` clears the bearer only, `403` never clears an intent, request bounded, response redacted, workspace hint appended in the same transaction.

## Draft-bill command (first slice to implement)

`LanSaveDraftBillCommand(CommandId, TableId?, ExpectedTableRevision?, ReservationId?, BillId?, ExpectedBillRevision?, Lines[ProductId|ComboId, Quantity, OptionValueIds, Note, ComboSelections], CustomerId?)`.

* Server rebuilds the cart from catalogue IDs (reuse `SelfOrderCartBuilder.BuildStaffCartAsync` / `LanBillOptionSelectionResolver`), allocates the order code, consumes the matching table reservation in the same transaction and returns `{BillId, OrderCode, Revision, Total, Lines[]}`.
* Takeaway (no table) is allowed only when the Server policy allows it; the current `CreatePlainBillAsync` requires a table and plain lines, so it is **not** sufficient and must not be stretched silently.
* Idempotency: receipt keyed by `CommandId` + actor + shift + normalised payload hash; changed payload with the same ID is `Invalid`.
* Missing command support (discount, loyalty, coupon, price override, deposit, combo etc.) is unfinished implementation, not a product capability difference between Server and Client. Do not activate a reduced Client workflow or claim parity by hiding/disabling these controls specifically on Client. Implement the authoritative contracts and test identical actions before declaring the page migrated. During development the current incomplete routes remain unaccepted; no local fallback or fabricated success.

## Checkout (second slice)

Extract the coordinator now living in `Checkout.razor` (payment session create/recover, table `AwaitingPayment`, coupon reserve/release, `SavePaid`, post-commit table cleanup) into `ISalesCheckoutWorkflow`. Extraction alone is not enough: converge both adapters on the same authoritative handler/policy, and review current separate session/order/table/coupon writes for atomic completion and recovery rather than copying them unchanged. Client implementation = `prepare` (creates/locks, returns authoritative quote and allowed methods) → `pay` (cash/EDC/QR through the server-owned transaction handlers) → `receipt`. Remote `SavePaid(Order, PaymentSession)` is forbidden because it would accept caller-computed totals and provider proof.

**Measured gap (2026-10-03, after the draft/bill-workspace slice):** the shared page is *incrementally session-based* — `Checkout.razor` builds a local `PaymentSession`, mutates it per step (cash, split, deposit, provider attempt) and calls `IOrderStore.SavePaymentSessionAsync` repeatedly before a final `SavePaidAsync(Order, PaymentSession)`. The existing LAN surface is *bill-centric and one-shot*: `/api/v1/bills/lock`, `/api/v1/payments/cash`, `/api/v1/payments/checkout`, `/api/v1/payments/qr/settle` each settle an immutable `BillId` + `ExpectedBillRevision` exactly once and return the authoritative `OrderCode`/`Total`/`Change`. There is no server-authoritative *session* surface (create/recover/advance a session, expose its current state and the methods the server currently allows), so flipping the Client `/checkout` route to the shared page today is impossible without either inventing local session authority or exposing `SavePaid`. Required next slice: `POST /api/v1/payments/session` (+`/receipt`) returning the authoritative session projection and allowed methods, then converge the existing per-method commands behind `ISalesCheckoutWorkflow`; only after that may the LAN client `/` and `/checkout` routes be switched to the shared pages and the parity gate un-`Explicit`ed.

**Status (2026-10-04): extraction in development, NOT accepted.** [CheckoutGateway.cs](../../../src/Pos.Core/CheckoutGateway.cs) defines the application boundary and [LocalCheckoutGateway.cs](../../../src/Pos.App/LocalCheckoutGateway.cs) moves session/provider/settlement/receipt orchestration out of the page. This is not yet a remotely callable authoritative coordinator: it accepts an in-process cart, catalogue validation still runs in the page, table cleanup is post-commit, and durable command/receipt recovery is unfinished. Native regression attempts produced 9/21 and 11/21 passing respectively; neither run is acceptance. Safety review identified identity, concurrency and replay regressions that must be corrected before committing the extraction. Client routes stay unchanged until the Server protocol and Client adapter exist.

What the LAN Client adapter (`LanCheckoutGateway`) still needs from the Server, each as an authoritative, exact-intent, receipt-recoverable command (not a remote `SavePaid`):

| Gateway operation | Server command required | Existing building block |
|---|---|---|
| `OpenAsync` | `POST /api/v1/payments/session` open/recover (+`/receipt`): lock bill, create or recover the session for actor+shift, hold coupons/table, return session projection + capabilities (allowed methods, QR/EDC/split availability) | `/bills/lock`, `PaymentSession` |
| `ApplyDepositAsync` | session-scoped deposit command | `AddSucceededDeposit` |
| `CreateQrAsync` / `CheckProviderAsync` / `CreateEdcAsync` | provider commands executed on the Server with the persisted-before-POST order code | `/payments/qr/recover` is query-only today; creation is not exposed |
| `CommitAsync` | tender intent (allocation only) against the session; Server computes totals/change and commits order+session+bill+table+drawer atomically | `/payments/cash`, `/payments/checkout`, `/payments/qr/settle` |
| `CompleteAsync` | idempotent post-commit receipt/print/invoice trigger on the Server (printer is attached to the Server) | none (`IReceiptCompletionService` is not exposed) |
| `ReleaseAsync` | `/bills/release-payment` plus coupon release | `/bills/release-payment` |

Only after these exist and the Client adapter passes the same native action sequence as the Server may the LAN client `/checkout` route be switched to the shared page.

## Page classification

* **Shared, remote contract needed:** `/`, `/bills`, `/checkout`, `/tables`, `/reservations`, `/kitchen`, `/orders`, `/history`, `/reports/daily`, `/cash-ledger`, `/payment-reconciliation`, `/financial-corrections`, `/close-shift`, `/customers`, `/promotions`, `/pricing`, `/inventory`, `/menu-management`, `/workforce`, `/online-orders`, `/einvoices`.
* **Same source required for all pages:** `/users`, `/settings`, `/self-orders`, `/waiter-devices`, `/support`, `/hardware-support`, `/branch-reports`, `/data-onboarding` and operational backup controls are not automatically Server-only merely because current contracts are missing. User/role administration, imports, reports and host/peripheral operations can use explicit authorised remote commands against the Server; Client-local diagnostics/preferences address the Client device. Keep private keys/provider credentials/SQLite/migration/restore execution on Server and expose safe remote operation/read models rather than local authority. First-server administrator bootstrap (`/setup`) and physical device ownership are genuine lifecycle differences, not permission to create alternate operational pages. Current route denials are transitional incompleteness, not approved final product exclusions.

## Acceptance (applies to each slice)

Real-app `POS_RUN_WEBVIEW_E2E=1` in `tests/Pos.E2E.Tests` against fresh Server **and** Client binaries: same route, same controls, same action sequence (no extra "Gửi đơn"); happy, invalid/boundary, disabled/permission/shift/licence, restart, lost response + exact receipt, stale revision/concurrent writers, no Client `pos.db3`, and downstream order/history/report/table/audit state. Manual US01/25/33 stay RETEST REQUIRED.
