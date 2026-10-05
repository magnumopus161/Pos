> **2026-09-30 LAN bill note workspace refetch rehearsal addendum:** When rehearsing rollback from this Development Server build, include one saved-bill note edit, verify exactly one workspace `bill.refetch` hint before rollback, then after rollback verify clients perform a full reload/reconciliation rather than relying on note-edit hints. No schema/config/backup-format change; manual/signed-package rehearsal NOT RUN.

> **2026-09-30 LAN cash-payment rollback note:** Before rolling back a Development LAN Server build that has accepted `/api/v1/payments/cash`, back up and reconcile paid orders, `payment_sessions`, `open_bills`, table status, cash ledger rows and `lan_cash_payment_commands`. Older binaries cannot serve the cash receipt lookup; operators must finish any unknown LAN cash intent on the current server before rollback or treat it as a supervised reconciliation incident. No customer config/secret/installer property changes.
# Rollback rehearsal record

Use a disposable production-like workstation and representative, sanitized database.

1. Record candidate/previous versions, schema versions, database checksum and free disk space.
2. Create and verify a US-15 backup.
3. Install/launch the candidate and complete migration smoke without a live payment in progress.
4. Create a distinguishable non-customer test record and restart.
5. Trigger the documented rollback path; never overwrite the only data copy.
6. Restore the safety backup if schema compatibility requires it.
7. Verify database integrity, login, open bills/payment state, reports, cash ledger and hardware configuration.
8. Export a redacted diagnostic bundle and attach checksums/logs.
9. Record elapsed downtime and any manual intervention.

| Field | Value |
|---|---|
| Previous → candidate → rollback version | |
| Candidate commit | |
| Database before/after checksum | |
| Backup and safety-backup evidence | |
| Migration result | Pending |
| Restore/integrity result | Pending |
| Payment/open-bill reconciliation | Pending |
| Operator / observer / date | |
| Final approval | **NO-GO until signed** |

### 2026-10-01 - LAN final-line void

Development/schema 1; owner Development/Product QA; automated verified 2026-10-01, manual NOT RUN. Add rehearsal: pending/committed final-line void with lost response, same-profile restart, exact receipt and a subsequently reassigned table. Old client must fail closed on kind 5; no erased intent or second release. Verify restored server receipt/bill/table audits. Matching role rollback compatibility, clean-machine and signed rehearsal NOT RUN. See [acceptance and recovery guide](../testing/LAN-FINAL-LINE-VOID.md). US-01/02/33 require manual retest; focused automation not release approval.

### 2026-10-01 - LAN saved-bill transfer

Development/schema 1; owner Development/Product QA; automated verified 2026-10-01, manual NOT RUN. Add pending/committed transfer lost-response restart with reassigned original source. Receipt recovery must not move tables again, old client must fail closed on kind 6, routing replay must not resend preparation. Verify restored ledger/bill/table audit and both revisions. Matching role, signed and clean-machine rehearsal NOT RUN. See [transfer acceptance/recovery guide](../testing/LAN-BILL-TRANSFER.md). US-01/02/33 RETEST REQUIRED; automation not release approval.

### 2026-10-01 - restricted LAN saved-bill merge

Development/schema 1; owner Development/Product QA; automated verified 2026-10-01, manual NOT RUN. Add committed lost-response merge with reassigned source, restart/receipt without duplicate merge or table release, both revisions/audits, original kitchen tickets and routing-only notice. Verify old client fails closed on kind 7. Matching roles/signed/clean-machine rehearsal NOT RUN. See [merge acceptance/recovery guide](../testing/LAN-BILL-MERGE.md). Payment-provider configuration: No impact reviewed; existing kitchen routing still needs hardware UAT. US-01/02/33 RETEST REQUIRED; no release approval.
