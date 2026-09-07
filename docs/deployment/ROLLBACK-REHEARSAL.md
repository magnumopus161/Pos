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
