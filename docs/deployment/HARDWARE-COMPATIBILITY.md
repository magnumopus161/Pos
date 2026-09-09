# Hardware compatibility and onsite acceptance

**Applies to:** current development build · **Owner:** Deployment QA · **Schema:** 1 · **Last verified:** Physical sign-off pending

## Claim policy

A device is supported only after the exact model, firmware/driver, connection type, Windows build, app version, test date, tester and evidence location are recorded with a signed onsite result. File preview and loopback tests validate software contracts only; they are not physical-device certification. Similar models are not implied compatible.

## Compatibility matrix

| Device | Model / firmware | Connection / driver | Media / encoding | Evidence | Status |
|---|---|---|---|---|---|
| Receipt printer | CrossEscPos 1.2.0 emulator | Loopback TCP 9100 | 58/80 mm; Windows-1258 configured at app and virtual printer | Real paid-order WebView E2E verifies Vietnamese decoded/rendered text, init, one cut, one receipt and no duplicate send (`escpos-vietnamese-font-final.trx` + PNG) | Software reference only |
| Receipt printer | File preview adapter | Local files | 58/80 mm; ESC/POS CP1258 fallback | Automated renderer and diagnostic tests | Software reference only |
| Receipt printer | No physical model approved yet | — | — | Physical test pending | **Not certified** |
| Label printer | TSPL-compatible loopback | TCP 9100, 203 dpi contract | 40–100 × 40–150 mm; UTF-8 | Automated loopback payload test | Software reference only |
| Label printer | No physical model approved yet | — | — | Physical test pending | **Not certified** |
| Cash drawer | Disabled adapter | Adapter dependent | N/A | Safe-failure, permission and audit tests | **Not certified** |
| Network endpoint | Generic TCP endpoint | host:port, 5-second timeout | N/A | Automated bounded connectivity test | Connectivity test only |

Do not replace **Not certified** with **Supported** without attaching the completed checklist and evidence location.

## Onsite checklist per location

- [ ] Record location, workstation asset ID, Windows version/build, app version and operator.
- [ ] Record exact device model, serial, firmware, driver, connection and media.
- [ ] Configure the printer's character table/encoding to Windows-1258 (the current POS receipt profile); record the vendor-specific table ID.
- [ ] Run receipt TEST; verify Vietnamese text, 58/80-mm alignment, cut and no unexpected drawer pulse.
- [ ] Run label TEST; verify size, UTF-8 text, options/note and number of copies.
- [ ] Run drawer TEST in an open shift; verify one physical pulse and safe failure when disconnected.
- [ ] Run network endpoint test twice: reachable and intentionally unavailable.
- [ ] Complete one paid test order; verify print/drawer failure cannot duplicate order/payment.
- [ ] Restart the workstation and repeat configured device tests.
- [ ] Verify timeout/disconnect recovery and perform no more than one controlled retry after checking physical output.
- [ ] Export the diagnostic bundle; verify it contains correlation IDs and no readable password, token, customer email/phone, tax detail or private endpoint.
- [ ] Check the support log folder remains within retention limits.
- [ ] Record pass/fail, photos or spool evidence, technician, customer approver and date.

## Sign-off

| Field | Value |
|---|---|
| Location / workstation | |
| Windows / app version | |
| Device models / firmware / drivers | |
| Evidence bundle | |
| Receipt result | Pending |
| Label result | Pending |
| Drawer result | Pending |
| Network result | Pending |
| Technician / date | |
| Customer approver / date | |

**Impact review:** the US-30 documentation gate does not change adapter behavior, drivers, firmware, ports, paper/label geometry or certification status. All unnamed physical models remain **Not certified**.
