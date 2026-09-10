# Commercial Platform deployment notes

**Applies to:** Commercial Platform Story 1.1 development build · **Schema:** Commercial IdentityAccess initial migration · **Owner:** Deployment · **Last verified:** 2026-09-10 · **Evidence:** Release build and unit tests; PostgreSQL/E2E evidence pending available Docker/Testcontainers.

## Runtime prerequisites

- .NET SDK/runtime aligned with `global.json` (`10.0.300` feature band or newer compatible 10.0 SDK for development/build evidence).
- PostgreSQL 18-compatible database for Commercial schemas.
- HTTPS OIDC provider supporting Authorization Code + PKCE, verified-email claims and stable issuer/subject identifiers.
- Shared ASP.NET Core Data Protection key storage in PostgreSQL. Outside Development/Testing, configure a certificate with `Commercial:Oidc:DataProtectionCertificatePath` and store its password through the deployment secret mechanism.

## Required configuration

See `docs/deployment/CONFIGURATION.md` for canonical definitions:

- `POS_COMMERCIAL_DATABASE` or `ConnectionStrings:Commercial` / `Commercial:Database`
- `Commercial:Oidc:Authority`
- `Commercial:Oidc:ClientId`
- `Commercial:Oidc:ClientSecret`
- `Commercial:Oidc:DataProtectionCertificatePath`
- `Commercial:Oidc:DataProtectionCertificatePassword`

Production startup fails closed if database/OIDC settings are absent or if Data Protection certificate configuration is missing outside Development/Testing.

## Tenant architecture decision note

**Decision status:** deferred, but cloud services should be designed tenant-ready before GA.

Current guidance:

- Keep each local POS desktop installation single-tenant, with separate local database, configuration, backup and license context per customer/store.
- For shared Commercial/cloud services, prefer a multi-tenant model because the product will be sold to multiple businesses.
- Use this hierarchy for future cloud design: `Tenant/Organization -> Store/Branch -> Device/Register`.
- Tenant-owned cloud data should be scoped by `TenantId`; store-specific records should also carry `StoreId` where applicable.
- APIs must resolve tenant context from trusted authentication/session/licensing claims, not only from request bodies.
- Unique constraints, audit logs, exports, backups, support impersonation and deletion workflows must be tenant-scoped.
- A shared PostgreSQL database with tenant-scoped rows is acceptable initially; separate database/schema per large enterprise tenant can be evaluated later.

Revisit this decision before implementing cloud sync, remote dashboard, license server, online ordering, cloud analytics, loyalty/promotion cloud, support portal or reseller/partner administration.

## Migration, backup and rollback impact

- Story 1.1 introduces PostgreSQL schemas only for `identity_access` and `platform`; it does not migrate the desktop SQLite database.
- Run Commercial migrations forward only before exposing the web app.
- Back up PostgreSQL and the Data Protection key rows together before updates; restoring one without the other can invalidate active opaque sessions.
- Rollback must use an app version compatible with the current Commercial schema. If a migration has run and rollback compatibility is unproven, stop Commercial traffic and restore the paired database/key backup instead of editing tables manually.
- No impact to local POS hardware, MSIX installer identity, desktop SQLite backup, licenses, receipts, e-invoices or payment reconciliation.

## Security operations

- Never log or ticket OIDC authorization codes, access tokens, ID tokens, refresh tokens, client secrets or full customer email addresses.
- Configure provider redirect URI to the Commercial Web `/signin-oidc` callback for the deployed host.
- Restrict database access to the Commercial service principal and migration operator.
- Treat support screenshots as PII-sensitive if they show customer email or provider pages; redact before retention.
