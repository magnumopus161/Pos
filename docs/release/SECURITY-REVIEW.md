# Security review — release evidence template

## Required review

- **Secrets:** provider credentials are referenced from protected storage, never plain settings, logs or bundles. Current sandbox-only e-invoice configuration is not production credential evidence.
- **Logging:** verify password/token/authorization/API-key patterns, email and Vietnamese phone numbers are redacted before persistence and export; inspect a generated bundle manually.
- **PII/data portability:** backup, restore, export and diagnostics require dedicated least-privilege permissions. Diagnostic bundles must not include `pos.db3`, backups or raw customer exports.
- **Authorization:** exercise hidden navigation and blocked direct route/action for backup, correction, cash ledger and support permissions. Administrator claim migration must add newly introduced known claims without broadening custom roles.
- **Network:** diagnostic endpoint rejects embedded credentials and sends no sale/customer payload. Production provider TLS/certificate/auth review remains part of US-19.
- **Dependencies:** attach `dotnet list Pos.sln package --vulnerable --include-transitive` output and disposition critical/high findings.
- **Local files:** review ACLs for app data, backups, logs and diagnostic bundles on the deployment image.

## Approval

| Item | Reviewer | Evidence | Result |
|---|---|---|---|
| Secret storage | | | Pending |
| Log/bundle redaction | | | Pending |
| PII and least privilege | | | Pending |
| Dependency scan | | | Pending |
| Data directory ACL | | | Pending |
| Final security decision | | | **NO-GO until signed** |
