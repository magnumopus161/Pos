# Beans & Bills POS documentation

**Applies to:** current development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product Operations · **Last reviewed:** 2026-12-12

This is the canonical index. An automated pass never replaces manual UAT, a clean-machine rehearsal, provider approval
or physical-hardware certification.

## Role guides

- [Cashier](user/CASHIER-GUIDE.md)
- [Service staff](user/SERVICE-GUIDE.md)
- [Manager](user/MANAGER-GUIDE.md)
- [Shop owner](user/OWNER-GUIDE.md)
- [Training and handover](user/TRAINING-AND-HANDOVER.md)

## Feature guides

- [Local-first licence packages](product/LOCAL-FIRST-PACKAGES.md)
- [Branch reports offline](testing/features/BRANCH-REPORTS-OFFLINE.md) — export a `.posreport` per branch and aggregate it
  at head office without a cloud service
- [Licence & purchase portal website](testing/features/LICENSE-PORTAL-WEBSITE.md) — price catalogue, purchase, PayOS or
  manual transfer, `.bblicense` download; stores orders only and never POS data
- [Reservations, waitlist and deposits](user/RESERVATIONS-WAITLIST-DEPOSITS.md)
- [Table QR self-ordering](user/TABLE-QR-SELF-ORDER.md)
- [Mobile waiter](user/MOBILE-WAITER.md)
- [Payments and reconciliation](user/PAYMENTS-RECONCILIATION.md)
- [SePay eInvoice](user/SEPAY-EINVOICE.md)
- [Workforce and attendance](user/WORKFORCE-ATTENDANCE.md)

## Testing

- [Manual UAT process](testing/README.md)
- [Roadmap and foundational feature guides](testing/features/)
- [Uno real-app E2E status](testing/UNO-E2E-STATUS.md)
- [LAN draft, shared bill and cross-register settlement guide](testing/LAN-DRAFT-BILL.md)
- [LAN pairing](testing/LAN-PAIRING.md)
- [Physical Android LAN scope and evidence](testing/LAN-PHYSICAL-ANDROID.md)
- [Test accounts and roles](testing/TEST-ACCOUNTS.md)

## Deployment and configuration

- [Install on Windows](deployment/INSTALL-WINDOWS.md)
- [Build and run from source](deployment/RUN-FROM-SOURCE.md)
- [Configuration reference — single source of truth](deployment/CONFIGURATION.md)
- [Update and rollback](deployment/UPDATE-ROLLBACK.md)
- [Backup and restore](deployment/BACKUP-RESTORE.md)
- [Licence portal hosting and operation](deployment/LICENSE-PORTAL-HOSTING.md) — HTTPS, signing key, payment provider,
  webhook, order-database backup
- [Printer setup on Windows](deployment/PRINTER-SETUP-WINDOWS.md)
- [Hardware compatibility](deployment/HARDWARE-COMPATIBILITY.md)
- [CI builds and Firebase distribution](deployment/CI-BUILDS.md)
- [Go-live checklist](deployment/GO-LIVE-CHECKLIST.md)
- [Rollback rehearsal](deployment/ROLLBACK-REHEARSAL.md)

## Support and release

- [Runbooks](support/RUNBOOKS.md)
- [Diagnostic bundle](support/DIAGNOSTIC-BUNDLE.md)
- [Release checklist](release/RELEASE-CHECKLIST.md)
- [Known issues](release/KNOWN-ISSUES.md)
- [Security review](release/SECURITY-REVIEW.md)

## Documentation gate

Run `powershell -File scripts/test-documentation.ps1`. The gate fails when a required guide, section, per-case progress
row or link is missing, when a literal environment key used by code is not catalogued, or when a suspicious secret
assignment appears. Results are written under `artifacts/documentation-gate/` and are mandatory release evidence. US-30
stays **In progress / No-go** until a person who is not the author dry-runs the guides on a clean
machine/profile/database and signs the checklist.

Documentation is written in English. Vietnamese appears only where it quotes an on-screen label, a message or a
customer-facing string verbatim, because the application UI ships in Vietnamese.
