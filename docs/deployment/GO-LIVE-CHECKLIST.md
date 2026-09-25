# Store go-live checklist

**Applies to:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Deployment lead · **Last verified:** 2026-09-07

Record pass/fail, tester, timestamp and evidence for every applicable item. A person other than the feature author must dry-run this checklist on a clean machine/profile/database before General Availability.

## Independent clean-machine dry-run

- [ ] Tester is not the author of the feature or documentation change.
- [ ] Start with a clean Windows profile and clean database; record Windows build, WebView2, app/package identity, schema and commit.
- [ ] Follow only `docs/README.md` links; record unclear, missing or incorrect steps as issues rather than using author knowledge.
- [ ] Run `scripts/test-documentation.ps1` and attach `documentation-evidence.json`; automated pass does not sign this section.

## Preflight

- [ ] Confirm supported Windows/runtime/WebView prerequisites, signed artifact identity and checksum.
- [ ] Confirm data/log/backup paths, write permissions, free disk space and approved firewall rules.
- [ ] Create and validate a backup; confirm no payment is in progress.
- [ ] Configure seller/tax/VAT, menu/options/combos, users/permissions, shifts and payment methods.
- [ ] If PayOS is enabled, remove obsolete SePay payment variables, sign in as the built-in POS administrator, enter Client ID plus API/checksum keys in **Cài đặt → Thanh toán**, confirm with the current administrator password, verify the protected-credential badge, and pass an approved low-value QR payment, portal/bank match, Pending/Unknown retry and reference-based reconciliation. Desktop environment variables are not accepted and no restart is required. Do not confuse this with the separate licence-portal PayOS variables or SePay eInvoice provider.
- [ ] Configure invoice/provider, cloud/QR/waiter and inventory toggles where applicable using only `CONFIGURATION.md`; no real secret appears in screenshots.
- [ ] Run every applicable current-capability manual guide and record Pass/Fail/Blocked; skipped applicable scenarios block Go.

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
- [ ] Train cashier, service, manager, owner and support contacts; record competency/sign-off and known limitations.
- [ ] Confirm support escalation contact, rollback decision owner/time, and recovery media.

**Decision:** Go / No-go: ____ · Independent tester: ____ · Approver: ____ · Date/time: ____ · App/schema/commit: ____ · Clean profile/database: ____ · Documentation evidence: ____ · UAT evidence: ____
