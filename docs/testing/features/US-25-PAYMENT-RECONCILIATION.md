# US-25 — Integrated payments and reconciliation

**Capability:** US-25 integrated payments and reconciliation · **Applies to:** current development build (`src/Pos.Uno`) ·
**Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12

> Manual UAT guide for **Đối soát thanh toán** (`/payment-reconciliation`) and the checkout tender flow. Use synthetic or
> sandbox credentials only. Automated passes do not replace manual confirmation, and no case here approves live bank,
> installed-package or physical-device behaviour.

## How to use this checklist

1. Fill in the run header; use a dedicated, backed-up UAT database/profile.
2. Run `US25-01` onwards in order; never skip a precondition or the cleanup.
3. Each case accepts exactly one status: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.
4. Record evidence or the issue on the case line itself.

| App version/commit | Database/profile | Tester | Date/time |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Scope

Checkout tenders (cash, card, QR, combined cash+QR) and their reconciliation on **Đối soát thanh toán**. Out of scope:
changing permissions or defaults, real merchant data, and any GA claim. The single configuration reference is
[`../../deployment/CONFIGURATION.md`](../../deployment/CONFIGURATION.md).

Current defaults that shape the cases: cash **on**, card **on**, QR **off**, combined cash+QR **off** (also gated by the
`POS_SPLIT_CASH_QR_ENABLED` switch), auto-open drawer **off**. A manual card sale needs the approval reference and the
"confirmed" checkbox.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md), with a separate, backed-up
  test profile/database.
- Two synthetic accounts: the built-in administrator, and a custom role holding settings/reconciliation rights but not the
  built-in administrator role. Open a shift if the screen requires one.
- PayOS desktop credentials, when a case needs them, are typed into the password field and confirmed with the current
  administrator password. Never create PayOS environment variables for the desktop app; use approved sandbox/test
  credentials only.
- Enable or disable exactly the module a case names. Provider/device cases use sandbox, preview, loopback or an approved
  test device only.
- Record app version, schema, commit and start time. Never capture secrets, real phone/e-mail or internal endpoints.

## Test data

Minimal synthetic data: a `UAT-25` order for cash and for the provider sandbox, plus a duplicate provider callback. Before
starting, record the baseline of orders, cash, stock, loyalty, invoices and audit rows so each case can be compared
afterwards.

## Cases

| ID | Group | What is checked | Pass condition | Status | Evidence / issue |
|---|---|---|---|---|---|
| US25-01 | Happy path | Open checkout with the provider sandbox, prepare the `UAT-25` order, run the full happy path, then refresh/reopen the record. | PayOS verifies signature, reference and amount; the POS commits **once** by itself when a full-amount QR is verified; cash, independent card and combined still need an explicit confirmation. Order, reconciliation and history agree; a save/print failure keeps the reference for recovery. | RETEST REQUIRED | Owner confirmed the auto-commit QR path on an installed build on 2026-09-25 (user statement, no TRX). Later store/checkout changes make the current build a retest target. |
| US25-02 | Invalid/boundary | Missing each PayOS key, wrong administrator password, provider returning wrong amount/reference, reconciliation without a reason, non-HTTPS API host, non-integer VND. | Field-local error or clear alert; no credential, order or partial payment audit is written. | RETEST REQUIRED | Core boundary group 59/59 and WebView payment/QR 10/10 on the 2026-09-25 candidate; historical after later changes. |
| US25-03 | Disabled/unavailable | Turn QR off / leave credentials empty, confirm the QR and combined tenders disappear; create a pending QR, then block HTTPS for the POS process only and retry. | No fake confirmation; the order stays unpaid and the local screen stays usable; network errors are reported safely. | RETEST REQUIRED | WebView payment/QR 10/10 plus disabled-settings pass on 2026-09-25; the blocked-HTTPS restart case is automated. |
| US25-04 | Permission denial | Sign in with an account without the write rights from Prerequisites; check navigation, direct URL and any cached submit button. | Link/action hidden or `Access denied`; no sensitive read or write, no audit mutation. | PASS (AUTOMATED) | `/payment-reconciliation` cashier denial 1/1 in `us25-04-permission-current.trx` (2026-09-25); automated only. |
| US25-05 | Restart/offline | Create a pending QR, restart the POS with HTTPS blocked, confirm the same reference is not paid, check the local order, then restart with the provider reachable and retry the same reference. | Pending/unknown never becomes paid on its own; a retry after restart produces exactly one order and one history row. | RETEST REQUIRED | Automated blocked-HTTPS + native restart + same-reference auto-commit passed 10/10 on 2026-09-25; physical outage not tested. |
| US25-06 | Failure/retry/recovery | Retry the same reference after unavailable/restart, refresh the provider twice, send duplicate evidence, then check audit after restart. Version/revision is not an edit operation on a paid order from this screen. | Exactly one order, one settlement and one reconciliation row; the audit reason is preserved and no paid order is rewritten. | RETEST REQUIRED | Automatic exactly-once, duplicate-evidence, audit and restart group 7/7 plus QR recovery 10/10 on 2026-09-25. |

## Mandatory execution details

- **Screens/routes:** checkout, the provider sandbox, `/history`, **Đối soát thanh toán** (`/payment-reconciliation`).
- **Happy path:** create one QR and wait for a full-amount verification; the POS must save the order **without** pressing a
  confirm button. Check exactly one order in history/reconciliation and in the report, refresh, reopen the record.
- **Invalid/boundary:** missing API key, missing checksum key, missing/wrong administrator password, a custom settings role
  trying to save or clear credentials, a non-HTTPS API host, provider amount/reference mismatch. Non-integer VND is
  rejected in Core (there is no UI field for it).
- **Disabled/unavailable:** turn the toggle off or use a sandbox timeout. Never record a network/provider failure as a
  success.
- **Permission denial:** check the navigation link, the direct URL and a submit action. Expect `Access denied`/hidden
  action and no mutation or fake audit.
- **Restart/offline:** close the app completely while a QR is pending/unknown, reopen the same database/profile and return
  to checkout. Expect the same reference to be recovered, no new attempt or order, and success only from valid PAID proof.
- **Failure/retry/recovery:** double-click submit or retry the same data/key after a safe failure. Expect idempotency: no
  duplicate record, ledger row, order, ticket or export.
- **Downstream comparison:** idempotency key, unknown never paid automatically, settlement/report consistent with the
  provider, duplicates never double cash or orders. Any mismatch in receipt/report/audit/cash/stock/loyalty/invoice is a
  `FAIL`: keep redacted evidence and stop the remaining cases.

## Related impact

- Cash ledger, close-shift reconciliation and the payment report must agree with the provider settlement; a QR sale adds
  no cash-ledger movement.
- History and audit rows name the actor, the shift and the reference; a retry never rewrites a paid order.
- Receipt/reprint reads the stored settlement, so a provider outage after settlement cannot lose the sale.

## Cleanup

Close or cancel the synthetic records through their normal lifecycle; never delete immutable ledger rows. Restore the
toggles/provider test state, delete temporary previews/exports after keeping evidence, verify database integrity and close
the test shift. Do not restore over a database that still holds a pending/unknown payment.

## Automated test mapping

- Real app: `tests/Pos.E2E.Tests/Uno/*` (checkout/tender and reconciliation groups), run with `POS_RUN_UNO_E2E=1`. Unset
  skips the suite, and a skipped test is **NOT RUN**.
- Core: provider signature, amount and reconciliation contracts in `tests/Pos.Core.Tests`.
- Blocking outbound HTTPS with a loopback proxy is **not** a physical network outage, and a synthetic provider is **not** a
  bank. Independent bank certification, a signed installed package and deployment sign-off stay **NOT RUN**.

## Live PayOS smoke (supervised, optional)

- Use only a test merchant profile and test bank account approved by the merchant owner. Never share client id, API or
  checksum keys in chat or artifacts. The separate live runner needs all three credentials in the secret store plus an
  explicit opt-in, and checks the amount (for example `2.160 ₫`) before any transfer.
- Create exactly **one** QR, stop at the screen, then have the operator scan and transfer the exact amount. Record the
  time and a partially masked reference; never record names, accounts or unredacted bank screenshots.
- Do not transfer again while the screen says pending/unknown/signature error. Compare the PayOS dashboard and the bank
  statement first, then press **Kiểm tra lại** only.
- After the payer confirms, wait for the signed PAID result: the POS commits the full-QR order by itself. Check
  order/history/reconciliation for the same amount and reference, then restart and confirm persistence. If the provider
  cannot be verified, stop, keep the bill/reference and escalate for reconciliation — never mark the run `PASS`.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

Approver: ____ · Issue/limitation: ____ · Signature: ____

## Change history (condensed)

| Date | Change | Effect on this guide |
|---|---|---|
| 2026-10-04 | Checkout orchestration moved out of the shared page (session/provider/payment/receipt) | Retest every case, especially unknown/restart and concurrent confirmation |
| 2026-10-03 | Asynchronous route admission binds to the captured route; catalog stops serving cached data after logout; unimplemented payment settings reject instead of enabling defaults | Retest denied navigation, deep links, payment settings and downstream reports |
| 2026-09-30 | LAN cash-only payment for locked bills, plus LAN workspace writer/refetch changes | LAN cash/reconciliation expectations changed; local history does not prove LAN cash |
| 2026-09-27 | Table status after payment, occupancy conflict on checkout, payment code on a table | Retest pending→paid, table status and reprint/audit |
| 2026-09-24/25 | Split cash+QR flag, automatic single QR creation, simpler checkout copy, PayOS signature canonicalisation for Vietnamese bank names | Retest QR creation/recovery, signature handling and credential hygiene |
| 2026-09-25 | Owner-confirmed auto-commit QR on an installed build | US25-01 historical PASS for that build only |

## Known limitations

No independent clean-machine dry-run, live bank certification, signed installed package, physical network outage or
Android pass has been recorded. The desktop app polls PayOS over HTTPS; it does not expose an inbound webhook (that
belongs to the separate licence portal). After the 2026-12-12 rewrite, no case in this guide has been re-executed against
the current build.
