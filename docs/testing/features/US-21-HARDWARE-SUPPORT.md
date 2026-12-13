# US-21 â€” Hardware support and diagnostics

**Capability:** US-21 hardware support Â· **Routes:** **Kiá»ƒm tra thiáº¿t bá»‹** (`/hardware-support`) and **Há»— trá»£** (`/support`) Â·
**Applies to:** current development build (`src/Pos.Uno`) Â· **Schema:** 1 Â· **Owner:** Product QA Â· **Last verified:** 2026-12-13

## How to use this checklist

1. Use a dedicated, backed-up UAT profile/database.
2. Run `US21-01` onwards in order.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.

## Scope

The printer profile forms (ESC/POS receipt, label printer, Tcp9100/file preview/vendor share), the test-print and cash-drawer test
actions, the read-only device report, and the diagnostic bundle contents.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); a separate UAT profile.
- Accounts: one with `SettingsManage` plus the support/diagnostics permission, one without.
- A receipt-printer target that can be previewed or is a loopback/test device; a label printer target or the preview path.

## Test data

| Item | Value |
|---|---|
| Receipt profile | adapter `FilePreview` first, then `Tcp9100` to a loopback listener |
| Label profile | preview path (no physical label printer required) |
| Drawer test | cash drawer action with no real drawer connected |

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US21-01 | Happy path | Configure a receipt profile, run test print, run the drawer test, open the device report and export the diagnostic bundle. | The bytes go to the configured target only, the drawer action reports its result, the report lists printers/scanners/ports, and the bundle excludes the database and secrets. | RETEST REQUIRED | â€” |
| US21-02 | Invalid/boundary | Enter a port of `0`/`65536`, an empty host with `Tcp9100`, a paper width outside 58/80 mm, a code page the printer does not support, and a timeout of `0`. | Each field is refused locally with a readable message; no partial profile is saved. | RETEST REQUIRED | â€” |
| US21-03 | Disabled/unavailable | Point the profile at a closed port, remove the vendor share, then reopen the test print. | Timeout is reported with the same profile still saved; the unavailable target is explained instead of hanging the UI. | RETEST REQUIRED | â€” |
| US21-04 | Permission denial | Sign in without the support permission and open both routes directly. | Denied routes, no test print, no bundle export. | RETEST REQUIRED | â€” |
| US21-05 | Restart/offline | Save a profile, restart, re-read the profile and run a test with no network. | The profile persists; a file/preview target still works offline, a network target reports the offline failure. | RETEST REQUIRED | â€” |
| US21-06 | Failure/retry/recovery | Run the test twice while the drawer/notification path is unavailable, then save a corrected profile. | The failure never blocks selling; the retry uses the saved profile; after correcting, the next test succeeds without a restart. | RETEST REQUIRED | â€” |

| US21-07 | Android USB printer | On Android, select `UsbCom`, save, connect an ESC/POS printer, run test print; accept USB permission and retry. Then disconnect/reconnect and test again. | Receipt prints on USB with Vietnamese text; first-use permission is shown; missing device/denied permission gives a readable failure; reconnect works without reinstalling. | RETEST REQUIRED | First physical test on M3_G / Printer-80 printed text clearly on 2026-12-13; permission and reconnect recovery remain RETEST REQUIRED. |

## Related impact

- A wrong profile silently loses receipts: always confirm the target on real paper or a preview file after changing it.
- The drawer pulse is part of the receipt job, so a printer outage also blocks an auto-open drawer.
- Diagnostic bundles are support evidence, not backups; they must never contain credentials, PII or the database.

## Cleanup

Return the profiles to their previous values and delete the exported bundle and preview files that are not needed as evidence.

## Automated test mapping

- Real app: `UnoReceiptPrinterEndpointTests` (Tcp9100 profile, bytes received, drawer pulse, label preview), run with
  `POS_RUN_UNO_E2E=1`; a skipped test is **NOT RUN**.
- Core: profile validation, ESC/POS payload and drawer-code contracts in `tests/Pos.Core.Tests`.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

Physical printing on the test POS-80C clone remains unverified: the spooler and direct USB writes both return success while the paper
is blank, so printer firmware/cabling, not the app, is the open suspect. Barcode scanners, scales and payment terminals are not
self-tested by the app.

