# LAN provider status refresh — RETEST REQUIRED

Owner: payment/LAN workstream. Updated 2026-10-07. Applies to the current shared-checkout source; native execution evidence pending the parent-managed build/test queue. Previous QR/split/EDC acceptance is not current evidence.

## Contract and safety

`POST /api/v1/payments/qr/session/status` observes an existing QR or integrated EDC request on the Server. Identity-only command: command id, bill id/revision, session id/version and provider kind. The Server checks authenticated checkout/table permission, bound actor + shift, locked bill, exact stored creation intent/provider reference/amount and session CAS both before and after querying its own configured adapter. Verified provider evidence funds only the provider line. It does not create/recharge, settle an order, add cash, open a drawer or write cash-sale audit.

`POST /api/v1/payments/qr/session/status/receipt` is exact, read-only observation recovery. The existing creation receipt also remains read-only. Neither receipt route calls a provider. A repeated observation command returns its immutable receipt without another query. A new observation command can check again while payment remains pending.

The Client retains the bound creation intent after a successful create or receipt recovery until explicit settlement. A status outage must not hide a QR already proven by the creation receipt: show the recovered payload and the recovered pending state, never claim payment. Restart/lost-status-reply recovery reads the creation receipt's current Server session before forming a new CAS-bound observation; it never creates a second QR. A creation with no provider reference remains unresolved, with its intent retained, not a failed charge or permission to retry a new charge.

A fully funded QR returns Paid. Cash + QR returns PartiallyPaid with the exact cash remaining and succeeded provider line. Only explicit settlement may add that exact cash allocation and commit the order. Integrated EDC uses the same status path with the terminal kind and bound terminal adapter, not PayOS.

## Operator / trainer

- Create the QR once; the guest scans the code that is already shown. Press check so the server compares the transaction.
- If the connection drops during a check, keep the code you created; never re-collect the QR part and never mint another code to replace an unclear transaction.
- After a restart, reopen the same bill/shift and check again; the server returns the saved state before reconciling.
- Split tender: collect only the allocated cash after the server confirms the QR part, then verify the total and the remainder before confirming payment.
- With no confirmation evidence, the bill is not paid. Contact an administrator/support to reconcile when the creation intent has no provider reference yet.

## Required retest scenarios

1. Happy QR: create pending, scan/pay, check -> Paid while bill remains locked, no order/cash movement; explicit confirm writes one order.
2. Split: provider confirms only QR amount -> PartiallyPaid, exact cash remaining; shared UI enables exact cash confirm; explicit settlement writes one combined order and cash-sale movement only once.
3. Integrated EDC: pending terminal create -> status observes bound terminal; already-final funding returns without charging again.
4. Invalid command/version/kind/reference/amount/unverified success: refuse without funding, order or cash audit. Malformed command is 400; stale session/bill is 409; refusal bodies contain no session/payload.
5. Anonymous/no checkout permission/no open shift/table permission denial: no provider request, no receipt/session mutation.
6. Provider missing/unavailable: Unknown/503, no payment claim. Existing receipt QR stays visible and pending; repeat can recover once provider returns.
7. Lost create reply with recorded reference: receipt recovers payload; live observation upgrades payment without another create. If no reference was recorded, retain unknown intent and support reconciliation.
8. Lost status reply/restart: receipt replay and creation-receipt current session recover, never create/recharge. Changed actor/shift/server binding remains support-blocked.
9. Concurrency: change bill/session during provider wait -> CAS refuses stale observation. Repeated command receipt does not query twice after recording; final observation cannot change immutable funding.
10. Downstream: status alone leaves order count, cash ledger, paid-bill state, drawer and sales reporting unchanged. Cleanup only isolated fixtures; never delete an unresolved production payment intent.

## Configuration / deployment / support impact

No new setting, secret, environment variable or provider portal option. Existing Server provider selection and restart requirement remain unchanged. New SQLite status-receipt table is created lazily on the first valid status operation; receipt reads do not initialise storage. Backup includes this table. Rollback to earlier source loses live-refresh capability but does not justify recharging or deleting creation intents. No installer/data-path/uninstall-policy change. Provider/hardware UAT and a second-person deployment rehearsal remain required.

Required automated filters: `FullyQualifiedName~LanSessionQrStatusTests|FullyQualifiedName~LanServerHostSessionQrTests|FullyQualifiedName~LanCheckoutGatewayClientTests|FullyQualifiedName~LanSessionQrSettlementTests|FullyQualifiedName~LanSessionQrTests`. Parent owns native QR/split/EDC E2E and evidence; these source tests alone do not complete the feature.
