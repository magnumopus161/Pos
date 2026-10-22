# Checkout gateway extraction — development gate

Owner: Product QA / application engineering. Date: 2026-10-04. Schema 1, LAN protocol 2. **Not accepted; shared Client checkout remains incomplete.**

## Change and scope

The shared checkout page now delegates session opening/recovery, deposit, provider creation/query, settlement, coupon release and receipt handling to `ICheckoutGateway`. The Local/Server implementation is in-process and component-lifetime; it is not a LAN handler accepting a remote cart. The Client adapter now implements the bounded prepare/settle HTTPS slice with durable intents, but the existing Client route/prototype is still not switched to the shared page.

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

## Preparation foundation increment (not activated)

Core command and atomic Data preparation store now implemented with 24 focused preparation cases; combined preparation/gateway/component **46/46 PASS**, zero skipped (`checkout-preparation-first.trx`). Receipt reads never initialize database, original receipt remains immutable after release/settings change, and failed receipt insertion rolls session/bill/table/audit/journal back. Existing tender rejects saved sessions and has not been relaxed. HTTP/Client/native preparation acceptance pending.

> **2026-10-07 capability contract — the two projections are NOT the same, and tests keep getting this wrong:** the **stored receipt** is the configuration-only projection and keeps every `CanAdvanceCash`/`CanAdvanceCard`/`CanCreateQr`/`CanComplete` flag **false**. The **live 200 answer** from `POST /api/v1/payments/session/prepare` (and from `/prepare/receipt`, which reads the immutable receipt and then stamps the same live projection) advertises the operations the Server can actually perform *right now*: `CanAdvanceCash` follows the shop settings, `CanAdvanceCard` equals `CardEnabled`, `CanCreateQr` requires a mounted QR adapter, `CanComplete` is true. Asserting `Can*=false` against a 200 response is therefore a stale expectation, not a security finding — it caused ten `LanCheckoutPreparation` E2E failures and two App-suite failures until corrected. The immutability invariant is asserted against the stored row, which is where it belongs.

Checkout initialization now exposes a non-sensitive stage attribute to distinguish bill save, catalogue read, session open, ready and failed states. Bunit ready stage asserted. One isolated rapid-confirm native case passed (`checkout-initialization-stage.trx`); this does not resolve the previous 15-case failures or prove a root cause.

2026-10-04 follow-up: a focused promotion/coupon WebView flow exposed a real early-back race. The page heading rendered before gateway initialization; pressing **Quay lại bán hàng** at that point called release on an unopened component-scoped gateway (`actorCaptured=false`, `shiftCaptured=false`) and left checkout on-screen. The back control is now disabled until the session reaches `ready` (or initialization fails), and a failed pre-open initialization returns directly to Sales without attempting a release. The E2E explicitly waits for the existing `data-checkout-stage=ready` marker before the back-and-reopen assertions. Affected focused WebView group: **9/9 PASS, 0 skipped** (`promotion-nav-checkout-e2e-final.trx`); App fast suite: **80/80 PASS** (`nav-checkout-promotions-fast.trx`). This is not full checkout acceptance; all manual retests below remain required. Subsequent clean expanded mobile+promotion run: **36/39 PASS, 3 FAILED**, `nav-promotions-clean-native-final.trx`; one failure was the Sales return assertion after paying the coupon/loyalty refund setup. Two others were Pricing heading and coupon editor readiness. No cause yet established for these three; the focused 9/9 must not be presented as full acceptance. Final targeted component/identity/design suite **124/124 PASS**, `nav-promotions-final-contracts2.trx`, includes deterministic Back-disabled-during-initialization coverage.

Deployment change for this increment: additive lazy `lan_checkout_preparation_commands` receipt table (not a schema-version bump); normal database backup includes it, backup format unchanged. Do not delete its receipts or prepared payment sessions during recovery/rollback. Reconcile locks and intents before using older binaries. Operator/support: no new visible workflow or setting; preparation/funding never proves a committed paid order. Feature matrix remains Local extraction in development, LAN preparation foundation tested only, Client workflow not activated.

### HTTPS exposure of preparation (optional routes, no Client activation)

`POST /api/v1/payments/session/prepare` and `/prepare/receipt` are registered on the LAN Server when the raw `SqliteOpenBillStore` is supplied (501 otherwise). Auth-first on every call: SalesCheckout + open shift + Sales/Tables licence + CanStartSale; actor, name and shift come only from the bearer. 503 on authorization/store outage without leakage; exact receipt lookup returns 404 for missing **and** changed-intent (unresolved, never inferred), POST changed intent returns 409. Real pinned-HTTPS App tests 15/15 plus preparation 24, route-contract and role tests: **69/69 PASS, 0 skipped** (`checkout-preparation-https.trx`). Native two-process coverage and Client adapter are pending; existing tender still rejects prepared sessions. No new config/env/installer setting.

### Prepared-session settlement and Client adapter (not activated in the shared UI)

`LanSettlePreparedCheckoutCommand` + `ILanPreparedSettlementStore` (Core) settle a **prepared** session through `SqliteOrderStore` in one transaction (order, stored session Paid, bill Paid, table NeedsCleaning, cash ledger, inventory/loyalty/coupon/deposit side effects, audit/journal, exact receipt). Preconditions: same actor+shift, `AwaitingPayment`, expected version, snapshot key and total equal, no lines, bill `PaymentInProgress` at expected revision, strict payment settings (independent EDC only, explicit confirmation + non-blank reference). Existing `PayCash/PayCheckout` remain unchanged and still reject saved sessions. Receipt uses the shared `lan_cash_payment_commands` ledger with a `prepared-settle.v1:` intent prefix.

Optional authenticated `POST /api/v1/payments/session/settle` and `/settle/receipt` now expose the typed operation for pinned HTTPS; errors are outcome-only (no bill identity/revision projection). `LanPinnedClient` validates status, bounded response shape, command identity, bearer continuity and exact receipt. `LanCheckoutGateway` has the Client-side adapter and durable prepare/settle intents, but **the shared Client UI route is not activated**. Corrections after WIP `ec5c928`: two integration tests now use the authoritative opened order code; the 403 recovery fixture reopens its existing session row instead of inserting a duplicate primary key; conflict outcomes no longer leak bill fields and pass strict client validation. Re-run focused App set: **155/155 PASS, 0 skipped** (`lan-checkout-regression-fixed.trx`). The new native two-device preparation tests are authored but not yet run. Limits: only a fresh empty session is settleable (no QR/deposit/coupon/partial/provider attempt), integrated EDC never, table audit text still says "LAN cash"; shared Client navigation and native acceptance remain pending.

### Native checkout run with stage telemetry

`checkout-native-stage-run.trx`: **14/15 PASS, 1 FAILED**, 0 skipped (13m30s). The remaining failure waited 5s for the empty-orders state after `/orders` navigation (route reached, asynchronous list not yet rendered). The assertion now waits up to 30s for the Orders heading and the empty state (still fails if an order exists). Rerun pending; earlier 8/15 and 10/15 runs remain historical, not acceptance.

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
- Feature matrix: Local/Server extraction **in development**; LAN Client prepare/settle adapter + HTTPS protocol **implemented but not activated in shared UI**; native two-device E2E and manual acceptance **incomplete**.
