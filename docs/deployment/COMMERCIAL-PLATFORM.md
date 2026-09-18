# Commercial platform — REMOVED 2026-09-11

**Applies to:** nothing (project deleted) · **Owner:** Deployment · **Last verified:** 2026-09-11

> **REMOVED 2026-09-11.** The Pos commercial SaaS backend — `src/Pos.Commercial`,
> `src/Pos.Commercial.Contracts`, `src/Pos.Commercial.Infrastructure`,
> `src/Pos.Commercial.Migrations`, `tests/Pos.Commercial.Tests`,
> `tests/Pos.Commercial.IntegrationTests` and `tests/Pos.Commercial.E2E.Tests` — was deleted from the
> repository when Pos moved to a local-first/no-cloud product. There is no PostgreSQL database, no
> OIDC identity provider, no data protection key ring and no customer account service to deploy.
> **Do not provision, document or sell this platform.** The historic notes are kept below only so
> someone with an existing deployment knows what to decommission.

## What replaces it

| Old commercial platform | Replacement |
| --- | --- |
| Customer account registration and login | None. The public website has no accounts; purchases are handled manually. |
| PostgreSQL licence/customer database | None. Licences are issued manually and delivered as a `.bblicense` file. |
| Commercial Web `/portal` behind login | `src/Pos.Portal.Web` `/portal` — public purchase page: choose a package, pay through the gateway (or bank transfer confirmed at `/admin`), then download the signed `.bblicense` from `/don-hang`. |
| Cloud dashboard and sales-data ingestion | Removed. The shop machine owns its data; branch reporting uses `.posreport` files. |

Pos now ships four projects only: `Pos.App`, `Pos.Core`, `Pos.Data` and the standalone
`Pos.Portal.Web` website. See [LOCAL-FIRST-PACKAGES.md](../product/LOCAL-FIRST-PACKAGES.md) and
[LICENSE-PORTAL-WEBSITE.md](../testing/features/LICENSE-PORTAL-WEBSITE.md).

## Decommissioning an existing deployment

1. Stop and uninstall the Commercial Web service and any Commercial Worker host.
2. Keep the PostgreSQL backup for the record retention period required by your business, then drop
   the `identity_access` and `platform` schemas. They hold account and session data only — never POS
   sales data.
3. Remove the OIDC client registration, its secret and the redirect URI from the identity provider.
4. Remove the Data Protection certificate and `Commercial:*` configuration from the host and the
   secret store.
5. Do not remove anything from customer machines: the desktop app only ever held its own local
   SQLite database and backups.

## Historic configuration (no longer used)

`POS_COMMERCIAL_DATABASE`, `ConnectionStrings:Commercial`, `Commercial:Database`,
`Commercial:Oidc:Authority`, `Commercial:Oidc:ClientId`, `Commercial:Oidc:ClientSecret`,
`Commercial:Oidc:DataProtectionCertificatePath`,
`Commercial:Oidc:DataProtectionCertificatePassword`. All are recorded as removed in
[CONFIGURATION.md](CONFIGURATION.md).

## Historic operations notes (archived)

- The old host failed closed at startup when database/OIDC settings were missing, and required a
  Data Protection certificate outside Development/Testing.
- Redirect URI was `<host>/signin-oidc`; the session cookie was `__Host-bb-commercial`.
- Tokens, authorization codes, client secrets and full customer email addresses were never to be
  logged or attached to support tickets.

*Historic background: the platform once intended a tenant-ready cloud design
(`Tenant/Organization -> Store/Branch -> Device/Register`). That direction was dropped with the
local-first pivot and must not be reintroduced without a new approved spec.*
