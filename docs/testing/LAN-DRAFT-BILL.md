# LAN authoritative draft creation — development gate

Owner: Development / Product QA · 2026-10-03 · Schema 1 / protocol 2 · **INCOMPLETE / RETEST REQUIRED**

## Implemented boundary

[Typed command](../../src/Pos.Core/LanDraftBill.cs), [transactional store](../../src/Pos.Data/SqliteOpenBillStore.LanDraft.cs), [pinned transport](../../src/Pos.Core/LanPinnedClient.cs), [secure pending intent](../../src/Pos.App/ConfiguredLanClient.Draft.cs).

`POST /api/v1/bills/draft` accepts only immutable UUID + product IDs, quantities, group/value option IDs and notes. Dine-in additionally requires actor/shift-owned reservation and observed table revision; takeaway has no table. Server supplies actor/shift from the current bearer, checks permissions/licence/open shift on create AND receipt, resolves current prices/options/VAT, and atomically writes bill/code/audit/journals/reservation consumption/exact receipt. No paid order is created.

`POST /api/v1/bills/draft/receipt` looks up the full original intent for the same actor/shift. Missing receipt or transport failure remains **Unknown**; never regenerate an ID or assume failure. Replay preserves original totals even after catalog changes. Caller totals, provider proof, customer identity and arbitrary CartJson are not accepted.

Secure draft storage is endpoint/pin/actor/shift-bound and saved before an eventual UI POST. Invalid/mismatched storage blocks overwriting; list equality is structural serialized intent, not record reference equality.

## Common bill-save boundary (new, partially wired)

`ISalesBillWorkspace` is now the single save boundary used by the shared `OrderScreen`, `OpenBills` and `Checkout` pages. The authoritative Server registers `OpenBillWorkspace`; the LAN client registers [LanSalesBillWorkspace](../../src/Pos.Core/LanSalesBillWorkspace.cs), which persists the exact intent, recovers an existing receipt by lookup only, hydrates the committed bill from the server projection `POST /api/v1/bills/sales-snapshot`, and only then acknowledges the intent. The client cart is replaced by the server's prices, option labels and VAT; no local price, code, total or bill is ever manufactured. `ISalesOrderCodeIssuer` replaces the page's direct `IOrderStore` dependency so the same sales page composes on both roles; a LAN client's issuer deliberately refuses to mint a code.

`LanSalesBillSnapshot` is a purpose-bound projection: it refuses combo, customer, reservation, discount/adjustment, applied pricing/service-charge, non-`*` branch, non-counter source and any non-takeaway/dine-in channel, so an unsupported cart fails closed instead of being persisted with the wrong total. Editing an existing bill beyond "unchanged" is not implemented and is refused rather than silently overwritten.

## Deliberate unfinished scope

The bounded command creates NEW bills only. Combo/customer/discount/loyalty/deposit/full contextual pricing/promotions/inventory workflows still need authoritative commands. Existing configured pricing/promotion/inventory policies fail closed rather than silently accepting wrong totals. These missing contracts are not approved Client-only product limitations. Checkout orchestration remains pending, so the LAN client still routes `/` to the Client-only `LanClientSales` prototype: the shared-page parity gate stays `Explicit` and must not be presented as satisfied. `OrderScreen` is now role-neutral, and the remaining blocker for the shared `/` route is the checkout workflow.

## Current automated evidence

- Store cases: **18/18** via App linked runner; Core runner aborted before tests with Win32 access denied. [TRX](../../tests/Pos.App.Tests/TestResults/lan-draft-linked.trx).
- Common bill-save boundary cases (persist-before-POST, server-price hydration, restart recovery by lookup only, cart-change refusal, tracked-bill no-POST, unsupported-context fail-closed, table reservation ownership, snapshot tamper rejection, no PII/raw-cart JSON): **17/17**. [TRX](../../tests/Pos.App.Tests/TestResults/lan-bill-workspace4.trx).
- Full App suite after registering the new role-neutral contracts in the test compositions: **451/451 PASS**. [TRX](../../tests/Pos.App.Tests/TestResults/shared-workspace-full4.trx).
- `src/Pos.App` builds with 0 warnings/0 errors for both `-p:PosDeploymentRole=LanClient` and `=LanServer`.
- **Current native draft protocol rerun: 18/18 PASS, 0 skipped**, `POS_RUN_WEBVIEW_E2E=1`, against the currently published Server/Client pair in `artifacts/qr_settlement_e2e` (18 m 23 s). [TRX](../../tests/Pos.E2E.Tests/TestResults/lan-draft-current-complete.trx). SHA-256 checks before/after the run confirmed **0 changed files across 1,294 published files**; [fingerprints](../../artifacts/qr_runtime_diagnostic/draft-current-before.json), [stability result](../../artifacts/qr_runtime_diagnostic/draft-current-stability.json). This proves the draft protocol on these binaries, **not** shared-page/checkout parity or the new sales-snapshot route. Separate newly published directories had inherited Low-integrity EXE labels, while the previously authorized pair has Medium labels; startup crashes on those new paths are not evidence of a source/publish regression. No security labels were changed on the new paths. Shared workspace hydration, parity and checkout native scenarios remain required.
- Focused store + HTTPS draft/catalog + route inventory + QR guard selection: **32/32**. [TRX](../../tests/Pos.App.Tests/TestResults/lan-draft-routes.trx).
- Full App suite after fixing three test defects (stale tables probe route, obsolete group-order input, bUnit click/lookup races): **389/389 PASS**. [TRX](../../tests/Pos.App.Tests/TestResults/draft-final-full-app.trx). Earlier 336/340 and 359/361 runs are superseded; the private-note assertion was updated because saved-line note editing intentionally exposes notes to the freshly authorised Sales actor.
- [Native boundary scenarios](../../tests/Pos.E2E.Tests/WebViewLanTwoDeviceTests.Draft.cs) on fresh immutable LanServer + LanClient builds (`POS_RUN_WEBVIEW_E2E=1`, both real WebViews running): first run [17/18 PASS](../../tests/Pos.E2E.Tests/TestResults/lan-draft-native-temp.trx) — the one failure was a 30 s WebView startup timeout before any scenario logic; the rerun of that group is [4/4 PASS](../../tests/Pos.E2E.Tests/TestResults/lan-draft-native-invalid-rerun.trx). An earlier 0/18 attempt failed only because the Playwright driver (Low-integrity label) could not create its temp directory; evidence is `mkdtemp EPERM`, resolved by pointing process-local TEMP/TMP at the workspace, no security change. These exercise pinned commands against the real processes: takeaway/dine-in apply/replay/restart, invalid input, exact-intent change, concurrency, auth/permission/shift/licence denial. They are **not shared-page parity** evidence, and the discarded-response scenario is not a real dropped network reply.
- Component library `Unpoly.Blazor.Shadcn` fetched at the start of this continuation: already at `7e1d06c`, no pointer change.
- Prior 31/31 QR/cash/EDC prototype results are historical after current shell/session/settings impact.

## Manual and downstream acceptance (not run)

1. On matched fresh immutable builds, repeat the same sales controls/action sequence on Server and Client without an extra send-order step; options/defaults/notes/tax/quantity agree.
2. Takeaway and owned dine-in drafts: Server code and quote, one bill/audit/receipt/workspace event; reservation consumed exactly once. Creation is not payment/report revenue.
3. Invalid quantity/note/options/unavailable item/category and unsupported policies: no partial bill, table consumption or receipt. Check field-local UI validation where identifiable.
4. Anonymous/revoked/inactive/reduced permission/closed shift/expired or missing paid module: create and receipt both denied; keep existing pending intent intact.
5. Restart both processes, preserve certificate/pin and original intent, verify exact receipt. Changed payload under same UUID and wrong actor/shift/server/pin cannot recover as another operation.
6. Concurrent exact duplicate commits once; competing table writers have one winner and no partial state. Genuine lost reply must retain original intent and recover without duplicate POST ID/payment.
7. Client has no business SQLite. Complete actual checkout before checking one paid order/payment session/cash movement/history/report/table-cleaning outcome.
8. Cleanup only synthetic fixtures after reconciling pending commands; never reset a customer profile or delete receipts to make tests pass.

## Deployment/support impact

New additive Server `lan_draft_bill_commands` table, no schema version bump. Backup entire database including receipts/reservations/audit/journals; preserve Client SecureStorage separately. Matching role binaries restart together. No new customer port/provider/config/installer/secret/TLS setting; backup archive format unchanged. Support must retain original actor/shift-bound intent through Unknown, never create replacement IDs. Physical two-device/Android/signed packages/restore rehearsal/provider/hardware/manual UAT remain unverified.
