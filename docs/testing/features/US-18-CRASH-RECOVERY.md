# US-18 — Crash recovery and idempotency

**Capability:** US-18 crash/restart recovery · **Screens:** recovery banner, checkout, open bills · **Applies to:** current
development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12

## How to use this checklist

1. Use a dedicated, backed-up UAT profile/database and disposable data only.
2. Run `US18-01` onwards in order; each case ends with a reconciliation step.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.

## Scope

A cart, an open bill and a payment that survive a process kill, an idempotent commit with bounded retry, and a recovery banner that
never invents or duplicates a paid order.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); a separate UAT profile.
- Two synthetic accounts: one with `SalesAccess`/`SalesCheckout`, one without.
- A way to kill the process (Task Manager) and a sandbox/manual cash tender.

## Test data

| Item | Value |
|---|---|
| Cart | `UAT-18`, two lines, one option, one note |
| Tender | cash first, then a sandbox/manual provider tender |
| Kill point | after cart save, after payment intent, after provider success but before confirmation |

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US18-01 | Happy path | Build the cart, kill the process, restart, reopen the banner and continue to payment. | The cart is restored with the same lines/options/note, the recovery banner explains what happened, and one order results. | RETEST REQUIRED | — |
| US18-02 | Invalid/boundary | Kill during a payment, then start a second sale before resolving the first; also try a recovery of a bill already paid. | The unresolved payment blocks a duplicate settlement; a paid bill refuses recovery; no order is created twice. | RETEST REQUIRED | — |
| US18-03 | Disabled/unavailable | Remove the provider connection (or stop the printer) mid-flow and continue cash-only. | Cash sales still complete; the unavailable path is reported without losing the sale. | RETEST REQUIRED | — |
| US18-04 | Permission denial | Kill as a cashier, then sign in as an account without checkout rights and open the banner. | Recovery of a money-side intent is denied without the permission; the intent stays for the right account. | RETEST REQUIRED | — |
| US18-05 | Restart/offline | Kill with an unresolved intent, restart twice offline. | The intent is preserved, an exact receipt lookup resolves it, the second restart shows the storage cleared and no duplicate order exists. | RETEST REQUIRED | — |
| US18-06 | Failure/retry/recovery | Double-click confirm and retry the commit after a failure. | Bounded retry then a clear result; the database holds one order, one cash movement and one audit chain. | RETEST REQUIRED | — |

## Related impact

- Recovery must be idempotent at the database level, not only in the UI: check the order table, cash ledger, stock movement and audit
  rows after every case.
- A recovered payment never re-opens a paid bill and never rewrites the receipt snapshot.
- LAN intents use the same principle: the Client keeps the pending intent until the Server returns the original result.

## Cleanup

Reconcile every unresolved intent before leaving; never delete a recovery file to make the banner disappear.

## Automated test mapping

- Real app: crash/restart coverage in `tests/Pos.E2E.Tests/Uno/*` (full-app restart, checkout recovery), run with `POS_RUN_UNO_E2E=1`;
  a skipped test is **NOT RUN**.
- Core: idempotent commit, retry policy and recovery-intent contracts in `tests/Pos.Core.Tests` (`CrashRecoveryTests`).

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

Fault injection is simulated (process kill, blocked port); no real power loss, disk-full or network-impairment run has been recorded.
