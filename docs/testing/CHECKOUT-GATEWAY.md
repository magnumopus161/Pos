# Checkout gateway extraction — development gate

Owner: Product QA / application engineering. Date: 2026-10-04. Schema 1, LAN protocol 2. **Not accepted; shared Client checkout remains incomplete.**

## Change and scope

The shared checkout page now delegates session opening/recovery, deposit, provider creation/query, settlement, coupon release and receipt handling to `ICheckoutGateway`. The Local/Server implementation is in-process and component-lifetime; it is not a LAN handler accepting a remote cart. The existing Client prototype is not switched to the shared page.

This extraction does not make the existing multi-step operations one SQLite transaction. It does not add durable checkout command receipts, restart-safe receipt completion, a generic provider creation-intent protocol or exactly-once hardware printing. Those are required before remote activation. Catalogue validation still runs in the page as before; remote commands must hydrate/price from authoritative Server data.

## Evidence and failures

- Initial gateway/component tests: 10/10 passed in `checkout-gateway-unit.trx` before safety-review corrections; historical evidence only.
- First native affected-flow run: 9/21 passed, 12 failed (`checkout-gateway-native.trx`).
- Second native run from a detached worktree: 11/21 passed, 10 failed (`checkout-gateway-native-clean.trx`). HEAD had advanced concurrently; this was not a controlled baseline comparison and cannot attribute failures to other workstreams.
- An isolated empty-cart diagnostic passed 1/1 (`checkout-locator-diagnostic.trx`). Live DOM had the expected search placeholder. Earlier timeout is therefore not proof of a changed/missing locator; no root cause established, no blanket timeout/selector workaround adopted.
- Safety corrections: component-lifetime adapter, fresh stored-session lookup, actor/shift guards across awaits, serialized operations, exact in-instance replay preserving reconciliation warnings, manual EDC confirmation/disabled-method enforcement, pending-QR no-repost, and coupon release tracking retained until success.
- Corrected fast run **61/61 PASS, 0 skipped** (`checkout-gateway-safety-final.trx`), followed by final source/composition/route contracts **91/91 PASS, 0 skipped** (`checkout-gateway-final-contracts.trx`), including 19 gateway cases and three checkout component cases.
- Fresh corrected Server native payment/checkout/QR run **8/15 PASS, 7 FAILED, 0 skipped** (`checkout-gateway-native-safety.trx`, 12m03s). Some failures show committed payment and cleared cart while the checkout surface remains visible; others fail history row assertions or empty-cart/back navigation. Browser logs contain no error/renderer exception. The cause is not established and cannot be attributed to foreign work or hidden by retries. Client gateway and native acceptance remain incomplete.

- Route diagnostic **2/3 PASS, 1 failed** (`checkout-route-diagnostics.trx`): manual card assertion timed out at 5 seconds, but teardown recorded root URL and rendered sales workspace. This proves that particular render arrived after the assertion, not that every failure has the same cause.
- Added bounded destination URL + heading readiness (30 seconds) for the affected sales/history transitions, no fixed sleeps, forced clicks or payment retries. Subsequent native selection **10/15 PASS, 5 FAILED, 0 skipped** (`checkout-gateway-native-readiness.trx`, 17m06s): four failed during checkout initialization with blank order code, one during product-button actionability, before their payment assertions. Still NOT acceptance; no further broad reruns until initialization evidence is analyzed.

## Required regression / manual retest

All previously accepted checkout-dependent cases are **RETEST REQUIRED**, especially US00 session transitions, US01 table payment/cleanup, US02 payment lock/back, US25 cash/card/QR/reconciliation, US33 LAN and US34 route navigation. Do not restore manual PASS from unit tests.

1. Cash exact amount, underpayment denied, overpayment/change; independent EDC reference and explicit confirmation; disabled methods denied through the boundary.
2. Empty cart, stale/unavailable catalogue; coupon hold/release and partial release failure; reservation deposit balance and liability consumed only on paid commit.
3. Same-intent concurrent confirmation, changed-intent replay rejected; one committed order/session and matching history/report/ledger/audit.
4. Actor/logout/new login or shift change while an operation is pending: reject stale completion; do not clear/repopulate the new actor's cart or print another actor's order.
5. QR Pending/Unknown, accepted request with lost/cancelled response, original reference on restart, query-only recovery, no replacement create; split cash/QR allocation matches the verified amount.
6. Table ownership/revision conflict before commit; post-commit cleanup failure keeps paid order and visible reconciliation warning, including repeated confirmation.
7. Receipt/invoice failure after commit: no second collection; explicit recovery/reprint from transaction history; hardware/invoice acceptance remains separate.
8. Two-device shared Server/Client action parity, real pin, no Client business database, permissions/shift/licence denial and network outage. **Not implemented for this slice.**

Retain the original unresolved intent/profile during recovery tests. Cleanup only isolated test data after confirming no pending transaction. Physical drawer/printer, live bank/PayOS, Android, signed-installation, deployment dry-run and independent UAT are not covered by synthetic Windows tests.

## Operator / support / deployment impact

- Operator workflow is intended to remain unchanged. If payment is committed but bill/table/invoice completion fails, check transaction history and reconcile; never collect again merely because printing failed.
- Support must distinguish a durable Paid order from a provider-funded session and from a transport Unknown outcome. Do not advise deleting pending intent or recreating payment.
- Configuration/env/secret/installer keys: **No change introduced by extraction.** Existing flags and pairing rules remain unchanged; no new customer setup.
- Database schema and backup format: **No change.** Existing application data and unresolved transaction records remain required in backups.
- Update: matching rebuilt application and restart required. No separate server or GUI replacement. No new rollback/migration compatibility claim.
- Feature matrix: Local/Server extraction **in development**; LAN Client gateway/protocol **not implemented**; native/manual acceptance **incomplete**.
