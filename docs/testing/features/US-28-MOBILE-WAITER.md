# US-28 — Mobile waiter over the LAN

**Capability:** US-28 waiter device pairing and ordering · **Routes:** staff admin **Thiết bị phục vụ** (`/waiter-devices`) and the
device client `/waiter` · **Applies to:** current development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA ·
**Last verified:** 2026-12-12

> A paired phone or tablet on the shop LAN can open a table bill, add options and notes and save the bill. Counter sales continue
> locally when the device network fails.

## How to use this checklist

1. Use a dedicated, backed-up UAT profile/database.
2. Run `US28-01` onwards in order.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.

| App version/commit | Database/profile | Tester | Date/time |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Scope

Pairing, the device client workflow, revocation, permissions, restart behaviour and recovery of an unknown save. HTTPS and
settings live in [`../../deployment/CONFIGURATION.md`](../../deployment/CONFIGURATION.md).

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); a phone on the same private LAN.
- Two synthetic accounts: one with `WaiterAccess` + `SalesAccess` (+ `SettingsManage` for the admin page), one without.
- The waiter surface is enabled automatically; only use HTTP on a trusted private LAN or an approved test device.

## Test data

| Item | Value |
|---|---|
| Device | `UAT-28` |
| Table | `UAT-28` |
| Product | any active product with options |
| Pairing | QR code published from **Thiết bị phục vụ** |

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US28-01 | Happy path | Open `/waiter-devices`, publish a pairing QR, scan it on the phone, name the device, open the table bill, add an item with options and a note, save, then finish the sale on the POS. | Device paired once, bill updated with the new line, POS shows the same revision, sale completes with one stock deduction. | RETEST REQUIRED | Automated two-process coverage only. |
| US28-02 | Invalid/boundary | Try a missing/wrong/already used QR, an invalid device name, an empty bill, an oversized note and an archived/disabled table. | Each attempt is refused with a clear message; no bill change. | RETEST REQUIRED | — |
| US28-03 | Disabled/unavailable | Disable US-13 (guest self-order) and confirm `/waiter-devices` and `/waiter` still work; then set `POS_WAITER_ENABLED` to a false value and restart. | Staff device

| US28-04 | Permission denial | Pair and call the client with an account missing `WaiterAccess` or `SalesAccess`; open `/waiter-devices` without `SettingsManage`. | Pairing refused, client calls denied, admin page refused; no mutation. | RETEST REQUIRED | — |
| US28-05 | Restart/offline | After pairing and saving a bill, close the app and reopen, then break the Wi-Fi while saving. | The device token survives; an interrupted save reports an unknown outcome and the same **Lưu bill** action resolves it without a duplicate line. | RETEST REQUIRED | — |
| US28-06 | Failure/retry/recovery | Double-tap save, retry after a lost response, and write with a stale bill revision. | One line per save, idempotent retry, stale revision refused with a reload prompt. | RETEST REQUIRED | — |
| US28-07 | Revoke | Press **Thu hồi** for the device, then use the client again; also deactivate the employee and remove one permission. | The client instantly loses access and the bill stays intact. | RETEST REQUIRED | — |

## Related impact

- Waiter saves are bill operations: they obey the same revision, lock and permission rules as the POS.
- The device never sees payments, refunds, reports or settings.
- Stock, kitchen dispatch and promotions apply when the bill is paid or sent, not when the phone saves a draft.

## Cleanup

Revoke the UAT device, finish or cancel the table bill, archive the synthetic table, and restore permissions.

## Automated test mapping

- Real app: the LAN two-process suite (`UnoLanTwoProcessTests`) plus bill-operation coverage, run with `POS_RUN_UNO_E2E=1`; a
  skipped test is **NOT RUN**.
- Core: waiter pairing tokens, bill revision checks and idempotency in `tests/Pos.Core.Tests`.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No physical multi-device Wi-Fi run has been recorded, and the phone browser matrix (iOS Safari, Android Chrome, in-app browsers) is
untested.
