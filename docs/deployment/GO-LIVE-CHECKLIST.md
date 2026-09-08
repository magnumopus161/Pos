# Store go-live checklist

**Applies to:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Deployment lead · **Last verified:** 2026-09-07

Record pass/fail, tester, timestamp and evidence for every applicable item. A person other than the feature author must dry-run this checklist on a clean machine/profile/database before General Availability.

## Preflight

- [ ] Confirm supported Windows/runtime/WebView prerequisites, signed artifact identity and checksum.
- [ ] Confirm data/log/backup paths, write permissions, free disk space and approved firewall rules.
- [ ] Create and validate a backup; confirm no payment is in progress.
- [ ] Configure seller/tax/VAT, menu/options/combos, users/permissions, shifts and payment methods.
- [ ] Configure invoice/provider and inventory toggles where applicable; no real secret appears in screenshots.

## Device acceptance

- [ ] Open **Kiểm tra thiết bị** with a `SettingsManage` account.
- [ ] Receipt: verify exact model/driver/connection, 58/80 mm layout, Vietnamese text, feed/cut and two prints.
- [ ] Label: verify exact model/firmware, connection, size, Vietnamese font, options/note, alignment and two labels.
- [ ] Drawer: verify exact drawer/printer wiring and one test pulse; confirm a failed/disconnected state is reported safely.
- [ ] Network: verify a valid endpoint, then disconnected/timeout behavior and recovery. Do not record the endpoint in evidence.
- [ ] Record correlation IDs and add exact models to `HARDWARE-COMPATIBILITY.md`; untested models remain `Not certified`.

## Operational readiness

- [ ] Run UAT for login/shift, sale/payment, receipt, close shift, refund/void, backup/restore and enabled optional features.
- [ ] Export a diagnostic bundle; inspect that no token, tax/customer contact, database content or endpoint is present.
- [ ] Train cashier, manager and support contacts; record sign-off and known limitations.
- [ ] Confirm support escalation contact, rollback decision owner/time, and recovery media.

**Decision:** Go / No-go: ____ · Tester: ____ · Approver: ____ · Date/time: ____ · App version: ____ · Evidence: ____
