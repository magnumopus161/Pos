# Next slice: merchant-bound Server QR orchestration

Owner Development / Product QA. Development/schema1/protocol2. Reviewed2026-10-03.
**Design handoff only — NOT implemented/accepted; operator QR remains unsupported.**

Current optional settlement/receipt boundary has real HTTPS and native scenario evidence; this is not production create/provider/UI completion. [Current test gate](../../../docs/testing/LAN-QR-SETTLEMENT-E2E.md).

## Concrete constraints found in read-only implementation review

- Existing local provider registry returns no QR provider when new QR creation is disabled; do not reuse this gate for surviving-intent recovery.
- Config normalization clears QrMerchantAccount; ProviderMerchantAccountReference points to checksum-key storage, not a merchant identifier. ProviderBankAccountId currently supplies PayOS x-client-id. Fixed credential reference strings cannot prove that credentials have not changed behind the reference.
- Existing preparations have no immutable provider/merchant/config generation binding. Never query their original reference using a changed merchant, auto-bind legacy rows or rewrite pending/corrupt state.
- Existing synthetic local provider tracks a POSE2E link reference; this does not demonstrate numeric PayOS order-code recovery after lost Create reply.

## Smallest safe implementation sequence

1. Add bounded, non-secret immutable provider/trusted API origin/clientId/configuration-generation binding to preparation, in the same existing preparation transaction before any external POST. Validate expected binding against authoritative settings inside the transaction to close settings-read/preparation race. Missing/invalid/changed binding fails closed; legacy rows stay unmodified and unresolved.
2. Define persisted opaque credential/config generation with atomic protected-secret/settings lifecycle. Do not persist secrets, secret digests or infer generation from fixed storage references. If atomic lifecycle cannot be established, implement only fail-closed foundation and keep production orchestration unregistered.
3. LAN-specific per-operation provider factory reads fresh Server configuration, explicit Create versus Recover purpose. Create requires enabled; Recover allows disabled-new-create but requires exact original valid binding/current protected configuration. Reuse verified PayOS adapter, not a client-supplied provider or amount.
4. Mount bounded create contract only after this slice has complete native E2E. Safe create DTO allowlists outcome/bill/order/total/status and bounded QR payload only for recorded valid Pending state; never serialize full session, credentials or provider metadata. Command stays CommandId/BillId/ExpectedBillRevision.
5. Preserve separation: verified provider observation proves funding, not committed order. Settlement stays explicit and atomic; exact committed receipt remains read-only and independent of enabled-new-create/credential availability. Document original verified settlement policy after merchant configuration changes; never query changed merchant as proof.
6. Later separate operator/UI slice persists endpoint/pin-bound intent before POST, excludes competing cash/EDC/edit/release, recovers original intent after restart and clears only strong authoritative exact outcome. Workspace operator QR capability remains unsupported until that slice passes its own complete E2E.

## Full feature E2E required in designated native test project

- New create/Pending, verified query/Paid funding but no order, explicit settlement and receipt/replay, exactly one downstream order/session/bill/table/audit/event with unchanged cash ledger and no Client SQLite.
- Same command creation replay/concurrency: no second provider POST; changed intent/actor/shift/invalid body cannot mutate or read another receipt.
- Lost provider Create reply after external persistence; restart both sides; query original numeric order code; exactly one Create invocation. Lost LAN create/recover/settlement replies recover same command/reference.
- Network failure before POST, caller cancellation/timeouts/provider unavailable: retain original unresolved intent/reference; no fresh collection, inference, reset or new QR.
- Disabled before creation prevents preparation/provider request; disabled after preparation permits valid same-binding recovery.
- Credential absence/deletion/replacement behind same fixed refs, origin/provider/clientId/generation change, settings race, malformed/legacy-unbound rows: fail closed, no wrong-merchant request or auto-rebinding.
- Invalid signature/unverified success/amount/currency/reference mismatch: no verified funding or order success.
- Fresh original-bearer permission downgrade/revoked staff/session, closed shift, expired licence/missing Sales/Tables on every route.
- Production/Release refuses synthetic flags; unaccepted operator capability stays unsupported.

Synthetic provider must be DEBUG + bootstrap + explicit dedicated flag, isolated disposable profile. Persist numeric order-code/link mapping before simulated lost reply; count every invocation, record safe reference/binding only, restore across restart. Do not use direct store Apply/Settle to claim provider orchestration acceptance. Synthetic ProviderApi evidence does not prove live signatures/merchant integration; actual adapter signature tests, live/physical/Android/signed/manual gates remain independent.

## Handoff and storage impact

No production binding schema/config has been changed by this design. Implementation will need same-change configuration/catalogue + generation administration/rotation + Server backup/update/rollback compatibility docs. Old binaries may not safely interpret pending bound intents; do not promise rollback parity without verification. Keep manual US01/25/33 RETEST REQUIRED until independently confirmed; automated evidence cannot restore manual PASS.
