# Hardware compatibility and onsite acceptance

## Claim policy

A device is supported only after the exact model, firmware/driver, connection type, Windows build and test date are recorded below with a signed onsite result. File preview and loopback tests validate software contracts only; they are not physical-device certification.

## Compatibility matrix

| Device | Model / firmware | Connection / driver | Evidence | Status |
|---|---|---|---|---|
| Receipt printer | File preview adapter | Local files, ESC/POS CP1258 | Automated receipt renderer and diagnostic test | Software reference only |
| Receipt printer | No physical model approved yet | — | Physical test pending | **Not certified** |
| Label printer | TSPL-compatible loopback | TCP 9100, UTF-8, 203 dpi contract | Automated loopback payload test | Software reference only |
| Label printer | No physical model approved yet | — | Physical test pending | **Not certified** |
| Cash drawer | Disabled adapter | — | Safe failure and permission tests | **Not certified** |
| Network endpoint | Generic TCP endpoint | host:port, 5-second timeout | Automated loopback test | Connectivity test only |

Do not replace “Not certified” with “Supported” without attaching the completed checklist and evidence location.

## Onsite checklist per location

- [ ] Record location, workstation asset ID, Windows version/build, app version and operator.
- [ ] Record exact device model, serial, firmware, driver and connection.
- [ ] Run `/support` receipt TEST; verify Vietnamese text, 58/80-mm alignment, cut and no unexpected drawer pulse.
- [ ] Run label TEST; verify size, UTF-8 text, options/note and number of copies.
- [ ] Run drawer TEST in an open shift; verify one physical pulse and safe failure when disconnected.
- [ ] Run network endpoint test twice: reachable and intentionally unavailable.
- [ ] Complete one paid test order; verify print/drawer failure cannot duplicate order/payment.
- [ ] Restart workstation and repeat configured device tests.
- [ ] Export diagnostic bundle; verify it contains correlation IDs and no readable password/token/customer email/phone.
- [ ] Check log folder remains under retention limits.
- [ ] Record pass/fail, photos or spool evidence, technician, customer approver and date.

## Sign-off

| Field | Value |
|---|---|
| Location / workstation | |
| Evidence bundle | |
| Receipt result | Pending |
| Label result | Pending |
| Drawer result | Pending |
| Network result | Pending |
| Technician / date | |
| Customer approver / date | |
