# US-19 — E-invoice issue and management

**Capability:** US-19 e-invoice · **Routes:** **Hóa đơn điện tử** (`/einvoices`) and **Cài đặt → Máy in & HĐĐT** · **Applies to:** current development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12

## How to use this checklist

1. Use a dedicated, backed-up UAT profile/database with a sandbox provider configuration.
2. Run `US19-01` onwards in order.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.

## Scope

Credential setup for the provider, mode (optional/mandatory) and environment (sandbox/production), issuing an invoice for a paid
order, the pending/unknown/error states, re-check with the same tracking reference, and the adjustment/replacement path.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); a separate UAT profile.
- Accounts: one with `Invoices.Issue`, one with `Invoices.Manage`, one without either.
- A sandbox provider account only. Never enter production credentials on a UAT machine.

## Test data

| Item | Value |
|---|---|
| Order | `UAT-19` paid, with synthetic buyer name/tax code |
| Environment | sandbox |
| Mode | `Tùy chọn` first, then `Bắt buộc` |

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US19-01 | Happy path | Enter sandbox credentials, run **Kiểm tra HĐĐT**, open the paid order and issue an invoice. | The check passes and names the environment; the invoice is issued once with a provider reference and a status that is not "pending"; the order shows the issued state. | RETEST REQUIRED | — |
| US19-02 | Invalid/boundary | Try a missing/expired buyer tax code, an empty buyer name, a wrong client_id/secret pair, and an invoice date beyond the allowed window. | Each is refused field-locally or by the provider with a readable reason; no invoice is created. | RETEST REQUIRED | — |
| US19-03 | Disabled/unavailable | Set the mode to `Bắt buộc`, then make the provider unreachable and complete a paid order. | The order is not lost; the failure is reported; the operator cannot claim success; the sale is never blocked after payment. | RETEST REQUIRED | — |
| US19-04 | Permission denial | Sign in without `Invoices.Issue` and try to issue; without `Invoices.Manage` and try to adjust. | Both are refused with the route/action hidden and no provider call. | RETEST REQUIRED | — |
| US19-05 | Restart/offline | Issue, close the app, reopen offline and open **Hóa đơn điện tử**. | The stored invoice, its reference and status are visible; no network is needed to read them. | RETEST REQUIRED | — |
| US19-06 | Failure/retry/recovery | Interrupt during issue to reach the unknown state, then **Kiểm tra lại** the same reference; retry an error state. | The re-check resolves the existing tracking reference and never creates a second invoice; an error retry reuses the reference. | RETEST REQUIRED | — |
| US19-07 | Adjust/replace | With an issued invoice, choose **Điều chỉnh** and then **Thay thế** for a second change. | A provider adjustment/replacement is created, the original stays visible, and no draft is ever deleted to simulate a cancel. | RETEST REQUIRED | — |
| US19-08 | Reconciliation | Open **Hóa đơn điện tử**, match a paid order to its invoice, then reconcile an older paid order at/over the 31-day limit. | Matching works inside the window; an order outside it is refused with a clear message. | RETEST REQUIRED | — |

## Related impact

- A credential change invalidates the previous **Kiểm tra HĐĐT** result: re-check before issuing again.
- Credentials are encrypted with Windows DPAPI for the running user and never displayed again; the database keeps only a non-secret
  reference.
- A reversed order needs the provider adjustment path, never a rewritten invoice; bank/EDC refunds stay outside the POS.

## Cleanup

Cancel only with the provider's adjustment/replacement flow, delete the sandbox credentials, and return the mode to its previous
value.

## Automated test mapping

- Real app: issue/unknown/re-check and reconciliation cases with a synthetic provider, run with `POS_RUN_UNO_E2E=1`; a skipped test is
  **NOT RUN**.
- Core: credential store, reference tracking, state machine and the 31-day window in `tests/Pos.Core.Tests` (`EInvoiceTests`).

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No live production provider run and no tax-authority certification have been recorded; provider behaviour under real latency and
outages stays unverified.
