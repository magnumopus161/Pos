# Security review — release evidence template

## Required review

- **Secrets:** PayOS payment API/checksum keys and SePay eInvoice credentials are environment/secret-store references, never plain settings, logs, backups, or bundles. Verify PayOS uses only the pinned HTTPS API origin and valid HMAC response/webhook data; verify the production runner and deployed machine ACLs. Software tests are not production credential evidence.
- **Logging:** verify password/token/authorization/API-key patterns, email and Vietnamese phone numbers are redacted before persistence and export; inspect a generated bundle manually.
- **PII/data portability:** backup, restore, export and diagnostics require dedicated least-privilege permissions. Diagnostic bundles must not include `pos.db3`, backups or raw customer exports.
- **Authorization:** exercise hidden navigation and blocked direct route/action for backup, correction, cash ledger and support permissions. Administrator claim migration must add newly introduced known claims without broadening custom roles.
- **Network:** diagnostic endpoints reject embedded credentials and send no sale/customer payload. Review TLS, host allowlists, authentication, callback signatures, and timeout/Unknown handling for configured production providers.
- **Dependencies:** attach `dotnet list Pos.slnx package --vulnerable --include-transitive --format json` output and disposition every finding.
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
