Conduct a review of CONTENT.
Look for what's missing, not only what's wrong.
Find at least ten issues to fix or improve.
Output a Markdown list of findings only — no severity, priority, or ranking.
If the content is empty, stop and say so.
If you have zero findings, re-check and keep thinking; do not stop with an empty list.

CONTENT:
# Diff output for Story 1.1 review

## Tracked diff
```diff
diff --git a/Directory.Build.props b/Directory.Build.props
index 8a63a93..85e5dd8 100644
--- a/Directory.Build.props
+++ b/Directory.Build.props
@@ -2,5 +2,6 @@
   <PropertyGroup>
     <!-- Local/offline POS builds should not fail or stay noisy when NuGet's vulnerability feed is unreachable. -->
     <NuGetAudit>false</NuGetAudit>
+    <RestorePackagesWithLockFile Condition="$([System.String]::Copy('$(MSBuildProjectName)').StartsWith('Pos.Commercial'))">true</RestorePackagesWithLockFile>
   </PropertyGroup>
 </Project>
diff --git a/Pos.slnx b/Pos.slnx
index bb25c7b..3f8eda4 100644
--- a/Pos.slnx
+++ b/Pos.slnx
@@ -2,11 +2,20 @@
   <Folder Name="/src/">
     <Project Path="src/Pos.App/Pos.App.csproj" />
     <Project Path="src/Pos.Cloud/Pos.Cloud.csproj" />
+    <Project Path="src/Pos.Commercial.Contracts/Pos.Commercial.Contracts.csproj" />
+    <Project Path="src/Pos.Commercial.Infrastructure/Pos.Commercial.Infrastructure.csproj" />
+    <Project Path="src/Pos.Commercial.Migrations/Pos.Commercial.Migrations.csproj" />
+    <Project Path="src/Pos.Commercial.Web/Pos.Commercial.Web.csproj" />
+    <Project Path="src/Pos.Commercial.Worker/Pos.Commercial.Worker.csproj" />
+    <Project Path="src/Pos.Commercial/Pos.Commercial.csproj" />
     <Project Path="src/Pos.Core/Pos.Core.csproj" />
     <Project Path="src/Pos.Data/Pos.Data.csproj" />
   </Folder>
   <Folder Name="/tests/">
     <Project Path="tests/Pos.App.Tests/Pos.App.Tests.csproj" />
+    <Project Path="tests/Pos.Commercial.E2E.Tests/Pos.Commercial.E2E.Tests.csproj" />
+    <Project Path="tests/Pos.Commercial.IntegrationTests/Pos.Commercial.IntegrationTests.csproj" />
+    <Project Path="tests/Pos.Commercial.Tests/Pos.Commercial.Tests.csproj" />
     <Project Path="tests/Pos.Core.Tests/Pos.Core.Tests.csproj" />
     <Project Path="tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj" />
   </Folder>
@@ -15,4 +24,9 @@
     <Project Path="tools/Pos.ReleaseGate/Pos.ReleaseGate.csproj" />
     <Project Path="tools/Pos.UpgradeProbe/Pos.UpgradeProbe.csproj" />
   </Folder>
+  <Folder Name="/vendor/" />
+  <Folder Name="/vendor/Unpoly.Blazor.Shadcn/" />
+  <Folder Name="/vendor/Unpoly.Blazor.Shadcn/src/">
+    <Project Path="vendor/Unpoly.Blazor.Shadcn/src/Unpoly.Blazor.Shadcn/Unpoly.Blazor.Shadcn.csproj" />
+  </Folder>
 </Solution>
diff --git a/_bmad-output/feature-matrix.md b/_bmad-output/feature-matrix.md
index e802866..0719060 100644
--- a/_bmad-output/feature-matrix.md
+++ b/_bmad-output/feature-matrix.md
@@ -1,6 +1,6 @@
 # Feature Matrix — Planned vs Implemented
 
-_Last updated: 2026-09-09_
+_Last updated: 2026-09-10_
 
 ## Status legend
 
@@ -31,6 +31,7 @@ _Last updated: 2026-09-09_
 
 | Feature / capability | Requirement source | Implementation evidence | Status | Notes |
 |---|---|---|---|---|
+| Commercial customer account registration | `_bmad-output/planning-artifacts/epics.md` Commercial Platform Story 1.1; `_bmad-output/implementation-artifacts/spec-1-1-register-and-verify-a-customer-account.md` | `src/Pos.Commercial*`; `tests/Pos.Commercial.*`; `docs/user/COMMERCIAL-ACCOUNT-GUIDE.md`; `docs/testing/features/COMMERCIAL-ACCOUNT-REGISTRATION.md`; `docs/deployment/COMMERCIAL-PLATFORM.md` | Review | OIDC Authorization Code + PKCE registration slice, verified-email idempotent account/provider link, opaque server-session cookie, PostgreSQL IdentityAccess/Platform schemas, safe Vietnamese failure states, unit/build, PostgreSQL Testcontainers, Playwright E2E and documentation-gate evidence are implemented. |
 | First-run administrator setup | `_bmad-output/planning-artifacts/epics.md` Story 1.1; `_bmad-output/specs/spec-role-based-login/SPEC.md` | `_bmad-output/implementation-artifacts/spec-1-1-first-run-administrator-setup.md` | Done | Fresh database setup gate, initial admin creation, password rules, atomic first-user protection. |
 | Offline local login | `_bmad-output/planning-artifacts/epics.md` Story 1.2; `_bmad-output/specs/spec-role-based-login/SPEC.md` | `_bmad-output/implementation-artifacts/spec-1-2-local-login-with-secure-credential-verification.md` | Done | Username/password validation, generic failures, secure hash verification and rehash. |
 | Failed-login throttling | `_bmad-output/planning-artifacts/epics.md` Story 1.3; `_bmad-output/specs/spec-role-based-login/SPEC.md` | `_bmad-output/implementation-artifacts/spec-1-3-failed-login-throttling.md` | Done | Local throttle/lockout for repeated invalid login attempts. |
diff --git a/docs/deployment/BACKUP-RESTORE.md b/docs/deployment/BACKUP-RESTORE.md
index 0d20ae7..a7fe28e 100644
--- a/docs/deployment/BACKUP-RESTORE.md
+++ b/docs/deployment/BACKUP-RESTORE.md
@@ -37,4 +37,4 @@ A non-author must rehearse backup/change/restore on a clean profile/database and
 |---|---|---|---|---|---|---|---|
 | ____ | ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |
 
-**Impact review:** documentation/gate changes do not alter backup format or schema. Existing protected data, update/license account binding and provider secrets still require their documented provisioning rules.
+**Impact review:** Commercial Story 1.1 adds a separate PostgreSQL-backed Commercial database and Data Protection key ring; the desktop SQLite backup package is unchanged and does not include Commercial accounts, provider links, server sessions or OIDC token material. Commercial backup/restore must be handled as a paired PostgreSQL/key-ring operation in `docs/deployment/COMMERCIAL-PLATFORM.md`. Existing protected data, update/license account binding and provider secrets still require their documented provisioning rules.
diff --git a/docs/deployment/CONFIGURATION.md b/docs/deployment/CONFIGURATION.md
index 39ad65a..d9db6d9 100644
--- a/docs/deployment/CONFIGURATION.md
+++ b/docs/deployment/CONFIGURATION.md
@@ -6,6 +6,12 @@ This is the canonical source for runtime configuration. Never place production c
 
 | Key/name | Source | Purpose | Type / allowed values | Default | Required when | Scope | Sensitive | Restart required | Safe example | Validation / error | Introduced |
 |---|---|---|---|---|---|---|---|---|---|---|---|
+| `POS_COMMERCIAL_DATABASE` | Environment | Commercial PostgreSQL connection string; fallback alternatives are `ConnectionStrings:Commercial` and `Commercial:Database` | Npgsql connection string | unset | Commercial Web, Worker or migrations | Service instance | Yes | Yes | `Host=db.example.test;Database=pos_commercial;Username=app;Password=<secret-store-value>` | Missing value prevents Commercial startup/migration; never log the value | Commercial Story 1.1 |
+| `Commercial:Oidc:Authority` | Configuration / environment `Commercial__Oidc__Authority` | OIDC issuer authority for customer registration | Absolute HTTPS URI; HTTP allowed only in `Testing` | unset | Commercial Web | Service instance | Restricted endpoint | Yes | `https://login.example.test` | Missing, invalid or non-HTTPS outside Testing fails startup | Commercial Story 1.1 |
+| `Commercial:Oidc:ClientId` | Configuration / environment `Commercial__Oidc__ClientId` | OIDC client identifier | Nonempty string issued by provider | unset | Commercial Web | Service instance | Restricted identifier | Yes | `beans-bills-commercial` | Missing value fails startup | Commercial Story 1.1 |
+| `Commercial:Oidc:ClientSecret` | Configuration / environment `Commercial__Oidc__ClientSecret` | OIDC confidential-client secret | Secret string from provider | unset | Commercial Web | Deployment secret store | Yes | Yes | `<secret-store-value>` | Missing value fails startup; never place in docs, logs or screenshots | Commercial Story 1.1 |
+| `Commercial:Oidc:DataProtectionCertificatePath` | Configuration / environment | PFX certificate used to protect shared Data Protection keys outside Development/Testing | Existing readable PFX path | unset | Commercial Web outside Development/Testing | Service instance | Restricted path | Yes | `D:\Commercial\certs\dpapi.pfx` | Missing outside Development/Testing fails startup; invalid file prevents key protection | Commercial Story 1.1 |
+| `Commercial:Oidc:DataProtectionCertificatePassword` | Configuration / environment | Password for Data Protection PFX | Secret string | unset | PFX requires password | Deployment secret store | Yes | Yes | `<secret-store-value>` | Wrong value prevents startup; never log or document plaintext | Commercial Story 1.1 |
 | Receipt printer adapter | UI: Cài đặt | Receipt transport | `FilePreview`, `WindowsRaw`, `Tcp9100`, `UsbCom` where implemented | `FilePreview` | Printing receipts | Machine | No | No | `FilePreview` | Unsupported adapters must not report success | Existing |
 | Receipt paper width | UI: Cài đặt | ESC/POS layout | `58` or `80` | `58` | Receipt printing | Shop | No | No | `58` | Rejected outside supported widths | Existing |
 | Label enabled | UI: Cài đặt | Enable cup labels | Boolean | `false` | Label printing | Shop | No | No | `false` | Disabled probe reports `Chưa cấu hình` | Existing |
diff --git a/docs/deployment/UPDATE-ROLLBACK.md b/docs/deployment/UPDATE-ROLLBACK.md
index 617e1f6..13358e2 100644
--- a/docs/deployment/UPDATE-ROLLBACK.md
+++ b/docs/deployment/UPDATE-ROLLBACK.md
@@ -45,3 +45,7 @@ Rollback only to a signed build explicitly compatible with schema 1. Preserve `%
 A license-server outage does not interrupt an active checkout. Cached entitlement continues through its signed offline grace. Trial, last-observed time, cached license, and cached manifest state are protected with Windows DPAPI for the current user; clock rollback, state editing, or deleting only the state file cannot restart or extend trial/grace. Once trial/grace is exhausted, starting a new counter, QR self-order, or waiter bill is blocked while existing carts/bills, support, and backup access remain available.
 
 If `/support` reports that distribution state was changed, deleted, or belongs to another Windows account, do not recreate files manually. Preserve `%LOCALAPPDATA%\BeansAndBills\POS`, export a redacted diagnostic bundle, and escalate for license re-provisioning under the intended Windows account.
+
+## Commercial Platform impact
+
+Commercial Story 1.1 does not change MSIX installer identity, desktop update channels, local SQLite migration, payment-safe update blocking or license/offline-grace behavior. Commercial Web has a separate PostgreSQL migration and rollback path in `COMMERCIAL-PLATFORM.md`; rehearse that path independently before enabling customer registration outside development/testing.
diff --git a/docs/support/RUNBOOKS.md b/docs/support/RUNBOOKS.md
index 6224c2d..c16f531 100644
--- a/docs/support/RUNBOOKS.md
+++ b/docs/support/RUNBOOKS.md
@@ -33,6 +33,10 @@ Xác nhận điện thoại và POS ở cùng private/trusted LAN, `POS_SELF_ORD
 
 Confirm the local paid order/report first; cloud status never determines whether a sale succeeded. In **Cài đặt → Dashboard từ xa & cloud sync**, record only the safe state, pending count and timestamps—never the endpoint or secret. If disabled intentionally, take no action. If retrying, verify the cloud `/health`, DNS/TLS/firewall and that the referenced environment variable exists on the POS and matches the cloud secret; restart only after an approved environment change. Use **Đồng bộ ngay** once after recovery. A restart must retain pending events, and a successful run must reduce the queue without doubling dashboard revenue. If the dashboard is over 15 minutes stale after one controlled retry, preserve POS/cloud logs without credentials, stop changing configuration and escalate to Deployment. Local sales continue unless a separate POS incident exists.
 
+## Commercial account registration cannot complete
+
+Ask for the on-screen correlation ID and approximate time only. Do not ask for passwords, provider one-time codes, authorization callback URLs, access/refresh/ID tokens, client secrets, full email addresses or provider screenshots unless they are redacted. If the message says email verification is required, guide the customer to verify email at the identity provider and retry. If the provider is unavailable or the callback failed, retry once after checking Commercial Web health, PostgreSQL connectivity and OIDC provider status. Stop after one retry, preserve server logs with secret redaction, and escalate to Deployment/Security with the correlation ID. No desktop POS sale, payment, license, hardware or local SQLite recovery action is required for this incident.
+
 ## Payment or invoice Pending/Unknown
 
 Do not charge or issue again. Search the provider/device using the existing safe reference, then use the product status/recovery flow. For SePay, an authorized user should run **Đối soát thanh toán** for the business date and classify missing, amount-mismatch, duplicate or unexpected evidence before any correction. A reasoned resolution is an audit note only and must not be treated as payment confirmation. Escalate if state remains unknown; include only the masked reference, order code and reconciliation run ID, never credentials, account numbers or raw callback payloads.

```

## Untracked file: Directory.Packages.props
```
<Project>
  <PropertyGroup Condition="$([System.String]::Copy('$(MSBuildProjectName)').StartsWith('Pos.Commercial'))">
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
    <CentralPackageTransitivePinningEnabled>true</CentralPackageTransitivePinningEnabled>
  </PropertyGroup>
  <ItemGroup Condition="$([System.String]::Copy('$(MSBuildProjectName)').StartsWith('Pos.Commercial'))">
    <PackageVersion Include="Microsoft.AspNetCore.Authentication.OpenIdConnect" Version="10.0.12" />
    <PackageVersion Include="Microsoft.EntityFrameworkCore" Version="10.0.12" />
    <PackageVersion Include="Microsoft.EntityFrameworkCore.Design" Version="10.0.12" />
    <PackageVersion Include="Microsoft.EntityFrameworkCore.Relational" Version="10.0.12" />
    <PackageVersion Include="Microsoft.Extensions.Hosting" Version="10.0.12" />
    <PackageVersion Include="Npgsql.EntityFrameworkCore.PostgreSQL" Version="10.0.3" />
    <PackageVersion Include="Microsoft.AspNetCore.Mvc.Testing" Version="10.0.12" />
    <PackageVersion Include="Microsoft.NET.Test.Sdk" Version="18.9.0" />
    <PackageVersion Include="Microsoft.Playwright" Version="1.62.0" />
    <PackageVersion Include="Microsoft.IdentityModel.JsonWebTokens" Version="8.19.2" />
    <PackageVersion Include="Deque.AxeCore.Playwright" Version="4.13.0" />
    <PackageVersion Include="Testcontainers.PostgreSql" Version="4.15.0" />
    <PackageVersion Include="xunit" Version="2.9.3" />
    <PackageVersion Include="xunit.runner.visualstudio" Version="4.0.0" />
    <PackageVersion Include="coverlet.collector" Version="10.0.1" />
  </ItemGroup>
</Project>

```

## Untracked file: _bmad-output/implementation-artifacts/epic-1-context.md
```
# Epic 1 Context: Secure Customer Accounts and Organizations

<!-- Compiled from planning artifacts. Edit freely. Regenerate with compile-epic-context if planning docs change. -->

## Goal

Establish the secure commercial identity and tenancy foundation for Beans & Bills. Prospects can become verified Customer Accounts, authenticate and recover access safely, create or join Organizations, and administer least-privilege membership without exposing credentials, leaking tenant data, or weakening immutable audit. Authentication must preserve the commercial journey that caused the user to sign in, while Organization context becomes the server-resolved boundary for later trials, offers, commerce, licensing, onboarding, and support.

## Stories

- Story 1.1: Register and Verify a Customer Account
- Story 1.2: Authenticate and End Secure Sessions
- Story 1.3: Recover Access and Revoke Sessions
- Story 1.4: Create and Select an Organization Context
- Story 1.5: Invite Members and Manage Roles
- Story 1.6: Transfer Ownership and Govern Account Recovery

## Requirements & Constraints

- A person can register, verify email, authenticate, sign out, recover access, and revoke sessions. Authentication and recovery responses must not disclose whether an identifier belongs to another person.
- Production credentials, verified email, MFA, recovery, and identity-provider session revocation remain owned by the configured OIDC provider. Commercial code stores no customer password.
- Safe Fit Assessment, Offer, Trial, activation, and support return intent must survive registration, verification, reauthentication, or an external-browser transition.
- Sensitive actions require recent or stepped-up authentication. Privileged Organization roles require MFA, and staff-assisted recovery cannot bypass it without separately governed evidence and approval.
- Organization administrators can invite, remove, and assign least-privilege roles that separate billing, License administration, support, and read-only access. The final Organization administrator cannot be removed or demoted through an ordinary membership change.
- Invitations and ownership transfers must be Organization-bound, expiring, single-use, replay-resistant, and idempotent under retries. Staff-assisted ownership recovery requires two independently authorized approvers, a reason, supporting evidence, and a bounded effective window.
- Removing or changing a member revokes future access without deleting historical audit. Sensitive changes append immutable facts containing actor, effective scope, target, reason, correlation ID, before/after hashes, and UTC time, without secrets or raw sensitive payloads.
- Customer-facing MVP content and safe error messages are Vietnamese. All flows must meet WCAG 2.2 AA, remain keyboard and screen-reader operable, support 200% zoom and reduced motion, and work from 320px upward.

## Technical Decisions

- Create the Commercial Platform as a .NET modular monolith with vertical slices and transactional outbox processing. Establish pinned SDK/tooling, locked dependencies, dependency-free `Pos.Commercial.Contracts`, Commercial domain/infrastructure, Web, Worker, migration, and test projects before implementing identity behavior.
- `IdentityAccess` owns Customer Accounts, provider links, and server sessions. `Organizations` owns Organizations, memberships, roles, invitations, ownership, and Partner engagement grants. Each module owns its schema, migrations, commands, queries, and adapters; architecture tests enforce boundaries.
- Use ASP.NET Core Razor Components with static SSR and progressive enhancement by default. Browser authentication uses OIDC Authorization Code with PKCE, antiforgery on mutations, and only an opaque `Secure`, `HttpOnly`, appropriately `SameSite` cookie.
- Keep provider tokens encrypted in a PostgreSQL server-session store. Replicas share a protected Data Protection key ring. Validate state, nonce, issuer, audience, code, redirect target, and PKCE; rotate sessions after authentication and revoke them on sign-out, recovery, or policy changes.
- Map `(issuer, subject)` idempotently to one local Customer Account. Production provider selection is an owned security/procurement gate; adapters must preserve the fixed provider-neutral identity boundary.
- Resolve actor, membership, role, and Organization scope from current server data on every authenticated operation. Client-supplied Organization IDs never grant authority.
- Use one managed PostgreSQL database with schema-per-module ownership. Every tenant operation runs in an explicit transaction, sets `app.organization_id` with `SET LOCAL`, and is protected by row-level security. Web has no RLS bypass; pooled-connection tests must prove scope cannot leak.
- Commands carry idempotency, actor/scope, correlation, and expected-version data where mutable. Errors use RFC 7807 with stable lowercase dotted codes, a safe Vietnamese message, and correlation ID; secrets and raw claims never enter logs.

## UX & Interaction Patterns

- Authentication is reached from a protected action or `Đăng nhập`, then returns the user to the interrupted commercial task. A signed-in public header offers account access and `Tiếp tục hồ sơ` without becoming the Portal shell.
- Portal navigation displays Organization and Location context before role-scoped navigation. Dynamic context selectors are searchable; changing Organization warns about unsaved work and never changes the scope of an already submitted operation.
- Account Security provides verified-email, MFA, active-session, recovery, and notification controls. Organization Profile owns members, roles, ownership, export, and closure requests.
- Session expiry preserves only eligible non-sensitive drafts, reauthenticates, and resumes safely. Permission-denied states keep record existence private where required; otherwise they identify the required role and assisted path.
- Sensitive actions use the shared confirmation-dialog contract: consequence, timing, reason, recent-auth state, and affected object are visible before confirmation. Desktop Portal uses stable role-scoped sidebar navigation; narrow layouts use one Sheet while keeping current context visible.

## Cross-Story Dependencies

- Story 1.1 establishes the Commercial solution seed, contracts, IdentityAccess persistence, Platform session support, OIDC callback boundary, and accessible authentication surface used by Stories 1.2–1.6.
- Story 1.2 completes reusable session creation, validation, rotation, and sign-out before Story 1.3 adds recovery-driven and user-driven revocation.
- Story 1.4 adds Organization tenancy and server-resolved scope required by membership, role, invitation, transfer, and recovery operations in Stories 1.5–1.6.
- Story 1.5 establishes administrator membership invariants used by Story 1.6 ownership transfer and dual-approved recovery. Later epics depend on the completed identity, Organization scope, role authorization, recent-auth, and audit foundations from this epic.

```

## Untracked file: _bmad-output/implementation-artifacts/spec-1-1-register-and-verify-a-customer-account.md
```
---
title: 'Story 1.1: Register and Verify a Customer Account'
type: 'feature'
created: '2026-09-10'
status: 'in-review'
review_loop_iteration: 0
baseline_commit: '4a7750116c9bf4e54381baf2cf0d04f3571965fb'
context:
  - '_bmad-output/implementation-artifacts/epic-1-context.md'
  - 'AGENTS.md'
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** The repository has no Commercial Platform runtime or secure customer identity slice, so a prospect cannot register, prove email ownership, or resume a governed commercial journey.

**Approach:** Establish the architecture-defined Commercial solution seed and deliver one complete OIDC registration/callback slice backed by PostgreSQL: verified identities link idempotently to a local Customer Account and receive only an opaque server-session cookie.

## Boundaries & Constraints

**Always:** Pin .NET 10.0.303 and all NuGet/npm inputs; keep `Pos.Commercial.Contracts` dependency-free; enforce module dependency boundaries; use OIDC Authorization Code with PKCE and provider-owned credentials/email verification; validate state, nonce, issuer, audience, code and safe return intent; encrypt provider tokens server-side; use Secure/HttpOnly/SameSite cookies, antiforgery, safe Vietnamese errors and correlation IDs; use only IdentityAccess/Platform PostgreSQL schemas required now; use Unpoly.Blazor.Shadcn and the existing flat Beans & Bills visual system; test keyboard, screen reader semantics, reduced motion, 200% zoom and 320px layout.

**Ask First:** Changing the adopted modular-monolith, PostgreSQL/RLS, SSR-BFF, provider-neutral OIDC, or immutable audit boundaries; substituting another identity/data architecture; expanding into Organization membership or general sign-in/session-management behavior owned by later stories.

**Never:** Store or process customer passwords; expose access/refresh/ID tokens or authorization codes to browser storage/logs; disclose account existence on failure; trust client Organization/account scope; use Pos.Cloud as the Commercial core; create production bypass authentication; use floating package/project references or migrate unrelated module schemas.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|---|---|---|---|
| Register | Safe local return intent | OIDC challenge carries protected intent and PKCE | Reject external/oversized return targets |
| Verified callback | Valid code/state/nonce and `email_verified=true` | One account/provider link and rotated opaque session; resume intent | Idempotent retries return the same account |
| Unverified identity | Valid provider response but unverified email | No privileged session | Generic Vietnamese verification guidance + correlation ID |
| Invalid callback | Replay, bad issuer/audience/state/nonce/code, timeout | No account/session effect | Generic recoverable error; secret-free structured log |
| Provider unavailable | Challenge/callback dependency failure | Registration remains retryable | Preserve only safe intent; no false success |

</frozen-after-approval>

## Code Map

- `Pos.slnx`, `Directory.Build.props` -- current solution/build baseline; extend with Commercial projects and deterministic restore.
- `src/Pos.Cloud/Program.cs`, `src/Pos.Cloud/Components/Pages/Login.razor` -- brownfield SSR/cookie/antiforgery/Shadcn examples only; do not extend Pos.Cloud into Commercial.
- `src/Pos.App/Styles/app.tailwind.css`, `src/Pos.App/wwwroot/{brand,fonts,compact}.css` -- existing Beans & Bills tokens and typography to reuse, not fork visually.
- `_bmad-output/planning-artifacts/architecture/architecture-Pos-2026-09-09/{ARCHITECTURE-SPINE,SOLUTION-DESIGN}.md` -- binding project graph, module ownership, PostgreSQL/RLS, OIDC/BFF, versions and test strategy.
- `_bmad-output/planning-artifacts/ux-designs/ux-Pos-2026-09-09/{DESIGN,EXPERIENCE}.md` -- authentication return flow, Vietnamese copy, universal states and responsive/accessibility contract.
- `../Unpoly.Blazor.Shadcn` at `17f821d38fa20c80f8659ff55d128253e0e19b58` -- exact UI source baseline; consume via an immutable repository-owned mechanism, never the floating sibling path.

## Tasks & Acceptance

**Execution:**
- [x] `global.json`, central package/npm manifests, lock files, `Pos.slnx` -- pin SDK/dependencies and add Commercial Contracts, domain, Infrastructure, Web, Worker, migration, unit/architecture, PostgreSQL integration and Playwright E2E projects.
- [x] `src/Pos.Commercial.Contracts`, `src/Pos.Commercial` -- add dependency-free IDs/contracts and IdentityAccess account/provider-link/session ports plus Platform correlation/problem contracts; keep unrelated module internals absent.
- [x] `src/Pos.Commercial.Infrastructure`, `src/Pos.Commercial.Migrations` -- add EF/Npgsql mappings and forward-only IdentityAccess/Platform migrations, RLS policies, protected server-ticket/token persistence and idempotent provider-subject linking.
- [x] `src/Pos.Commercial.Web`, `src/Pos.Commercial.Worker` -- add validated configuration, SSR-BFF OIDC challenge/callback, safe return-intent protection, cookie ticket store, antiforgery, health/readiness and an inert worker host ready for outbox work.
- [x] `src/Pos.Commercial.Web/Components` and styles -- implement Vietnamese registration, verification-required, unavailable and failure states with Shadcn components and shared responsive visual tokens.
- [x] `tests/Pos.Commercial.*` -- cover dependency rules, callback/replay/idempotency, secret-free failure logging, real PostgreSQL migration/RLS/session persistence, and non-skipped Playwright registration at 320/390/1024/1440 including keyboard/axe/zoom/reduced-motion states.

**Acceptance Criteria:**
- Given a clean clone, when restore/build runs in locked mode, then every Commercial project builds on SDK 10.0.303 without a floating dependency.
- Given a verified provider identity, when the callback is repeated safely, then exactly one local account/link exists and only an opaque protected cookie reaches the browser.
- Given any invalid or unverified callback, when processing completes, then no privileged session exists and the response/logs reveal no account, claim, code or token data.
- Given an allowed interrupted journey, when registration completes, then its local destination resumes; unsafe destinations are rejected.
- Given supported accessibility modes and widths, when registration succeeds or fails, then the flow remains operable and visually consistent.

## Spec Change Log

- 2026-09-10: Added Commercial Story 1.1 documentation handoff: canonical configuration rows, deployment/backup/rollback impact notes, support runbook entry, Vietnamese account guide, manual feature-test guide, and feature-matrix row. Automated unit/build/doc-gate evidence is green.
- 2026-09-10: Started Docker Desktop to unblock Testcontainers, fixed Commercial registration POST endpoint precedence and added `/fit/resume` route coverage; PostgreSQL integration and Playwright E2E evidence now pass.

## Design Notes

Treat OIDC as an adapter boundary. Production must fail closed without real provider configuration; a deterministic in-process issuer is permitted only for tests/development. Persist opaque authentication tickets and encrypted provider material separately from Customer Account identity so later revocation can invalidate server state without changing account history.

## Verification

**Commands:**
- `dotnet restore Pos.slnx --locked-mode && dotnet build Pos.slnx -c Release --no-restore` -- deterministic clean build.
- `dotnet test tests/Pos.Commercial.Tests/Pos.Commercial.Tests.csproj -c Release --no-build` -- domain and architecture tests pass with zero skipped.
- `dotnet test tests/Pos.Commercial.IntegrationTests/Pos.Commercial.IntegrationTests.csproj -c Release --no-build` -- real PostgreSQL migration/RLS/session tests pass with zero skipped.
- `dotnet test tests/Pos.Commercial.E2E.Tests/Pos.Commercial.E2E.Tests.csproj -c Release --no-build` -- real Playwright OIDC journey and accessibility tests pass at all required widths with zero skipped.

```

## Untracked file: _bmad-output/implementation-artifacts/sprint-status.yaml
```
# STATUS DEFINITIONS:
# ==================
# Epic Status:
#   - backlog: Epic not yet started
#   - in-progress: Epic actively being worked on
#   - done: All stories in epic completed

# Story Status:
#   - backlog: Story only exists in epic file
#   - ready-for-dev: Story file created, ready for development
#   - in-progress: Developer actively working on implementation
#   - review: Implementation complete, ready for review
#   - done: Story completed

# Retrospective Status:
#   - optional: Can be completed but not required
#   - done: Retrospective has been completed

# Action Item Status:
#   - open: Committed during a retrospective, not yet addressed
#   - in-progress: Actively being worked on
#   - done: Completed

# WORKFLOW NOTES:
# ===============
# - Epic transitions to 'in-progress' automatically when its first story starts (via build's sprint sync)
# - Stories can be worked in parallel if team capacity allows
# - Developer typically creates the next story after the previous one is 'done' to incorporate learnings
# - Dev moves story to 'review', then runs code-review (fresh context, different LLM recommended)
# - Retrospective appends its action items to action_items; the status view surfaces open ones
generated: 09-10-2026 03:29
last_updated: 09-10-2026 03:30
project: Pos
project_key: NOKEY
tracking_system: file-system
story_location: 
  C:/Users/DELL/source/repos/Pos/_bmad-output/implementation-artifacts
development_status:
  epic-1: in-progress
  1-1-register-and-verify-a-customer-account: in-progress
  1-2-authenticate-and-end-secure-sessions: backlog
  1-3-recover-access-and-revoke-sessions: backlog
  1-4-create-and-select-an-organization-context: backlog
  1-5-invite-members-and-manage-roles: backlog
  1-6-transfer-ownership-and-govern-account-recovery: backlog
  epic-1-retrospective: optional

  epic-2: backlog
  2-1-explore-product-outcomes-by-scenario-and-role: backlog
  2-2-search-and-filter-the-capability-catalogue: backlog
  2-3-publish-evidence-backed-capability-claims: backlog
  2-4-inspect-compatibility-and-known-limitations: backlog
  2-5-run-the-café-counter-demonstration: backlog
  2-6-run-the-restaurant-service-demonstration: backlog
  epic-2-retrospective: optional

  epic-3: backlog
  3-1-complete-and-resume-a-fit-assessment: backlog
  3-2-receive-an-explainable-fit-result: backlog
  3-3-view-public-vnd-pricing: backlog
  3-4-configure-a-compatible-versioned-offer: backlog
  3-5-reconcile-authoritative-offer-totals: backlog
  3-6-share-or-download-a-fit-and-offer-summary: backlog
  epic-3-retrospective: optional

  epic-4: backlog
  4-1-start-an-eligible-organization-trial: backlog
  4-2-complete-trial-practice-missions: backlog
  4-3-expire-or-revoke-a-trial-safely: backlog
  4-4-preview-the-trial-conversion-manifest: backlog
  4-5-convert-a-trial-idempotently: backlog
  epic-4-retrospective: optional

  epic-5: backlog
  5-1-accept-an-eligible-offer-and-create-an-order: backlog
  5-2-initiate-an-online-payment: backlog
  5-3-reconcile-provider-payment-outcomes: backlog
  5-4-use-assisted-bank-transfer-or-manual-invoicing: backlog
  5-5-review-orders-payments-and-invoices: backlog
  5-6-request-and-resolve-cancellation-refund-or-dispute: backlog
  epic-5-retrospective: optional

  epic-6: backlog
  6-1-provision-a-license-from-a-paid-order: backlog
  6-2-view-and-manage-devices: backlog
  6-3-create-and-revoke-an-activation-grant: backlog
  6-4-redeem-an-activation-grant-atomically: backlog
  6-5-download-a-verified-compatible-release: backlog
  6-6-renew-or-change-licensed-capacity: backlog
  6-7-understand-license-and-offline-grace-states: backlog
  epic-6-retrospective: optional

  epic-7: backlog
  7-1-create-and-resume-a-location-onboarding-plan: backlog
  7-2-complete-assigned-readiness-checks: backlog
  7-3-verify-conditional-deployment-readiness: backlog
  7-4-grant-bounded-onboarding-access: backlog
  7-5-record-a-launch-decision-and-readiness-summary: backlog
  epic-7-retrospective: optional

  epic-8: backlog
  8-1-create-a-contextual-support-request: backlog
  8-2-track-and-resolve-support-work: backlog
  8-3-preview-and-upload-redacted-diagnostics: backlog
  8-4-view-trustworthy-commercial-health: backlog
  8-5-review-renewal-readiness: backlog
  epic-8-retrospective: optional

  epic-9: backlog
  9-1-govern-plans-modules-pricing-and-policies: backlog
  9-2-govern-product-evidence-and-published-content: backlog
  9-3-locate-customer-records-and-enter-audited-support-mode: backlog
  9-4-register-partners-and-assign-engagements: backlog
  9-5-audit-and-monitor-privileged-administration: backlog
  epic-9-retrospective: optional

```

## Untracked file: docs/deployment/COMMERCIAL-PLATFORM.md
```
# Commercial Platform deployment notes

**Applies to:** Commercial Platform Story 1.1 development build · **Schema:** Commercial IdentityAccess initial migration · **Owner:** Deployment · **Last verified:** 2026-09-10 · **Evidence:** Release build and unit tests; PostgreSQL/E2E evidence pending available Docker/Testcontainers.

## Runtime prerequisites

- .NET SDK/runtime aligned with `global.json` (`10.0.303` for development/build evidence).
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

```

## Untracked file: docs/testing/features/COMMERCIAL-ACCOUNT-REGISTRATION.md
```
# Manual feature test — Commercial account registration

**Applies to:** Commercial Platform Story 1.1 development build · **Owner:** QA · **Last verified:** 2026-09-10 · **Automated evidence:** `dotnet test tests/Pos.Commercial.Tests/Pos.Commercial.Tests.csproj -c Release`; PostgreSQL integration and Playwright E2E require Docker/Testcontainers or an approved external PostgreSQL test host.

Use only synthetic identities such as `owner@example.vn`. Never capture real provider tokens, authorization codes, email addresses or customer PII in screenshots, logs or attachments.

## Prerequisites

- .NET SDK `10.0.303` from `global.json`.
- PostgreSQL 18-compatible test database, normally through Testcontainers/Docker.
- Commercial Web configured with `POS_COMMERCIAL_DATABASE` and `Commercial:Oidc:*` test-provider settings.
- Browser capable of 320px, 390px, 1024px and 1440px viewport checks.

## Happy path

1. Start Commercial Web against an empty test database.
2. Open `/account/register?returnUrl=%2Ffit%2Fresume`.
3. Confirm Vietnamese copy explains provider-owned registration and no password storage.
4. Tab to **Tiếp tục đăng ký an toàn** and press Enter.
5. Complete test-provider registration with `email_verified=true`.
6. Verify redirect to `/fit/resume`, exactly one Customer Account, one provider link, one server session, and only the `__Host-bb-commercial` HttpOnly/Secure/SameSite=Lax cookie reaches the browser.
7. Replay the same callback URL; verify no second account/link and a safe failure page.

## Invalid, boundary and recovery cases

- External return URL (`https://evil.example`) returns HTTP 400 with code `identity.registration.invalid` and creates no privileged session.
- Unsupported internal return URL such as `/admin` is rejected or normalized to the safe portal according to the current allowlist.
- Unverified provider identity displays verification guidance and creates no privileged session.
- Provider error, bad/replayed code, invalid issuer/audience/state/nonce or timeout displays generic retry guidance with a correlation ID and no secret values.
- Provider outage remains retryable; only the safe local return intent may be preserved.
- Restart the app after a successful run and verify persisted server-ticket behavior with the same PostgreSQL/Data Protection key ring.

## Accessibility and responsive checks

- Keyboard-only operation reaches and activates the submit button.
- Screen-reader landmarks/headings identify the registration and failure states.
- No serious/critical axe violations on registration pages.
- 320px and 390px layouts do not horizontally scroll.
- 1024px layout at 200% zoom does not horizontally scroll.
- Reduced-motion mode does not depend on animation for state changes.

## Downstream and audit effects

- Later Organization, trial, offer and payment features must treat the account as authenticated only through server-resolved session state.
- Security events contain account ID, event type, UTC time and correlation ID; they must not contain raw claims, codes or tokens.
- No payment, license, invoice, hardware, desktop POS, backup/restore or local order data is changed by this story.

```

## Untracked file: docs/user/COMMERCIAL-ACCOUNT-GUIDE.md
```
# Hướng dẫn tài khoản khách hàng Commercial

**Applies to:** Commercial Platform Story 1.1 development build · **Owner:** Customer Success / Training · **Last verified:** 2026-09-10 · **Evidence:** `tests/Pos.Commercial.Tests`, pending PostgreSQL/Playwright evidence when Docker or an external PostgreSQL test host is available.

## Mục đích

Khách hàng tiềm năng có thể tạo tài khoản Beans & Bills Commercial bằng nhà cung cấp đăng nhập OIDC đã cấu hình. Ứng dụng không nhận, không lưu mật khẩu khách hàng; email phải được nhà cung cấp xác minh trước khi tạo phiên Commercial.

## Luồng thao tác cho nhân viên hướng dẫn

1. Mở trang Commercial và chọn **Tạo tài khoản** hoặc đi tới `/account/register` từ hành trình Fit Assessment, Offer hoặc Trial.
2. Kiểm tra thông báo tiếng Việt: khách hàng sẽ chuyển sang nhà cung cấp danh tính và quay lại hành trình đang làm.
3. Chọn **Tiếp tục đăng ký an toàn**.
4. Khách hàng hoàn tất đăng ký/xác minh email tại nhà cung cấp danh tính.
5. Khi thành công, khách hàng quay lại trang tiếp tục phù hợp. Nếu có lỗi, trang **Chưa thể hoàn tất đăng ký** hiển thị mã tra cứu an toàn.

## Tình huống cần kiểm thử thủ công

- **Thành công:** email đã xác minh tạo đúng một tài khoản và quay lại hành trình nội bộ hợp lệ.
- **Liên kết quay lại không hợp lệ:** URL bên ngoài hoặc khu vực chưa cho phép bị từ chối; không tạo phiên.
- **Email chưa xác minh:** hướng dẫn khách xác minh email rồi thử lại; không nói tài khoản có tồn tại hay không.
- **Nhà cung cấp gián đoạn:** thử lại sau; chỉ ghi nhận mã tra cứu, không yêu cầu mã đăng nhập/token.
- **Khả năng truy cập:** dùng bàn phím, trình đọc màn hình, reduced motion, 200% zoom và chiều rộng 320px trở lên.
- **Khởi động lại:** phiên là cookie opaque phía máy chủ; sau restart chỉ coi là hợp lệ nếu kho PostgreSQL và Data Protection key ring còn nguyên.
- **Dọn dẹp:** xóa dữ liệu test trong database test theo quy trình môi trường; không dùng email/PII thật.

## Lưu ý hỗ trợ

Không yêu cầu khách gửi mật khẩu, authorization code, token, ảnh màn hình có email đầy đủ hoặc dữ liệu nhà cung cấp. Chỉ thu thập mã tra cứu hiển thị và thời điểm lỗi qua kênh hỗ trợ được phê duyệt.

```

## Untracked file: global.json
```
{
  "sdk": {
    "version": "10.0.303",
    "rollForward": "latestPatch",
    "allowPrerelease": false
  }
}

```

## Untracked file: package-lock.json
```
{
  "name": "beans-and-bills-commercial-build",
  "lockfileVersion": 3,
  "requires": true,
  "packages": {
    "": {
      "name": "beans-and-bills-commercial-build",
      "devDependencies": {
        "@tailwindcss/cli": "4.3.3"
      }
    },
    "node_modules/@jridgewell/gen-mapping": {
      "version": "0.3.13",
      "resolved": "https://registry.npmjs.org/@jridgewell/gen-mapping/-/gen-mapping-0.3.13.tgz",
      "integrity": "sha512-2kkt/7niJ6MgEPxF0bYdQ6etZaA+fQvDcLKckhy1yIQOzaoKjBBjSj63/aLVjYE3qhRt5dvM+uUyfCg6UKCBbA==",
      "dev": true,
      "license": "MIT",
      "dependencies": {
        "@jridgewell/sourcemap-codec": "^1.5.0",
        "@jridgewell/trace-mapping": "^0.3.24"
      }
    },
    "node_modules/@jridgewell/remapping": {
      "version": "2.3.5",
      "resolved": "https://registry.npmjs.org/@jridgewell/remapping/-/remapping-2.3.5.tgz",
      "integrity": "sha512-LI9u/+laYG4Ds1TDKSJW2YPrIlcVYOwi2fUC6xB43lueCjgxV4lffOCZCtYFiH6TNOX+tQKXx97T4IKHbhyHEQ==",
      "dev": true,
      "license": "MIT",
      "dependencies": {
        "@jridgewell/gen-mapping": "^0.3.5",
        "@jridgewell/trace-mapping": "^0.3.24"
      }
    },
    "node_modules/@jridgewell/resolve-uri": {
      "version": "3.1.2",
      "resolved": "https://registry.npmjs.org/@jridgewell/resolve-uri/-/resolve-uri-3.1.2.tgz",
      "integrity": "sha512-bRISgCIjP20/tbWSPWMEi54QVPRZExkuD9lJL+UIxUKtwVJA8wW1Trb1jMs1RFXo1CBTNZ/5hpC9QvmKWdopKw==",
      "dev": true,
      "license": "MIT",
      "engines": {
        "node": ">=6.0.0"
      }
    },
    "node_modules/@jridgewell/sourcemap-codec": {
      "version": "1.6.0",
      "resolved": "https://registry.npmjs.org/@jridgewell/sourcemap-codec/-/sourcemap-codec-1.6.0.tgz",
      "integrity": "sha512-T7jf+5zgsZHwNJ4lvQ7/aezbyk0nNX+zJVWpmHA7VYsEx7a7qr5Rg5IbtJFqkgze5Y2sruq1RUY8Q837Od7iFw==",
      "dev": true,
      "license": "MIT"
    },
    "node_modules/@jridgewell/trace-mapping": {
      "version": "0.3.31",
      "resolved": "https://registry.npmjs.org/@jridgewell/trace-mapping/-/trace-mapping-0.3.31.tgz",
      "integrity": "sha512-zzNR+SdQSDJzc8joaeP8QQoCQr8NuYx2dIIytl1QeBEZHJ9uW6hebsrYgbz8hJwUQao3TWCMtmfV8Nu1twOLAw==",
      "dev": true,
      "license": "MIT",
      "dependencies": {
        "@jridgewell/resolve-uri": "^3.1.0",
        "@jridgewell/sourcemap-codec": "^1.4.14"
      }
    },
    "node_modules/@parcel/watcher": {
      "version": "2.5.1",
      "resolved": "https://registry.npmjs.org/@parcel/watcher/-/watcher-2.5.1.tgz",
      "integrity": "sha512-dfUnCxiN9H4ap84DvD2ubjw+3vUNpstxa0TneY/Paat8a3R4uQZDLSvWjmznAY/DoahqTHl9V46HF/Zs3F29pg==",
      "dev": true,
      "hasInstallScript": true,
      "license": "MIT",
      "dependencies": {
        "detect-libc": "^1.0.3",
        "is-glob": "^4.0.3",
        "micromatch": "^4.0.5",
        "node-addon-api": "^7.0.0"
      },
      "engines": {
        "node": ">= 10.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      },
      "optionalDependencies": {
        "@parcel/watcher-android-arm64": "2.5.1",
        "@parcel/watcher-darwin-arm64": "2.5.1",
        "@parcel/watcher-darwin-x64": "2.5.1",
        "@parcel/watcher-freebsd-x64": "2.5.1",
        "@parcel/watcher-linux-arm-glibc": "2.5.1",
        "@parcel/watcher-linux-arm-musl": "2.5.1",
        "@parcel/watcher-linux-arm64-glibc": "2.5.1",
        "@parcel/watcher-linux-arm64-musl": "2.5.1",
        "@parcel/watcher-linux-x64-glibc": "2.5.1",
        "@parcel/watcher-linux-x64-musl": "2.5.1",
        "@parcel/watcher-win32-arm64": "2.5.1",
        "@parcel/watcher-win32-ia32": "2.5.1",
        "@parcel/watcher-win32-x64": "2.5.1"
      }
    },
    "node_modules/@parcel/watcher-android-arm64": {
      "version": "2.5.1",
      "resolved": "https://registry.npmjs.org/@parcel/watcher-android-arm64/-/watcher-android-arm64-2.5.1.tgz",
      "integrity": "sha512-KF8+j9nNbUN8vzOFDpRMsaKBHZ/mcjEjMToVMJOhTozkDonQFFrRcfdLWn6yWKCmJKmdVxSgHiYvTCef4/qcBA==",
      "cpu": [
        "arm64"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "android"
      ],
      "engines": {
        "node": ">= 10.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/@parcel/watcher-darwin-arm64": {
      "version": "2.5.1",
      "resolved": "https://registry.npmjs.org/@parcel/watcher-darwin-arm64/-/watcher-darwin-arm64-2.5.1.tgz",
      "integrity": "sha512-eAzPv5osDmZyBhou8PoF4i6RQXAfeKL9tjb3QzYuccXFMQU0ruIc/POh30ePnaOyD1UXdlKguHBmsTs53tVoPw==",
      "cpu": [
        "arm64"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "darwin"
      ],
      "engines": {
        "node": ">= 10.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/@parcel/watcher-darwin-x64": {
      "version": "2.5.1",
      "resolved": "https://registry.npmjs.org/@parcel/watcher-darwin-x64/-/watcher-darwin-x64-2.5.1.tgz",
      "integrity": "sha512-1ZXDthrnNmwv10A0/3AJNZ9JGlzrF82i3gNQcWOzd7nJ8aj+ILyW1MTxVk35Db0u91oD5Nlk9MBiujMlwmeXZg==",
      "cpu": [
        "x64"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "darwin"
      ],
      "engines": {
        "node": ">= 10.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/@parcel/watcher-freebsd-x64": {
      "version": "2.5.1",
      "resolved": "https://registry.npmjs.org/@parcel/watcher-freebsd-x64/-/watcher-freebsd-x64-2.5.1.tgz",
      "integrity": "sha512-SI4eljM7Flp9yPuKi8W0ird8TI/JK6CSxju3NojVI6BjHsTyK7zxA9urjVjEKJ5MBYC+bLmMcbAWlZ+rFkLpJQ==",
      "cpu": [
        "x64"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "freebsd"
      ],
      "engines": {
        "node": ">= 10.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/@parcel/watcher-linux-arm-glibc": {
      "version": "2.5.1",
      "resolved": "https://registry.npmjs.org/@parcel/watcher-linux-arm-glibc/-/watcher-linux-arm-glibc-2.5.1.tgz",
      "integrity": "sha512-RCdZlEyTs8geyBkkcnPWvtXLY44BCeZKmGYRtSgtwwnHR4dxfHRG3gR99XdMEdQ7KeiDdasJwwvNSF5jKtDwdA==",
      "cpu": [
        "arm"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "linux"
      ],
      "engines": {
        "node": ">= 10.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/@parcel/watcher-linux-arm-musl": {
      "version": "2.5.1",
      "resolved": "https://registry.npmjs.org/@parcel/watcher-linux-arm-musl/-/watcher-linux-arm-musl-2.5.1.tgz",
      "integrity": "sha512-6E+m/Mm1t1yhB8X412stiKFG3XykmgdIOqhjWj+VL8oHkKABfu/gjFj8DvLrYVHSBNC+/u5PeNrujiSQ1zwd1Q==",
      "cpu": [
        "arm"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "linux"
      ],
      "engines": {
        "node": ">= 10.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/@parcel/watcher-linux-arm64-glibc": {
      "version": "2.5.1",
      "resolved": "https://registry.npmjs.org/@parcel/watcher-linux-arm64-glibc/-/watcher-linux-arm64-glibc-2.5.1.tgz",
      "integrity": "sha512-LrGp+f02yU3BN9A+DGuY3v3bmnFUggAITBGriZHUREfNEzZh/GO06FF5u2kx8x+GBEUYfyTGamol4j3m9ANe8w==",
      "cpu": [
        "arm64"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "linux"
      ],
      "engines": {
        "node": ">= 10.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/@parcel/watcher-linux-arm64-musl": {
      "version": "2.5.1",
      "resolved": "https://registry.npmjs.org/@parcel/watcher-linux-arm64-musl/-/watcher-linux-arm64-musl-2.5.1.tgz",
      "integrity": "sha512-cFOjABi92pMYRXS7AcQv9/M1YuKRw8SZniCDw0ssQb/noPkRzA+HBDkwmyOJYp5wXcsTrhxO0zq1U11cK9jsFg==",
      "cpu": [
        "arm64"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "linux"
      ],
      "engines": {
        "node": ">= 10.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/@parcel/watcher-linux-x64-glibc": {
      "version": "2.5.1",
      "resolved": "https://registry.npmjs.org/@parcel/watcher-linux-x64-glibc/-/watcher-linux-x64-glibc-2.5.1.tgz",
      "integrity": "sha512-GcESn8NZySmfwlTsIur+49yDqSny2IhPeZfXunQi48DMugKeZ7uy1FX83pO0X22sHntJ4Ub+9k34XQCX+oHt2A==",
      "cpu": [
        "x64"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "linux"
      ],
      "engines": {
        "node": ">= 10.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/@parcel/watcher-linux-x64-musl": {
      "version": "2.5.1",
      "resolved": "https://registry.npmjs.org/@parcel/watcher-linux-x64-musl/-/watcher-linux-x64-musl-2.5.1.tgz",
      "integrity": "sha512-n0E2EQbatQ3bXhcH2D1XIAANAcTZkQICBPVaxMeaCVBtOpBZpWJuf7LwyWPSBDITb7In8mqQgJ7gH8CILCURXg==",
      "cpu": [
        "x64"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "linux"
      ],
      "engines": {
        "node": ">= 10.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/@parcel/watcher-win32-arm64": {
      "version": "2.5.1",
      "resolved": "https://registry.npmjs.org/@parcel/watcher-win32-arm64/-/watcher-win32-arm64-2.5.1.tgz",
      "integrity": "sha512-RFzklRvmc3PkjKjry3hLF9wD7ppR4AKcWNzH7kXR7GUe0Igb3Nz8fyPwtZCSquGrhU5HhUNDr/mKBqj7tqA2Vw==",
      "cpu": [
        "arm64"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "win32"
      ],
      "engines": {
        "node": ">= 10.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/@parcel/watcher-win32-ia32": {
      "version": "2.5.1",
      "resolved": "https://registry.npmjs.org/@parcel/watcher-win32-ia32/-/watcher-win32-ia32-2.5.1.tgz",
      "integrity": "sha512-c2KkcVN+NJmuA7CGlaGD1qJh1cLfDnQsHjE89E60vUEMlqduHGCdCLJCID5geFVM0dOtA3ZiIO8BoEQmzQVfpQ==",
      "cpu": [
        "ia32"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "win32"
      ],
      "engines": {
        "node": ">= 10.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/@parcel/watcher-win32-x64": {
      "version": "2.5.1",
      "resolved": "https://registry.npmjs.org/@parcel/watcher-win32-x64/-/watcher-win32-x64-2.5.1.tgz",
      "integrity": "sha512-9lHBdJITeNR++EvSQVUcaZoWupyHfXe1jZvGZ06O/5MflPcuPLtEphScIBL+AiCWBO46tDSHzWyD0uDmmZqsgA==",
      "cpu": [
        "x64"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "win32"
      ],
      "engines": {
        "node": ">= 10.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/@tailwindcss/cli": {
      "version": "4.3.3",
      "resolved": "https://registry.npmjs.org/@tailwindcss/cli/-/cli-4.3.3.tgz",
      "integrity": "sha512-ZvS/n1ZHOBKcVlhkt8l5NNr1EDXk1NboYO5CYDOs6NUmvT9z6bzkwsosaJftY57T/3gWNzWMJzIXLodZC8ssdw==",
      "dev": true,
      "license": "MIT",
      "dependencies": {
        "@parcel/watcher": "2.5.1",
        "@tailwindcss/node": "4.3.3",
        "@tailwindcss/oxide": "4.3.3",
        "enhanced-resolve": "^5.24.1",
        "mri": "^1.2.0",
        "picocolors": "^1.1.1",
        "tailwindcss": "4.3.3"
      },
      "bin": {
        "tailwindcss": "dist/index.mjs"
      }
    },
    "node_modules/@tailwindcss/node": {
      "version": "4.3.3",
      "resolved": "https://registry.npmjs.org/@tailwindcss/node/-/node-4.3.3.tgz",
      "integrity": "sha512-/T8IKEsf9VTU6tLjgC7+sv2mOPtQxzE2jMw7u4Tt40Tx+QSZxpzh95/H6cMKoja9XuW7iMdLJYBB0o9G1CaAgg==",
      "dev": true,
      "license": "MIT",
      "dependencies": {
        "@jridgewell/remapping": "^2.3.5",
        "enhanced-resolve": "^5.24.1",
        "jiti": "^2.7.0",
        "lightningcss": "1.32.0",
        "magic-string": "^0.30.21",
        "source-map-js": "^1.2.1",
        "tailwindcss": "4.3.3"
      }
    },
    "node_modules/@tailwindcss/oxide": {
      "version": "4.3.3",
      "resolved": "https://registry.npmjs.org/@tailwindcss/oxide/-/oxide-4.3.3.tgz",
      "integrity": "sha512-krXjAikiaFSPaK/FkAQT5UTx3VormQaiZ5hBFlJZ9UFQGB/rwg1MZIhHAG9smMQRTdyJxP6Qt5MwMtdyU5FWrA==",
      "dev": true,
      "license": "MIT",
      "engines": {
        "node": ">= 20"
      },
      "optionalDependencies": {
        "@tailwindcss/oxide-android-arm64": "4.3.3",
        "@tailwindcss/oxide-darwin-arm64": "4.3.3",
        "@tailwindcss/oxide-darwin-x64": "4.3.3",
        "@tailwindcss/oxide-freebsd-x64": "4.3.3",
        "@tailwindcss/oxide-linux-arm-gnueabihf": "4.3.3",
        "@tailwindcss/oxide-linux-arm64-gnu": "4.3.3",
        "@tailwindcss/oxide-linux-arm64-musl": "4.3.3",
        "@tailwindcss/oxide-linux-x64-gnu": "4.3.3",
        "@tailwindcss/oxide-linux-x64-musl": "4.3.3",
        "@tailwindcss/oxide-wasm32-wasi": "4.3.3",
        "@tailwindcss/oxide-win32-arm64-msvc": "4.3.3",
        "@tailwindcss/oxide-win32-x64-msvc": "4.3.3"
      }
    },
    "node_modules/@tailwindcss/oxide-android-arm64": {
      "version": "4.3.3",
      "resolved": "https://registry.npmjs.org/@tailwindcss/oxide-android-arm64/-/oxide-android-arm64-4.3.3.tgz",
      "integrity": "sha512-Y85A2gmPSkl5Ve5qR86GL4HT509cFqQh1aes9p3sSkyTPwt0Pppf3GkwGe4JPACcRYjgJIEhQgM6dBClnr0NYw==",
      "cpu": [
        "arm64"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "android"
      ],
      "engines": {
        "node": ">= 20"
      }
    },
    "node_modules/@tailwindcss/oxide-darwin-arm64": {
      "version": "4.3.3",
      "resolved": "https://registry.npmjs.org/@tailwindcss/oxide-darwin-arm64/-/oxide-darwin-arm64-4.3.3.tgz",
      "integrity": "sha512-BiaWatpBcERQFDlOjRDpIVXuFK5PJez5SA4JMg6VYZdBYU+qKfV/vqjcIs+IYmtitf1xYQZTwXvU/8y4lfZUGw==",
      "cpu": [
        "arm64"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "darwin"
      ],
      "engines": {
        "node": ">= 20"
      }
    },
    "node_modules/@tailwindcss/oxide-darwin-x64": {
      "version": "4.3.3",
      "resolved": "https://registry.npmjs.org/@tailwindcss/oxide-darwin-x64/-/oxide-darwin-x64-4.3.3.tgz",
      "integrity": "sha512-fAeUqfV5ndhxRwai8cXGzdLvul9utWOmeTkv69unv4ZXixjn61Z+p9lCWdwOwA3TYboG3BwdVuN/RDjhBRl0mw==",
      "cpu": [
        "x64"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "darwin"
      ],
      "engines": {
        "node": ">= 20"
      }
    },
    "node_modules/@tailwindcss/oxide-freebsd-x64": {
      "version": "4.3.3",
      "resolved": "https://registry.npmjs.org/@tailwindcss/oxide-freebsd-x64/-/oxide-freebsd-x64-4.3.3.tgz",
      "integrity": "sha512-iyf5bV6+wnAlflVeEy7R25dupxTNECZN5QMI0qNT6eT+EgaGdZcKhGkr5SdoaWiLJ3spLqIY9VCeSGrwmtg4kw==",
      "cpu": [
        "x64"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "freebsd"
      ],
      "engines": {
        "node": ">= 20"
      }
    },
    "node_modules/@tailwindcss/oxide-linux-arm-gnueabihf": {
      "version": "4.3.3",
      "resolved": "https://registry.npmjs.org/@tailwindcss/oxide-linux-arm-gnueabihf/-/oxide-linux-arm-gnueabihf-4.3.3.tgz",
      "integrity": "sha512-aAYUprJAJQWWbRrPvtjdroZ56Md+JM8pMiopS6xGEwDfLhqj+2ver2p4nU4Mb3CRqcMmNBjo8KkUgcxhkzVQGQ==",
      "cpu": [
        "arm"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "linux"
      ],
      "engines": {
        "node": ">= 20"
      }
    },
    "node_modules/@tailwindcss/oxide-linux-arm64-gnu": {
      "version": "4.3.3",
      "resolved": "https://registry.npmjs.org/@tailwindcss/oxide-linux-arm64-gnu/-/oxide-linux-arm64-gnu-4.3.3.tgz",
      "integrity": "sha512-nDxldcEENOxZRzC2uu9jrutZdAAQtb+8WWDCSnWL1zvBk1+FN+x6MtDViPB5AJMfttVCUhehGWus3XBPgatM/w==",
      "cpu": [
        "arm64"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "linux"
      ],
      "engines": {
        "node": ">= 20"
      }
    },
    "node_modules/@tailwindcss/oxide-linux-arm64-musl": {
      "version": "4.3.3",
      "resolved": "https://registry.npmjs.org/@tailwindcss/oxide-linux-arm64-musl/-/oxide-linux-arm64-musl-4.3.3.tgz",
      "integrity": "sha512-Md44bD6veX/PC5iyF8cDVnw4HBIANZepRZZ7a8DQOvkfo5WUBwcp6iAuCUz23u+4SUkhJlD3eL7hNdW8ezd/kA==",
      "cpu": [
        "arm64"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "linux"
      ],
      "engines": {
        "node": ">= 20"
      }
    },
    "node_modules/@tailwindcss/oxide-linux-x64-gnu": {
      "version": "4.3.3",
      "resolved": "https://registry.npmjs.org/@tailwindcss/oxide-linux-x64-gnu/-/oxide-linux-x64-gnu-4.3.3.tgz",
      "integrity": "sha512-tx7us1muwOKAKWao2v/GaafFeQboE6aj88vC6ziN2NCGcRm8gWUhwjzg+YdVB1e4boAtdtma4L43onunI6NS4w==",
      "cpu": [
        "x64"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "linux"
      ],
      "engines": {
        "node": ">= 20"
      }
    },
    "node_modules/@tailwindcss/oxide-linux-x64-musl": {
      "version": "4.3.3",
      "resolved": "https://registry.npmjs.org/@tailwindcss/oxide-linux-x64-musl/-/oxide-linux-x64-musl-4.3.3.tgz",
      "integrity": "sha512-SJxX60smvHgasZoBy11dX6YRjXJFovwWBoedhbQPOBzgFWBHGB+TVPWB9BxzR7TTxU8FQZAI2AyiNCMzFm8Img==",
      "cpu": [
        "x64"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "linux"
      ],
      "engines": {
        "node": ">= 20"
      }
    },
    "node_modules/@tailwindcss/oxide-wasm32-wasi": {
      "version": "4.3.3",
      "resolved": "https://registry.npmjs.org/@tailwindcss/oxide-wasm32-wasi/-/oxide-wasm32-wasi-4.3.3.tgz",
      "integrity": "sha512-jx1+rPhY/5Ympkktd656HBWEBLxP7dH06losBLjjf5vgCODXvi9KhtftWcMIwTFIDqBr7cRnQkdLnAG+IOlGvQ==",
      "bundleDependencies": [
        "@napi-rs/wasm-runtime",
        "@emnapi/core",
        "@emnapi/runtime",
        "@tybys/wasm-util",
        "@emnapi/wasi-threads",
        "tslib"
      ],
      "cpu": [
        "wasm32"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "dependencies": {
        "@emnapi/core": "^1.11.1",
        "@emnapi/runtime": "^1.11.1",
        "@emnapi/wasi-threads": "^1.2.2",
        "@napi-rs/wasm-runtime": "^1.1.4",
        "@tybys/wasm-util": "^0.10.2",
        "tslib": "^2.8.1"
      },
      "engines": {
        "node": ">=14.0.0"
      }
    },
    "node_modules/@tailwindcss/oxide-wasm32-wasi/node_modules/@emnapi/core": {
      "version": "1.11.1",
      "dev": true,
      "inBundle": true,
      "license": "MIT",
      "optional": true,
      "dependencies": {
        "@emnapi/wasi-threads": "1.2.2",
        "tslib": "^2.4.0"
      }
    },
    "node_modules/@tailwindcss/oxide-wasm32-wasi/node_modules/@emnapi/runtime": {
      "version": "1.11.1",
      "dev": true,
      "inBundle": true,
      "license": "MIT",
      "optional": true,
      "dependencies": {
        "tslib": "^2.4.0"
      }
    },
    "node_modules/@tailwindcss/oxide-wasm32-wasi/node_modules/@emnapi/wasi-threads": {
      "version": "1.2.2",
      "dev": true,
      "inBundle": true,
      "license": "MIT",
      "optional": true,
      "dependencies": {
        "tslib": "^2.4.0"
      }
    },
    "node_modules/@tailwindcss/oxide-wasm32-wasi/node_modules/@napi-rs/wasm-runtime": {
      "version": "1.1.4",
      "dev": true,
      "inBundle": true,
      "license": "MIT",
      "optional": true,
      "dependencies": {
        "@tybys/wasm-util": "^0.10.1"
      },
      "funding": {
        "type": "github",
        "url": "https://github.com/sponsors/Brooooooklyn"
      },
      "peerDependencies": {
        "@emnapi/core": "^1.7.1",
        "@emnapi/runtime": "^1.7.1"
      }
    },
    "node_modules/@tailwindcss/oxide-wasm32-wasi/node_modules/@tybys/wasm-util": {
      "version": "0.10.2",
      "dev": true,
      "inBundle": true,
      "license": "MIT",
      "optional": true,
      "dependencies": {
        "tslib": "^2.4.0"
      }
    },
    "node_modules/@tailwindcss/oxide-wasm32-wasi/node_modules/tslib": {
      "version": "2.8.1",
      "dev": true,
      "inBundle": true,
      "license": "0BSD",
      "optional": true
    },
    "node_modules/@tailwindcss/oxide-win32-arm64-msvc": {
      "version": "4.3.3",
      "resolved": "https://registry.npmjs.org/@tailwindcss/oxide-win32-arm64-msvc/-/oxide-win32-arm64-msvc-4.3.3.tgz",
      "integrity": "sha512-3rc292Ca2ceK6Ulcc/bAVnTs/3nDtoPhyEKlgPv+yQJQi/JS/AMJlqzxvlDacL1nekbrcf6bTqp/jV4qgnPxNQ==",
      "cpu": [
        "arm64"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "win32"
      ],
      "engines": {
        "node": ">= 20"
      }
    },
    "node_modules/@tailwindcss/oxide-win32-x64-msvc": {
      "version": "4.3.3",
      "resolved": "https://registry.npmjs.org/@tailwindcss/oxide-win32-x64-msvc/-/oxide-win32-x64-msvc-4.3.3.tgz",
      "integrity": "sha512-yJ0pwIVc/nYeGoV02WtsN8KYyLQv7kyI2wDnkezyJlGGjkd4QLwDGAwl47YpPJeuI0M0ObaXGSPjvWDPeTPggw==",
      "cpu": [
        "x64"
      ],
      "dev": true,
      "license": "MIT",
      "optional": true,
      "os": [
        "win32"
      ],
      "engines": {
        "node": ">= 20"
      }
    },
    "node_modules/braces": {
      "version": "3.0.3",
      "resolved": "https://registry.npmjs.org/braces/-/braces-3.0.3.tgz",
      "integrity": "sha512-yQbXgO/OSZVD2IsiLlro+7Hf6Q18EJrKSEsdoMzKePKXct3gvD8oLcOQdIzGupr5Fj+EDe8gO/lxc1BzfMpxvA==",
      "dev": true,
      "license": "MIT",
      "dependencies": {
        "fill-range": "^7.1.1"
      },
      "engines": {
        "node": ">=8"
      }
    },
    "node_modules/detect-libc": {
      "version": "1.0.3",
      "resolved": "https://registry.npmjs.org/detect-libc/-/detect-libc-1.0.3.tgz",
      "integrity": "sha512-pGjwhsmsp4kL2RTz08wcOlGN83otlqHeD/Z5T8GXZB+/YcpQ/dgo+lbU8ZsGxV0HIvqqxo9l7mqYwyYMD9bKDg==",
      "dev": true,
      "license": "Apache-2.0",
      "bin": {
        "detect-libc": "bin/detect-libc.js"
      },
      "engines": {
        "node": ">=0.10"
      }
    },
    "node_modules/enhanced-resolve": {
      "version": "5.24.5",
      "resolved": "https://registry.npmjs.org/enhanced-resolve/-/enhanced-resolve-5.24.5.tgz",
      "integrity": "sha512-L1l8TNvomm6UVW5B253AGxQagSQr+vGwhMlrrfRS2qmhx46AMpMVJKQYLvWYbysTMY8VoicOvzHzoHMbyzB+4A==",
      "dev": true,
      "license": "MIT",
      "dependencies": {
        "graceful-fs": "^4.2.4",
        "tapable": "^2.3.3"
      },
      "engines": {
        "node": ">=10.13.0"
      }
    },
    "node_modules/fill-range": {
      "version": "7.1.1",
      "resolved": "https://registry.npmjs.org/fill-range/-/fill-range-7.1.1.tgz",
      "integrity": "sha512-YsGpe3WHLK8ZYi4tWDg2Jy3ebRz2rXowDxnld4bkQB00cc/1Zw9AWnC0i9ztDJitivtQvaI9KaLyKrc+hBW0yg==",
      "dev": true,
      "license": "MIT",
      "dependencies": {
        "to-regex-range": "^5.0.1"
      },
      "engines": {
        "node": ">=8"
      }
    },
    "node_modules/graceful-fs": {
      "version": "4.2.11",
      "resolved": "https://registry.npmjs.org/graceful-fs/-/graceful-fs-4.2.11.tgz",
      "integrity": "sha512-RbJ5/jmFcNNCcDV5o9eTnBLJ/HszWV0P73bc+Ff4nS/rJj+YaS6IGyiOL0VoBYX+l1Wrl3k63h/KrH+nhJ0XvQ==",
      "dev": true,
      "license": "ISC"
    },
    "node_modules/is-extglob": {
      "version": "2.1.1",
      "resolved": "https://registry.npmjs.org/is-extglob/-/is-extglob-2.1.1.tgz",
      "integrity": "sha512-SbKbANkN603Vi4jEZv49LeVJMn4yGwsbzZworEoyEiutsN3nJYdbO36zfhGJ6QEDpOZIFkDtnq5JRxmvl3jsoQ==",
      "dev": true,
      "license": "MIT",
      "engines": {
        "node": ">=0.10.0"
      }
    },
    "node_modules/is-glob": {
      "version": "4.0.3",
      "resolved": "https://registry.npmjs.org/is-glob/-/is-glob-4.0.3.tgz",
      "integrity": "sha512-xelSayHH36ZgE7ZWhli7pW34hNbNl8Ojv5KVmkJD4hBdD3th8Tfk9vYasLM+mXWOZhFkgZfxhLSnrwRr4elSSg==",
      "dev": true,
      "license": "MIT",
      "dependencies": {
        "is-extglob": "^2.1.1"
      },
      "engines": {
        "node": ">=0.10.0"
      }
    },
    "node_modules/is-number": {
      "version": "7.0.0",
      "resolved": "https://registry.npmjs.org/is-number/-/is-number-7.0.0.tgz",
      "integrity": "sha512-41Cifkg6e8TylSpdtTpeLVMqvSBEVzTttHvERD741+pnZ8ANv0004MRL43QKPDlK9cGvNp6NZWZUBlbGXYxxng==",
      "dev": true,
      "license": "MIT",
      "engines": {
        "node": ">=0.12.0"
      }
    },
    "node_modules/jiti": {
      "version": "2.7.0",
      "resolved": "https://registry.npmjs.org/jiti/-/jiti-2.7.0.tgz",
      "integrity": "sha512-AC/7JofJvZGrrneWNaEnJeOLUx+JlGt7tNa0wZiRPT4MY1wmfKjt2+6O2p2uz2+skll8OZZmJMNqeke7kKbNgQ==",
      "dev": true,
      "license": "MIT",
      "bin": {
        "jiti": "lib/jiti-cli.mjs"
      }
    },
    "node_modules/lightningcss": {
      "version": "1.32.0",
      "resolved": "https://registry.npmjs.org/lightningcss/-/lightningcss-1.32.0.tgz",
      "integrity": "sha512-NXYBzinNrblfraPGyrbPoD19C1h9lfI/1mzgWYvXUTe414Gz/X1FD2XBZSZM7rRTrMA8JL3OtAaGifrIKhQ5yQ==",
      "dev": true,
      "license": "MPL-2.0",
      "dependencies": {
        "detect-libc": "^2.0.3"
      },
      "engines": {
        "node": ">= 12.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      },
      "optionalDependencies": {
        "lightningcss-android-arm64": "1.32.0",
        "lightningcss-darwin-arm64": "1.32.0",
        "lightningcss-darwin-x64": "1.32.0",
        "lightningcss-freebsd-x64": "1.32.0",
        "lightningcss-linux-arm-gnueabihf": "1.32.0",
        "lightningcss-linux-arm64-gnu": "1.32.0",
        "lightningcss-linux-arm64-musl": "1.32.0",
        "lightningcss-linux-x64-gnu": "1.32.0",
        "lightningcss-linux-x64-musl": "1.32.0",
        "lightningcss-win32-arm64-msvc": "1.32.0",
        "lightningcss-win32-x64-msvc": "1.32.0"
      }
    },
    "node_modules/lightningcss-android-arm64": {
      "version": "1.32.0",
      "resolved": "https://registry.npmjs.org/lightningcss-android-arm64/-/lightningcss-android-arm64-1.32.0.tgz",
      "integrity": "sha512-YK7/ClTt4kAK0vo6w3X+Pnm0D2cf2vPHbhOXdoNti1Ga0al1P4TBZhwjATvjNwLEBCnKvjJc2jQgHXH0NEwlAg==",
      "cpu": [
        "arm64"
      ],
      "dev": true,
      "license": "MPL-2.0",
      "optional": true,
      "os": [
        "android"
      ],
      "engines": {
        "node": ">= 12.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/lightningcss-darwin-arm64": {
      "version": "1.32.0",
      "resolved": "https://registry.npmjs.org/lightningcss-darwin-arm64/-/lightningcss-darwin-arm64-1.32.0.tgz",
      "integrity": "sha512-RzeG9Ju5bag2Bv1/lwlVJvBE3q6TtXskdZLLCyfg5pt+HLz9BqlICO7LZM7VHNTTn/5PRhHFBSjk5lc4cmscPQ==",
      "cpu": [
        "arm64"
      ],
      "dev": true,
      "license": "MPL-2.0",
      "optional": true,
      "os": [
        "darwin"
      ],
      "engines": {
        "node": ">= 12.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/lightningcss-darwin-x64": {
      "version": "1.32.0",
      "resolved": "https://registry.npmjs.org/lightningcss-darwin-x64/-/lightningcss-darwin-x64-1.32.0.tgz",
      "integrity": "sha512-U+QsBp2m/s2wqpUYT/6wnlagdZbtZdndSmut/NJqlCcMLTWp5muCrID+K5UJ6jqD2BFshejCYXniPDbNh73V8w==",
      "cpu": [
        "x64"
      ],
      "dev": true,
      "license": "MPL-2.0",
      "optional": true,
      "os": [
        "darwin"
      ],
      "engines": {
        "node": ">= 12.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/lightningcss-freebsd-x64": {
      "version": "1.32.0",
      "resolved": "https://registry.npmjs.org/lightningcss-freebsd-x64/-/lightningcss-freebsd-x64-1.32.0.tgz",
      "integrity": "sha512-JCTigedEksZk3tHTTthnMdVfGf61Fky8Ji2E4YjUTEQX14xiy/lTzXnu1vwiZe3bYe0q+SpsSH/CTeDXK6WHig==",
      "cpu": [
        "x64"
      ],
      "dev": true,
      "license": "MPL-2.0",
      "optional": true,
      "os": [
        "freebsd"
      ],
      "engines": {
        "node": ">= 12.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/lightningcss-linux-arm-gnueabihf": {
      "version": "1.32.0",
      "resolved": "https://registry.npmjs.org/lightningcss-linux-arm-gnueabihf/-/lightningcss-linux-arm-gnueabihf-1.32.0.tgz",
      "integrity": "sha512-x6rnnpRa2GL0zQOkt6rts3YDPzduLpWvwAF6EMhXFVZXD4tPrBkEFqzGowzCsIWsPjqSK+tyNEODUBXeeVHSkw==",
      "cpu": [
        "arm"
      ],
      "dev": true,
      "license": "MPL-2.0",
      "optional": true,
      "os": [
        "linux"
      ],
      "engines": {
        "node": ">= 12.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/lightningcss-linux-arm64-gnu": {
      "version": "1.32.0",
      "resolved": "https://registry.npmjs.org/lightningcss-linux-arm64-gnu/-/lightningcss-linux-arm64-gnu-1.32.0.tgz",
      "integrity": "sha512-0nnMyoyOLRJXfbMOilaSRcLH3Jw5z9HDNGfT/gwCPgaDjnx0i8w7vBzFLFR1f6CMLKF8gVbebmkUN3fa/kQJpQ==",
      "cpu": [
        "arm64"
      ],
      "dev": true,
      "license": "MPL-2.0",
      "optional": true,
      "os": [
        "linux"
      ],
      "engines": {
        "node": ">= 12.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/lightningcss-linux-arm64-musl": {
      "version": "1.32.0",
      "resolved": "https://registry.npmjs.org/lightningcss-linux-arm64-musl/-/lightningcss-linux-arm64-musl-1.32.0.tgz",
      "integrity": "sha512-UpQkoenr4UJEzgVIYpI80lDFvRmPVg6oqboNHfoH4CQIfNA+HOrZ7Mo7KZP02dC6LjghPQJeBsvXhJod/wnIBg==",
      "cpu": [
        "arm64"
      ],
      "dev": true,
      "license": "MPL-2.0",
      "optional": true,
      "os": [
        "linux"
      ],
      "engines": {
        "node": ">= 12.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/lightningcss-linux-x64-gnu": {
      "version": "1.32.0",
      "resolved": "https://registry.npmjs.org/lightningcss-linux-x64-gnu/-/lightningcss-linux-x64-gnu-1.32.0.tgz",
      "integrity": "sha512-V7Qr52IhZmdKPVr+Vtw8o+WLsQJYCTd8loIfpDaMRWGUZfBOYEJeyJIkqGIDMZPwPx24pUMfwSxxI8phr/MbOA==",
      "cpu": [
        "x64"
      ],
      "dev": true,
      "license": "MPL-2.0",
      "optional": true,
      "os": [
        "linux"
      ],
      "engines": {
        "node": ">= 12.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/lightningcss-linux-x64-musl": {
      "version": "1.32.0",
      "resolved": "https://registry.npmjs.org/lightningcss-linux-x64-musl/-/lightningcss-linux-x64-musl-1.32.0.tgz",
      "integrity": "sha512-bYcLp+Vb0awsiXg/80uCRezCYHNg1/l3mt0gzHnWV9XP1W5sKa5/TCdGWaR/zBM2PeF/HbsQv/j2URNOiVuxWg==",
      "cpu": [
        "x64"
      ],
      "dev": true,
      "license": "MPL-2.0",
      "optional": true,
      "os": [
        "linux"
      ],
      "engines": {
        "node": ">= 12.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/lightningcss-win32-arm64-msvc": {
      "version": "1.32.0",
      "resolved": "https://registry.npmjs.org/lightningcss-win32-arm64-msvc/-/lightningcss-win32-arm64-msvc-1.32.0.tgz",
      "integrity": "sha512-8SbC8BR40pS6baCM8sbtYDSwEVQd4JlFTOlaD3gWGHfThTcABnNDBda6eTZeqbofalIJhFx0qKzgHJmcPTnGdw==",
      "cpu": [
        "arm64"
      ],
      "dev": true,
      "license": "MPL-2.0",
      "optional": true,
      "os": [
        "win32"
      ],
      "engines": {
        "node": ">= 12.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/lightningcss-win32-x64-msvc": {
      "version": "1.32.0",
      "resolved": "https://registry.npmjs.org/lightningcss-win32-x64-msvc/-/lightningcss-win32-x64-msvc-1.32.0.tgz",
      "integrity": "sha512-Amq9B/SoZYdDi1kFrojnoqPLxYhQ4Wo5XiL8EVJrVsB8ARoC1PWW6VGtT0WKCemjy8aC+louJnjS7U18x3b06Q==",
      "cpu": [
        "x64"
      ],
      "dev": true,
      "license": "MPL-2.0",
      "optional": true,
      "os": [
        "win32"
      ],
      "engines": {
        "node": ">= 12.0.0"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/parcel"
      }
    },
    "node_modules/lightningcss/node_modules/detect-libc": {
      "version": "2.1.2",
      "resolved": "https://registry.npmjs.org/detect-libc/-/detect-libc-2.1.2.tgz",
      "integrity": "sha512-Btj2BOOO83o3WyH59e8MgXsxEQVcarkUOpEYrubB0urwnN10yQ364rsiByU11nZlqWYZm05i/of7io4mzihBtQ==",
      "dev": true,
      "license": "Apache-2.0",
      "engines": {
        "node": ">=8"
      }
    },
    "node_modules/magic-string": {
      "version": "0.30.21",
      "resolved": "https://registry.npmjs.org/magic-string/-/magic-string-0.30.21.tgz",
      "integrity": "sha512-vd2F4YUyEXKGcLHoq+TEyCjxueSeHnFxyyjNp80yg0XV4vUhnDer/lvvlqM/arB5bXQN5K2/3oinyCRyx8T2CQ==",
      "dev": true,
      "license": "MIT",
      "dependencies": {
        "@jridgewell/sourcemap-codec": "^1.5.5"
      }
    },
    "node_modules/micromatch": {
      "version": "4.0.8",
      "resolved": "https://registry.npmjs.org/micromatch/-/micromatch-4.0.8.tgz",
      "integrity": "sha512-PXwfBhYu0hBCPw8Dn0E+WDYb7af3dSLVWKi3HGv84IdF4TyFoC0ysxFd0Goxw7nSv4T/PzEJQxsYsEiFCKo2BA==",
      "dev": true,
      "license": "MIT",
      "dependencies": {
        "braces": "^3.0.3",
        "picomatch": "^2.3.1"
      },
      "engines": {
        "node": ">=8.6"
      }
    },
    "node_modules/mri": {
      "version": "1.2.0",
      "resolved": "https://registry.npmjs.org/mri/-/mri-1.2.0.tgz",
      "integrity": "sha512-tzzskb3bG8LvYGFF/mDTpq3jpI6Q9wc3LEmBaghu+DdCssd1FakN7Bc0hVNmEyGq1bq3RgfkCb3cmQLpNPOroA==",
      "dev": true,
      "license": "MIT",
      "engines": {
        "node": ">=4"
      }
    },
    "node_modules/node-addon-api": {
      "version": "7.1.1",
      "resolved": "https://registry.npmjs.org/node-addon-api/-/node-addon-api-7.1.1.tgz",
      "integrity": "sha512-5m3bsyrjFWE1xf7nz7YXdN4udnVtXK6/Yfgn5qnahL6bCkf2yKt4k3nuTKAtT4r3IG8JNR2ncsIMdZuAzJjHQQ==",
      "dev": true,
      "license": "MIT"
    },
    "node_modules/picocolors": {
      "version": "1.1.1",
      "resolved": "https://registry.npmjs.org/picocolors/-/picocolors-1.1.1.tgz",
      "integrity": "sha512-xceH2snhtb5M9liqDsmEw56le376mTZkEX/jEb/RxNFyegNul7eNslCXP9FDj/Lcu0X8KEyMceP2ntpaHrDEVA==",
      "dev": true,
      "license": "ISC"
    },
    "node_modules/picomatch": {
      "version": "2.3.2",
      "resolved": "https://registry.npmjs.org/picomatch/-/picomatch-2.3.2.tgz",
      "integrity": "sha512-V7+vQEJ06Z+c5tSye8S+nHUfI51xoXIXjHQ99cQtKUkQqqO1kO/KCJUfZXuB47h/YBlDhah2H3hdUGXn8ie0oA==",
      "dev": true,
      "license": "MIT",
      "engines": {
        "node": ">=8.6"
      },
      "funding": {
        "url": "https://github.com/sponsors/jonschlinkert"
      }
    },
    "node_modules/source-map-js": {
      "version": "1.2.1",
      "resolved": "https://registry.npmjs.org/source-map-js/-/source-map-js-1.2.1.tgz",
      "integrity": "sha512-UXWMKhLOwVKb728IUtQPXxfYU+usdybtUrK/8uGE8CQMvrhOpwvzDBwj0QhSL7MQc7vIsISBG8VQ8+IDQxpfQA==",
      "dev": true,
      "license": "BSD-3-Clause",
      "engines": {
        "node": ">=0.10.0"
      }
    },
    "node_modules/tailwindcss": {
      "version": "4.3.3",
      "resolved": "https://registry.npmjs.org/tailwindcss/-/tailwindcss-4.3.3.tgz",
      "integrity": "sha512-gOhV3P7ufE62QDGg1zVaTgCR+EtPv92k2nIhVcVKcLmxT1sUBsQGhnZj175j+MqRt4zLF7ic+sCYjfhxMxj7YQ==",
      "dev": true,
      "license": "MIT"
    },
    "node_modules/tapable": {
      "version": "2.3.3",
      "resolved": "https://registry.npmjs.org/tapable/-/tapable-2.3.3.tgz",
      "integrity": "sha512-uxc/zpqFg6x7C8vOE7lh6Lbda8eEL9zmVm/PLeTPBRhh1xCgdWaQ+J1CUieGpIfm2HdtsUpRv+HshiasBMcc6A==",
      "dev": true,
      "license": "MIT",
      "engines": {
        "node": ">=6"
      },
      "funding": {
        "type": "opencollective",
        "url": "https://opencollective.com/webpack"
      }
    },
    "node_modules/to-regex-range": {
      "version": "5.0.1",
      "resolved": "https://registry.npmjs.org/to-regex-range/-/to-regex-range-5.0.1.tgz",
      "integrity": "sha512-65P7iz6X5yEr1cwcgvQxbbIw7Uk3gOy5dIdtZ4rDveLqhrdJP+Li/Hx6tyK0NEb+2GCyneCMJiGqrADCSNk8sQ==",
      "dev": true,
      "license": "MIT",
      "dependencies": {
        "is-number": "^7.0.0"
      },
      "engines": {
        "node": ">=8.0"
      }
    }
  }
}

```

## Untracked file: package.json
```
{
  "name": "beans-and-bills-commercial-build",
  "private": true,
  "devDependencies": {
    "@tailwindcss/cli": "4.3.3"
  }
}

```

## Untracked file: src/Pos.Commercial.Contracts/IdentityContracts.cs
```
namespace Pos.Commercial.Contracts;

public readonly record struct AccountId(Guid Value)
{
    public static AccountId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString("D");
}

public readonly record struct CorrelationId(string Value)
{
    public static CorrelationId New() => new(Guid.CreateVersion7().ToString("N"));
    public override string ToString() => Value;
}

public sealed record CommercialProblem(
    string Type,
    string Code,
    string Title,
    string SafeDetail,
    string CorrelationId,
    IReadOnlyDictionary<string, string[]>? FieldErrors = null);

public static class CommercialProblemCodes
{
    public const string RegistrationInvalid = "identity.registration.invalid";
    public const string EmailVerificationRequired = "identity.email.verification_required";
    public const string ProviderUnavailable = "identity.provider.unavailable";
}

```

## Untracked file: src/Pos.Commercial.Contracts/Pos.Commercial.Contracts.csproj
```
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
</Project>

```

## Untracked file: src/Pos.Commercial.Contracts/packages.lock.json
```
{
  "version": 2,
  "dependencies": {
    "net10.0": {}
  }
}
```

## Untracked file: src/Pos.Commercial.Infrastructure/IdentityAccess/PostgresIdentityAccessStore.cs
```
using System.Data;
using Microsoft.EntityFrameworkCore;
using Pos.Commercial.Contracts;
using Pos.Commercial.Infrastructure.Persistence;
using Pos.Commercial.Modules.IdentityAccess;

namespace Pos.Commercial.Infrastructure.IdentityAccess;

public sealed class PostgresIdentityAccessStore(IDbContextFactory<CommercialDbContext> contextFactory)
    : IIdentityAccessStore
{
    public async Task<RegisterVerifiedIdentityResult> LinkVerifiedIdentityAsync(
        string issuer,
        string subject,
        string normalizedEmail,
        string displayEmail,
        CorrelationId correlationId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var existing = await db.FederatedIdentityLinks.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Issuer == issuer && x.Subject == subject, cancellationToken);
        if (existing is not null)
            return new(new(existing.AccountId), false);

        var now = DateTimeOffset.UtcNow;
        var account = await db.CustomerAccounts.SingleOrDefaultAsync(
            x => x.NormalizedEmail == normalizedEmail, cancellationToken);
        var created = account is null;
        account ??= new CustomerAccountRow
        {
            Id = Guid.CreateVersion7(),
            NormalizedEmail = normalizedEmail,
            DisplayEmail = displayEmail,
            EmailVerifiedAt = now,
            CreatedAt = now
        };
        if (created) db.CustomerAccounts.Add(account);

        db.FederatedIdentityLinks.Add(new()
        {
            Id = Guid.CreateVersion7(),
            Issuer = issuer,
            Subject = subject,
            AccountId = account.Id,
            LinkedAt = now
        });
        db.SecurityEvents.Add(new()
        {
            EventId = Guid.CreateVersion7(),
            AccountId = account.Id,
            EventType = created ? "customer_account.registered" : "customer_account.identity_linked",
            CorrelationId = correlationId.Value,
            OccurredAt = now
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return new(new(account.Id), created);
        }
        catch (DbUpdateException)
        {
            await tx.RollbackAsync(cancellationToken);
            await using var retryDb = await contextFactory.CreateDbContextAsync(cancellationToken);
            var raced = await retryDb.FederatedIdentityLinks.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Issuer == issuer && x.Subject == subject, cancellationToken);
            if (raced is null) throw;
            return new(new(raced.AccountId), false);
        }
    }
}

```

## Untracked file: src/Pos.Commercial.Infrastructure/IdentityAccess/PostgresTicketStore.cs
```
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Pos.Commercial.Infrastructure.Persistence;

namespace Pos.Commercial.Infrastructure.IdentityAccess;

public sealed class PostgresTicketStore(
    IDbContextFactory<CommercialDbContext> contextFactory,
    IDataProtectionProvider protectionProvider) : ITicketStore
{
    private readonly IDataProtector _protector = protectionProvider.CreateProtector(
        "BeansAndBills.Commercial.ServerSessionTicket.v1");

    public async Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        await UpsertAsync(key, ticket);
        return key;
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket) => UpsertAsync(key, ticket);

    public async Task<AuthenticationTicket?> RetrieveAsync(string key)
    {
        if (!IsValidKey(key)) return null;
        await using var db = await contextFactory.CreateDbContextAsync();
        var hash = Hash(key);
        var row = await db.ServerSessions.SingleOrDefaultAsync(x => x.KeyHash == hash);
        if (row is null || row.RevokedAt is not null || row.ExpiresAt <= DateTimeOffset.UtcNow) return null;

        try
        {
            var serialized = _protector.Unprotect(row.ProtectedTicket);
            row.LastSeenAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            return TicketSerializer.Default.Deserialize(serialized);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    public async Task RemoveAsync(string key)
    {
        if (!IsValidKey(key)) return;
        await using var db = await contextFactory.CreateDbContextAsync();
        var row = await db.ServerSessions.SingleOrDefaultAsync(x => x.KeyHash == Hash(key));
        if (row is null) return;
        row.RevokedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
    }

    private async Task UpsertAsync(string key, AuthenticationTicket ticket)
    {
        if (!IsValidKey(key)) throw new ArgumentException("Invalid opaque session key.", nameof(key));
        await using var db = await contextFactory.CreateDbContextAsync();
        var hash = Hash(key);
        var row = await db.ServerSessions.SingleOrDefaultAsync(x => x.KeyHash == hash);
        var now = DateTimeOffset.UtcNow;
        var protectedTicket = _protector.Protect(TicketSerializer.Default.Serialize(ticket));
        var expires = ticket.Properties.ExpiresUtc ?? now.AddHours(8);
        if (row is null)
        {
            db.ServerSessions.Add(new()
            {
                KeyHash = hash,
                ProtectedTicket = protectedTicket,
                ExpiresAt = expires,
                LastSeenAt = now
            });
        }
        else
        {
            row.ProtectedTicket = protectedTicket;
            row.ExpiresAt = expires;
            row.LastSeenAt = now;
            row.RevokedAt = null;
        }
        await db.SaveChangesAsync();
    }

    private static bool IsValidKey(string key) => key.Length == 64 && key.All(Uri.IsHexDigit);
    private static string Hash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(key))).ToLowerInvariant();
}

```

## Untracked file: src/Pos.Commercial.Infrastructure/Persistence/CommercialDbContext.cs
```
using Microsoft.EntityFrameworkCore;

namespace Pos.Commercial.Infrastructure.Persistence;

public sealed class CommercialDbContext(DbContextOptions<CommercialDbContext> options) : DbContext(options)
{
    public DbSet<CustomerAccountRow> CustomerAccounts => Set<CustomerAccountRow>();
    public DbSet<FederatedIdentityLinkRow> FederatedIdentityLinks => Set<FederatedIdentityLinkRow>();
    public DbSet<ServerSessionRow> ServerSessions => Set<ServerSessionRow>();
    public DbSet<SecurityEventRow> SecurityEvents => Set<SecurityEventRow>();
    public DbSet<DataProtectionKeyRow> DataProtectionKeys => Set<DataProtectionKeyRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CustomerAccountRow>(entity =>
        {
            entity.ToTable("customer_accounts", "identity_access");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.NormalizedEmail).HasMaxLength(320);
            entity.Property(x => x.DisplayEmail).HasMaxLength(320);
            entity.HasIndex(x => x.NormalizedEmail).IsUnique();
        });
        modelBuilder.Entity<FederatedIdentityLinkRow>(entity =>
        {
            entity.ToTable("provider_identity_links", "identity_access");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Issuer).HasMaxLength(512);
            entity.Property(x => x.Subject).HasMaxLength(512);
            entity.HasIndex(x => new { x.Issuer, x.Subject }).IsUnique();
            entity.HasOne<CustomerAccountRow>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ServerSessionRow>(entity =>
        {
            entity.ToTable("server_sessions", "identity_access");
            entity.HasKey(x => x.KeyHash);
            entity.Property(x => x.KeyHash).HasMaxLength(64);
        });
        modelBuilder.Entity<SecurityEventRow>(entity =>
        {
            entity.ToTable("security_events", "platform");
            entity.HasKey(x => x.EventId);
            entity.Property(x => x.EventType).HasMaxLength(128);
            entity.Property(x => x.CorrelationId).HasMaxLength(64);
        });
        modelBuilder.Entity<DataProtectionKeyRow>(entity =>
        {
            entity.ToTable("data_protection_keys", "platform");
            entity.HasKey(x => x.FriendlyName);
            entity.Property(x => x.FriendlyName).HasMaxLength(256);
        });

        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        foreach (var property in entity.GetProperties())
            property.SetColumnName(ToSnakeCase(property.Name));
    }

    private static string ToSnakeCase(string value) =>
        string.Concat(value.Select((character, index) =>
            char.IsUpper(character) && index > 0 ? "_" + char.ToLowerInvariant(character) : char.ToLowerInvariant(character).ToString()));
}

public sealed class CustomerAccountRow
{
    public Guid Id { get; set; }
    public required string NormalizedEmail { get; set; }
    public required string DisplayEmail { get; set; }
    public DateTimeOffset EmailVerifiedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class FederatedIdentityLinkRow
{
    public Guid Id { get; set; }
    public required string Issuer { get; set; }
    public required string Subject { get; set; }
    public Guid AccountId { get; set; }
    public DateTimeOffset LinkedAt { get; set; }
}

public sealed class ServerSessionRow
{
    public required string KeyHash { get; set; }
    public required byte[] ProtectedTicket { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class SecurityEventRow
{
    public Guid EventId { get; set; }
    public Guid? AccountId { get; set; }
    public required string EventType { get; set; }
    public required string CorrelationId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}

public sealed class DataProtectionKeyRow
{
    public required string FriendlyName { get; set; }
    public required string Xml { get; set; }
}

```

## Untracked file: src/Pos.Commercial.Infrastructure/Persistence/Migrations/202609100001_InitialIdentityPlatform.cs
```
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Pos.Commercial.Infrastructure.Persistence.Migrations;

[DbContext(typeof(CommercialDbContext))]
[Migration("202609100001_InitialIdentityPlatform")]
public sealed class InitialIdentityPlatform : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("CREATE SCHEMA IF NOT EXISTS identity_access; CREATE SCHEMA IF NOT EXISTS platform;");
        migrationBuilder.Sql("""
            CREATE TABLE identity_access.customer_accounts (
                id uuid PRIMARY KEY,
                normalized_email varchar(320) NOT NULL UNIQUE,
                display_email varchar(320) NOT NULL,
                email_verified_at timestamptz NOT NULL,
                created_at timestamptz NOT NULL);
            CREATE TABLE identity_access.provider_identity_links (
                id uuid PRIMARY KEY,
                issuer varchar(512) NOT NULL,
                subject varchar(512) NOT NULL,
                account_id uuid NOT NULL REFERENCES identity_access.customer_accounts(id) ON DELETE RESTRICT,
                linked_at timestamptz NOT NULL,
                CONSTRAINT uq_provider_identity_subject UNIQUE (issuer, subject));
            CREATE TABLE identity_access.server_sessions (
                key_hash varchar(64) PRIMARY KEY,
                protected_ticket bytea NOT NULL,
                expires_at timestamptz NOT NULL,
                last_seen_at timestamptz NOT NULL,
                revoked_at timestamptz NULL);
            CREATE INDEX ix_server_sessions_expiry ON identity_access.server_sessions(expires_at);
            CREATE TABLE platform.security_events (
                event_id uuid PRIMARY KEY,
                account_id uuid NULL,
                event_type varchar(128) NOT NULL,
                correlation_id varchar(64) NOT NULL,
                occurred_at timestamptz NOT NULL);
            CREATE TABLE platform.data_protection_keys (
                friendly_name varchar(256) PRIMARY KEY,
                xml text NOT NULL);
            CREATE FUNCTION platform.reject_security_event_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'platform.security_events is append-only'; END $$;
            CREATE TRIGGER security_events_append_only
                BEFORE UPDATE OR DELETE ON platform.security_events
                FOR EACH ROW EXECUTE FUNCTION platform.reject_security_event_mutation();
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Commercial production migrations are forward-only.");
}

```

## Untracked file: src/Pos.Commercial.Infrastructure/Persistence/PostgresXmlRepository.cs
```
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Pos.Commercial.Infrastructure.Persistence;

public sealed class PostgresXmlRepository(IDbContextFactory<CommercialDbContext> contextFactory) : IXmlRepository
{
    public IReadOnlyCollection<XElement> GetAllElements()
    {
        using var db = contextFactory.CreateDbContext();
        return db.DataProtectionKeys.AsNoTracking()
            .Select(x => x.Xml)
            .AsEnumerable()
            .Select(XElement.Parse)
            .ToArray();
    }

    public void StoreElement(XElement element, string friendlyName)
    {
        using var db = contextFactory.CreateDbContext();
        var row = db.DataProtectionKeys.SingleOrDefault(x => x.FriendlyName == friendlyName);
        if (row is null)
            db.DataProtectionKeys.Add(new() { FriendlyName = friendlyName, Xml = element.ToString(SaveOptions.DisableFormatting) });
        else
            row.Xml = element.ToString(SaveOptions.DisableFormatting);
        db.SaveChanges();
    }
}

```

## Untracked file: src/Pos.Commercial.Infrastructure/Pos.Commercial.Infrastructure.csproj
```
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
    <PackageReference Include="Microsoft.EntityFrameworkCore" />
    <PackageReference Include="Microsoft.EntityFrameworkCore.Design">
      <PrivateAssets>all</PrivateAssets>
      <IncludeAssets>runtime; build; native; contentfiles; analyzers; buildtransitive</IncludeAssets>
    </PackageReference>
    <PackageReference Include="Npgsql.EntityFrameworkCore.PostgreSQL" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\Pos.Commercial\Pos.Commercial.csproj" />
    <ProjectReference Include="..\Pos.Commercial.Contracts\Pos.Commercial.Contracts.csproj" />
  </ItemGroup>
</Project>

```

## Untracked file: src/Pos.Commercial.Infrastructure/ServiceCollectionExtensions.cs
```
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pos.Commercial.Infrastructure.IdentityAccess;
using Pos.Commercial.Infrastructure.Persistence;
using Pos.Commercial.Modules.IdentityAccess;

namespace Pos.Commercial.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddCommercialInfrastructure(
        this IServiceCollection services,
        string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Commercial PostgreSQL connection string is required.");

        services.AddPooledDbContextFactory<CommercialDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsAssembly(typeof(CommercialDbContext).Assembly.FullName)));
        services.AddScoped<IIdentityAccessStore, PostgresIdentityAccessStore>();
        services.AddScoped<RegisterVerifiedIdentityHandler>();
        services.AddSingleton<PostgresTicketStore>();
        services.AddSingleton<PostgresXmlRepository>();
        return services;
    }
}

```

## Untracked file: src/Pos.Commercial.Infrastructure/packages.lock.json
```
{
  "version": 2,
  "dependencies": {
    "net10.0": {
      "Microsoft.EntityFrameworkCore": {
        "type": "Direct",
        "requested": "[10.0.12, )",
        "resolved": "10.0.12",
        "contentHash": "e7OrVN8U5yr4kuwdTHWBHGVQIVsGfMkAr0Ej1/BnrS989Q0XBVANpIzNZ2bc1GvMZ0/XwMt5InTnmKskxGy99Q==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore.Abstractions": "10.0.12",
          "Microsoft.EntityFrameworkCore.Analyzers": "10.0.12"
        }
      },
      "Microsoft.EntityFrameworkCore.Design": {
        "type": "Direct",
        "requested": "[10.0.12, )",
        "resolved": "10.0.12",
        "contentHash": "I/IwEkUEUoa62UMJHh2+04oAs+gZz4QEunpZ3MGtAf12PZUcTduZLuGZEp3FAZ7wkmkSThZez41P8tgFj8QYKQ==",
        "dependencies": {
          "Humanizer.Core": "2.14.1",
          "Microsoft.Build.Framework": "18.0.2",
          "Microsoft.CodeAnalysis.CSharp": "5.0.0",
          "Microsoft.CodeAnalysis.CSharp.Workspaces": "5.0.0",
          "Microsoft.CodeAnalysis.Workspaces.MSBuild": "5.0.0",
          "Microsoft.EntityFrameworkCore.Relational": "10.0.12",
          "Microsoft.Extensions.DependencyModel": "10.0.12",
          "Mono.TextTemplating": "3.0.0",
          "Newtonsoft.Json": "13.0.4"
        }
      },
      "Npgsql.EntityFrameworkCore.PostgreSQL": {
        "type": "Direct",
        "requested": "[10.0.3, )",
        "resolved": "10.0.3",
        "contentHash": "IPGrrZnRkuW7OlHDhUESZz4G5DLkW7Nej/O3Cx+0iTsgyU5XJxBgpsvTHLloo3WWuAKKbDHXBvWPVkX1deRh1Q==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore": "[10.0.4, 11.0.0)",
          "Microsoft.EntityFrameworkCore.Relational": "[10.0.4, 11.0.0)",
          "Npgsql": "10.0.3"
        }
      },
      "Humanizer.Core": {
        "type": "Transitive",
        "resolved": "2.14.1",
        "contentHash": "lQKvtaTDOXnoVJ20ibTuSIOf2i0uO0MPbDhd1jm238I+U/2ZnRENj0cktKZhtchBMtCUSRQ5v4xBCUbKNmyVMw=="
      },
      "Microsoft.Build.Framework": {
        "type": "Transitive",
        "resolved": "18.0.2",
        "contentHash": "sOSb+0J4G/jCBW/YqmRuL0eOMXgfw1KQLdC9TkbvfA5xs7uNm+PBQXJCOzSJGXtZcZrtXozcwxPmUiRUbmd7FA=="
      },
      "Microsoft.CodeAnalysis.Analyzers": {
        "type": "Transitive",
        "resolved": "3.11.0",
        "contentHash": "v/EW3UE8/lbEYHoC2Qq7AR/DnmvpgdtAMndfQNmpuIMx/Mto8L5JnuCfdBYtgvalQOtfNCnxFejxuRrryvUTsg=="
      },
      "Microsoft.CodeAnalysis.Common": {
        "type": "Transitive",
        "resolved": "5.0.0",
        "contentHash": "ZXRAdvH6GiDeHRyd3q/km8Z44RoM6FBWHd+gen/la81mVnAdHTEsEkO5J0TCNXBymAcx5UYKt5TvgKBhaLJEow==",
        "dependencies": {
          "Microsoft.CodeAnalysis.Analyzers": "3.11.0"
        }
      },
      "Microsoft.CodeAnalysis.CSharp": {
        "type": "Transitive",
        "resolved": "5.0.0",
        "contentHash": "5DSyJ9bk+ATuDy7fp2Zt0mJStDVKbBoiz1DyfAwSa+k4H4IwykAUcV3URelw5b8/iVbfSaOwkwmPUZH6opZKCw==",
        "dependencies": {
          "Microsoft.CodeAnalysis.Analyzers": "3.11.0",
          "Microsoft.CodeAnalysis.Common": "[5.0.0]"
        }
      },
      "Microsoft.CodeAnalysis.CSharp.Workspaces": {
        "type": "Transitive",
        "resolved": "5.0.0",
        "contentHash": "Al/Q8B+yO8odSqGVpSvrShMFDvlQdIBU//F3E6Rb0YdiLSALE9wh/pvozPNnfmh5HDnvU+mkmSjpz4hQO++jaA==",
        "dependencies": {
          "Humanizer.Core": "2.14.1",
          "Microsoft.CodeAnalysis.Analyzers": "3.11.0",
          "Microsoft.CodeAnalysis.CSharp": "[5.0.0]",
          "Microsoft.CodeAnalysis.Common": "[5.0.0]",
          "Microsoft.CodeAnalysis.Workspaces.Common": "[5.0.0]",
          "System.Composition": "9.0.0"
        }
      },
      "Microsoft.CodeAnalysis.Workspaces.Common": {
        "type": "Transitive",
        "resolved": "5.0.0",
        "contentHash": "ZbUmIvT6lqTNKiv06Jl5wf0MTMi1vQ1oH7ou4CLcs2C/no/L7EhP3T8y3XXvn9VbqMcJaJnEsNA1jwYUMgc5jg==",
        "dependencies": {
          "Humanizer.Core": "2.14.1",
          "Microsoft.CodeAnalysis.Analyzers": "3.11.0",
          "Microsoft.CodeAnalysis.Common": "[5.0.0]",
          "System.Composition": "9.0.0"
        }
      },
      "Microsoft.CodeAnalysis.Workspaces.MSBuild": {
        "type": "Transitive",
        "resolved": "5.0.0",
        "contentHash": "/G+LVoAGMz6Ae8nm+PGLxSw+F5RjYx/J7irbTO5uKAPw1bxHyQJLc/YOnpDxt+EpPtYxvC9wvBsg/kETZp1F9Q==",
        "dependencies": {
          "Humanizer.Core": "2.14.1",
          "Microsoft.Build.Framework": "17.11.31",
          "Microsoft.CodeAnalysis.Analyzers": "3.11.0",
          "Microsoft.CodeAnalysis.Workspaces.Common": "[5.0.0]",
          "Microsoft.VisualStudio.SolutionPersistence": "1.0.52",
          "Newtonsoft.Json": "13.0.3",
          "System.Composition": "9.0.0"
        }
      },
      "Microsoft.EntityFrameworkCore.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "kDrux7T6C3V/YYYe2LXr7x6AEsVyq5Y2YoTE9er1SwbDtap3z1g8RgxNh5eKQVyB4T+DKvBBJ4Ezd/VZzJQJZg=="
      },
      "Microsoft.EntityFrameworkCore.Analyzers": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "Kd4o2oO1A6dfKxjz5LS16QyLtpCFTUiFWwmBABETAXRsSImBdRdWeKjSgbbRhAMiV3a3/nWr95ZtzClT4uaADQ=="
      },
      "Microsoft.Extensions.DependencyModel": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "rDPQVTxh/zMTDF7wHlRqL/jjZbwjAP6315ydBxj51pZW7qkAwGwjoSiMutxYI91xmOE3ZXjAGHbYRqzyJV7Urw=="
      },
      "Microsoft.VisualStudio.SolutionPersistence": {
        "type": "Transitive",
        "resolved": "1.0.52",
        "contentHash": "oNv2JtYXhpdJrX63nibx1JT3uCESOBQ1LAk7Dtz/sr0+laW0KRM6eKp4CZ3MHDR2siIkKsY8MmUkeP5DKkQQ5w=="
      },
      "Mono.TextTemplating": {
        "type": "Transitive",
        "resolved": "3.0.0",
        "contentHash": "YqueG52R/Xej4VVbKuRIodjiAhV0HR/XVbLbNrJhCZnzjnSjgMJ/dCdV0akQQxavX6hp/LC6rqLGLcXeQYU7XA==",
        "dependencies": {
          "System.CodeDom": "6.0.0"
        }
      },
      "Newtonsoft.Json": {
        "type": "Transitive",
        "resolved": "13.0.4",
        "contentHash": "pdgNNMai3zv51W5aq268sujXUyx7SNdE2bj1wZcWjAQrKMFZV260lbqYop1d2GM67JI1huLRwxo9ZqnfF/lC6A=="
      },
      "Npgsql": {
        "type": "Transitive",
        "resolved": "10.0.3",
        "contentHash": "7nb5YzXuvWWJxB0J8DiyL3we+X4FOctZrt0fIBnucOIaIevFEEwGQVZKtiu9olXdlNAK1eNgqSral6r/jlhI4w=="
      },
      "System.CodeDom": {
        "type": "Transitive",
        "resolved": "6.0.0",
        "contentHash": "CPc6tWO1LAer3IzfZufDBRL+UZQcj5uS207NHALQzP84Vp/z6wF0Aa0YZImOQY8iStY0A2zI/e3ihKNPfUm8XA=="
      },
      "System.Composition": {
        "type": "Transitive",
        "resolved": "9.0.0",
        "contentHash": "3Djj70fFTraOarSKmRnmRy/zm4YurICm+kiCtI0dYRqGJnLX6nJ+G3WYuFJ173cAPax/gh96REcbNiVqcrypFQ==",
        "dependencies": {
          "System.Composition.AttributedModel": "9.0.0",
          "System.Composition.Convention": "9.0.0",
          "System.Composition.Hosting": "9.0.0",
          "System.Composition.Runtime": "9.0.0",
          "System.Composition.TypedParts": "9.0.0"
        }
      },
      "System.Composition.AttributedModel": {
        "type": "Transitive",
        "resolved": "9.0.0",
        "contentHash": "iri00l/zIX9g4lHMY+Nz0qV1n40+jFYAmgsaiNn16xvt2RDwlqByNG4wgblagnDYxm3YSQQ0jLlC/7Xlk9CzyA=="
      },
      "System.Composition.Convention": {
        "type": "Transitive",
        "resolved": "9.0.0",
        "contentHash": "+vuqVP6xpi582XIjJi6OCsIxuoTZfR0M7WWufk3uGDeCl3wGW6KnpylUJ3iiXdPByPE0vR5TjJgR6hDLez4FQg==",
        "dependencies": {
          "System.Composition.AttributedModel": "9.0.0"
        }
      },
      "System.Composition.Hosting": {
        "type": "Transitive",
        "resolved": "9.0.0",
        "contentHash": "OFqSeFeJYr7kHxDfaViGM1ymk7d4JxK//VSoNF9Ux0gpqkLsauDZpu89kTHHNdCWfSljbFcvAafGyBoY094btQ==",
        "dependencies": {
          "System.Composition.Runtime": "9.0.0"
        }
      },
      "System.Composition.Runtime": {
        "type": "Transitive",
        "resolved": "9.0.0",
        "contentHash": "w1HOlQY1zsOWYussjFGZCEYF2UZXgvoYnS94NIu2CBnAGMbXFAX8PY8c92KwUItPmowal68jnVLBCzdrWLeEKA=="
      },
      "System.Composition.TypedParts": {
        "type": "Transitive",
        "resolved": "9.0.0",
        "contentHash": "aRZlojCCGEHDKqh43jaDgaVpYETsgd7Nx4g1zwLKMtv4iTo0627715ajEFNpEEBTgLmvZuv8K0EVxc3sM4NWJA==",
        "dependencies": {
          "System.Composition.AttributedModel": "9.0.0",
          "System.Composition.Hosting": "9.0.0",
          "System.Composition.Runtime": "9.0.0"
        }
      },
      "pos.commercial": {
        "type": "Project",
        "dependencies": {
          "Pos.Commercial.Contracts": "[1.0.0, )"
        }
      },
      "pos.commercial.contracts": {
        "type": "Project"
      },
      "Microsoft.EntityFrameworkCore.Relational": {
        "type": "CentralTransitive",
        "requested": "[10.0.12, )",
        "resolved": "10.0.12",
        "contentHash": "OiHmr8XzX96dbgMsYGe8qoqg4KxibdZG2r0QUVJBGktFInOp8IrABe8jvcbo5hrqeWfbwpK7fCEBiEPbY/ik4A==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore": "10.0.12"
        }
      }
    }
  }
}
```

## Untracked file: src/Pos.Commercial.Migrations/Pos.Commercial.Migrations.csproj
```
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.EntityFrameworkCore" />
    <PackageReference Include="Npgsql.EntityFrameworkCore.PostgreSQL" />
    <ProjectReference Include="..\Pos.Commercial.Infrastructure\Pos.Commercial.Infrastructure.csproj" />
  </ItemGroup>
</Project>

```

## Untracked file: src/Pos.Commercial.Migrations/Program.cs
```
using Microsoft.EntityFrameworkCore;
using Pos.Commercial.Infrastructure.Persistence;

var connectionString = Environment.GetEnvironmentVariable("POS_COMMERCIAL_DATABASE")
    ?? throw new InvalidOperationException("POS_COMMERCIAL_DATABASE is required.");
var options = new DbContextOptionsBuilder<CommercialDbContext>()
    .UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(typeof(CommercialDbContext).Assembly.FullName))
    .Options;
await using var db = new CommercialDbContext(options);
await db.Database.MigrateAsync();
Console.WriteLine("Commercial migrations applied.");

```

## Untracked file: src/Pos.Commercial.Migrations/packages.lock.json
```
{
  "version": 2,
  "dependencies": {
    "net10.0": {
      "Microsoft.EntityFrameworkCore": {
        "type": "Direct",
        "requested": "[10.0.12, )",
        "resolved": "10.0.12",
        "contentHash": "e7OrVN8U5yr4kuwdTHWBHGVQIVsGfMkAr0Ej1/BnrS989Q0XBVANpIzNZ2bc1GvMZ0/XwMt5InTnmKskxGy99Q==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore.Abstractions": "10.0.12",
          "Microsoft.EntityFrameworkCore.Analyzers": "10.0.12",
          "Microsoft.Extensions.Caching.Memory": "10.0.12",
          "Microsoft.Extensions.Logging": "10.0.12"
        }
      },
      "Npgsql.EntityFrameworkCore.PostgreSQL": {
        "type": "Direct",
        "requested": "[10.0.3, )",
        "resolved": "10.0.3",
        "contentHash": "IPGrrZnRkuW7OlHDhUESZz4G5DLkW7Nej/O3Cx+0iTsgyU5XJxBgpsvTHLloo3WWuAKKbDHXBvWPVkX1deRh1Q==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore": "[10.0.4, 11.0.0)",
          "Microsoft.EntityFrameworkCore.Relational": "[10.0.4, 11.0.0)",
          "Npgsql": "10.0.3"
        }
      },
      "Microsoft.EntityFrameworkCore.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "kDrux7T6C3V/YYYe2LXr7x6AEsVyq5Y2YoTE9er1SwbDtap3z1g8RgxNh5eKQVyB4T+DKvBBJ4Ezd/VZzJQJZg=="
      },
      "Microsoft.EntityFrameworkCore.Analyzers": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "Kd4o2oO1A6dfKxjz5LS16QyLtpCFTUiFWwmBABETAXRsSImBdRdWeKjSgbbRhAMiV3a3/nWr95ZtzClT4uaADQ=="
      },
      "Microsoft.Extensions.Caching.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "sI3A6MUAyZwccLnwq0cXuRmC3WBtXieimBWafXSfhRJ4jnM2uGVXrqImDDVyW27u4vVaTOGlJxNJd8d1FGvCNQ==",
        "dependencies": {
          "Microsoft.Extensions.Primitives": "10.0.12"
        }
      },
      "Microsoft.Extensions.Caching.Memory": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "fhC3DHcBcFF4bXvHIxFtXJYNut7q7ZItqNFcgWfrIgmpVImlcEKNHhE7ztpNSPJYMHYYStS5QGND2I5mC26yeA==",
        "dependencies": {
          "Microsoft.Extensions.Caching.Abstractions": "10.0.12",
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12",
          "Microsoft.Extensions.Logging.Abstractions": "10.0.12",
          "Microsoft.Extensions.Options": "10.0.12",
          "Microsoft.Extensions.Primitives": "10.0.12"
        }
      },
      "Microsoft.Extensions.Configuration.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "8xaGcvS/qZ1otoxPQCEJkNva389CVL/plNcvIETZhQTETYdRkYDPEYhUMoAGONo4FU45ufdfE0j29AfWVVj0wA==",
        "dependencies": {
          "Microsoft.Extensions.Primitives": "10.0.12"
        }
      },
      "Microsoft.Extensions.DependencyInjection": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "lXyK2O5GoYvfxW8eCFcD16JFbcoSTM1sJkAM0UHS1jZyl9NYMW64Tqm6OQFT0IDBjZi+xHt95/Zg+nxZhGFhZg==",
        "dependencies": {
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12"
        }
      },
      "Microsoft.Extensions.DependencyInjection.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "9/qymSh7hVDMGTGwrLz8MRp5zRyXy9adGDOs4HwRdnLil3oZGYuWeZjbmHgCQ9BL1qBroVfgUK3U/nb61617Cw=="
      },
      "Microsoft.Extensions.Logging": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "6I46fTPfgYkrjRYfRXbho9WOvOelTnNjWuZws/hzGHDASH1LEJeA4VKK9k3wJvido8o7jJSB5WkMTonX7HM1bA==",
        "dependencies": {
          "Microsoft.Extensions.DependencyInjection": "10.0.12",
          "Microsoft.Extensions.Logging.Abstractions": "10.0.12",
          "Microsoft.Extensions.Options": "10.0.12"
        }
      },
      "Microsoft.Extensions.Logging.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "+24lC4plfbEDNfLAdTV/SWKS7dW+16X4HdydO3R++134kSNTzcbYA4KpR1Hdh6uWisB8Za3AzwyOn+K+NxWIug==",
        "dependencies": {
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12"
        }
      },
      "Microsoft.Extensions.Options": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "TDYD33TSRpXKZWlmTXNlj5kCihxatmv2Ec1u6C+bMYLphCS7PoSLE9Pjd/nunDoE7yETk+LLKjVJX78HYtWjpA==",
        "dependencies": {
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12",
          "Microsoft.Extensions.Primitives": "10.0.12"
        }
      },
      "Microsoft.Extensions.Primitives": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "dYfCLR52UA+3DL7C4I/pvSaRPkNqxrUAQmbFL2u0zvYKKzqgrFCJl08Df+F1aYc8leu9JvpC9bsURUdpExcBXQ=="
      },
      "Npgsql": {
        "type": "Transitive",
        "resolved": "10.0.3",
        "contentHash": "7nb5YzXuvWWJxB0J8DiyL3we+X4FOctZrt0fIBnucOIaIevFEEwGQVZKtiu9olXdlNAK1eNgqSral6r/jlhI4w==",
        "dependencies": {
          "Microsoft.Extensions.Logging.Abstractions": "10.0.0"
        }
      },
      "pos.commercial": {
        "type": "Project",
        "dependencies": {
          "Pos.Commercial.Contracts": "[1.0.0, )"
        }
      },
      "pos.commercial.contracts": {
        "type": "Project"
      },
      "pos.commercial.infrastructure": {
        "type": "Project",
        "dependencies": {
          "Microsoft.EntityFrameworkCore": "[10.0.12, )",
          "Npgsql.EntityFrameworkCore.PostgreSQL": "[10.0.3, )",
          "Pos.Commercial": "[1.0.0, )",
          "Pos.Commercial.Contracts": "[1.0.0, )"
        }
      },
      "Microsoft.EntityFrameworkCore.Relational": {
        "type": "CentralTransitive",
        "requested": "[10.0.12, )",
        "resolved": "10.0.12",
        "contentHash": "OiHmr8XzX96dbgMsYGe8qoqg4KxibdZG2r0QUVJBGktFInOp8IrABe8jvcbo5hrqeWfbwpK7fCEBiEPbY/ik4A==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore": "10.0.12",
          "Microsoft.Extensions.Caching.Memory": "10.0.12",
          "Microsoft.Extensions.Configuration.Abstractions": "10.0.12",
          "Microsoft.Extensions.Logging": "10.0.12"
        }
      }
    }
  }
}
```

## Untracked file: src/Pos.Commercial.Web/Components/App.razor
```
<!DOCTYPE html>
<html lang="vi" data-density="compact">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1" />
    <meta name="color-scheme" content="light" />
    <base href="/" />
    <link rel="stylesheet" href="fonts.css" />
    <link rel="stylesheet" href="app.css" />
    <link rel="stylesheet" href="brand.css" />
    <link rel="stylesheet" href="compact.css" />
    <HeadOutlet />
</head>
<body class="bg-background text-foreground antialiased">
    <Routes />
</body>
</html>

```

## Untracked file: src/Pos.Commercial.Web/Components/Layout/CommercialLayout.razor
```
@inherits LayoutComponentBase

<div class="min-h-screen bg-background">
    <header class="border-b border-border bg-background">
        <div class="mx-auto flex min-h-14 max-w-6xl items-center justify-between px-5 lg:px-12">
            <a href="/" class="font-display text-xl font-semibold text-foreground no-underline">Beans &amp; Bills</a>
            <Button Href="/account/register" Variant="outline" Size="sm">Đăng nhập</Button>
        </div>
    </header>
    <main id="main-content" tabindex="-1" class="mx-auto max-w-6xl px-5 py-8 lg:px-12 lg:py-12">
        @Body
    </main>
</div>

```

## Untracked file: src/Pos.Commercial.Web/Components/Pages/Error.razor
```
@page "/error"
@attribute [AllowAnonymous]

<PageTitle>Không thể hoàn tất · Beans &amp; Bills</PageTitle>
<div class="mx-auto max-w-lg py-12">
    <Alert Variant="destructive">
        <AlertTitle><h1 class="font-display text-2xl font-semibold">Không thể hoàn tất yêu cầu</h1></AlertTitle>
        <AlertDescription>Vui lòng thử lại sau. Không lặp lại thao tác nếu bạn chưa rõ kết quả.</AlertDescription>
    </Alert>
</div>

```

## Untracked file: src/Pos.Commercial.Web/Components/Pages/Home.razor
```
@page "/"
@attribute [AllowAnonymous]

<PageTitle>Beans &amp; Bills Commercial</PageTitle>
<section class="grid min-h-[65vh] content-center gap-6 py-10 lg:max-w-3xl">
    <Badge Variant="outline" Class="w-fit">Nền tảng thương mại · Controlled pilot</Badge>
    <h1 class="font-display text-4xl font-semibold leading-tight tracking-tight sm:text-5xl">Đánh giá, triển khai và vận hành POS với bằng chứng rõ ràng.</h1>
    <p class="max-w-2xl text-base leading-7 text-muted-foreground">Tạo tài khoản đã xác minh để lưu hành trình thương mại và tiếp tục đúng bước bạn đang thực hiện.</p>
    <div class="flex flex-wrap gap-3">
        <Button Href="/account/register">Tạo tài khoản</Button>
        <Button Href="/fit" Variant="outline">Kiểm tra độ phù hợp</Button>
    </div>
</section>

```

## Untracked file: src/Pos.Commercial.Web/Components/Pages/JourneyPlaceholder.razor
```
@page "/fit"
@page "/fit/resume"
@page "/offers"
@page "/trial"
@page "/activation"
@page "/support"
@attribute [Authorize]

<PageTitle>Tiếp tục hành trình · Beans &amp; Bills</PageTitle>
<div class="grid gap-4">
    <h1 class="font-display text-4xl font-semibold tracking-tight">Tiếp tục hành trình</h1>
    <Alert><AlertDescription>Danh tính đã được xác minh và bước an toàn trước đó đã được khôi phục.</AlertDescription></Alert>
</div>

```

## Untracked file: src/Pos.Commercial.Web/Components/Pages/Portal.razor
```
@page "/portal"
@attribute [Authorize]

<PageTitle>Hồ sơ thương mại · Beans &amp; Bills</PageTitle>
<div class="grid gap-5">
    <Badge Variant="outline" Class="w-fit">Email đã xác minh</Badge>
    <h1 class="font-display text-4xl font-semibold tracking-tight">Hành trình thương mại của bạn</h1>
    <Alert>
        <AlertTitle>Tài khoản đã sẵn sàng</AlertTitle>
        <AlertDescription>Bạn đã đăng ký an toàn. Tổ chức và vai trò sẽ được thiết lập ở bước tiếp theo.</AlertDescription>
    </Alert>
</div>

```

## Untracked file: src/Pos.Commercial.Web/Components/Pages/Register.razor
```
@page "/account/register"
@attribute [AllowAnonymous]

<PageTitle>Tạo tài khoản · Beans &amp; Bills</PageTitle>
<div class="mx-auto flex min-h-[65vh] max-w-md items-center">
    <Card Size="sm" Class="w-full shadow-none">
        <CardHeader Class="border-b border-border">
            <Badge Variant="outline" Class="mb-2 w-fit">Tài khoản khách hàng</Badge>
            <h1 class="font-display text-3xl font-semibold tracking-tight">Tạo tài khoản</h1>
            <CardDescription>Bạn sẽ đăng ký và xác minh email tại nhà cung cấp danh tính an toàn. Beans &amp; Bills không nhận hoặc lưu mật khẩu của bạn.</CardDescription>
        </CardHeader>
        <CardContent Class="pt-4">
            <form method="post" action="/account/register">
                <AntiforgeryToken />
                <input type="hidden" name="returnUrl" value="@NormalizedReturnUrl" />
                <div class="grid gap-4">
                    <Alert>
                        <AlertTitle>Giữ nguyên bước đang làm</AlertTitle>
                        <AlertDescription>Sau khi xác minh email, bạn sẽ quay lại hành trình phù hợp đã chọn.</AlertDescription>
                    </Alert>
                    <Button Type="submit" Class="w-full">Tiếp tục đăng ký an toàn</Button>
                    <p class="text-xs leading-5 text-muted-foreground">Bằng cách tiếp tục, bạn chuyển sang nhà cung cấp danh tính được cấu hình. Không có dữ liệu thanh toán nào được gửi.</p>
                </div>
            </form>
        </CardContent>
    </Card>
</div>

@code {
    [SupplyParameterFromQuery(Name = "returnUrl")] private string? ReturnUrl { get; set; }
    private string NormalizedReturnUrl => string.IsNullOrWhiteSpace(ReturnUrl) ? "/portal" : ReturnUrl;
}

```

## Untracked file: src/Pos.Commercial.Web/Components/Pages/RegistrationFailed.razor
```
@page "/account/registration-failed"
@attribute [AllowAnonymous]

<PageTitle>Chưa thể tạo tài khoản · Beans &amp; Bills</PageTitle>
<div class="mx-auto max-w-lg py-12">
    <Card Size="sm" Class="shadow-none">
        <CardHeader Class="border-b border-border">
            <h1 class="font-display text-3xl font-semibold tracking-tight">Chưa thể hoàn tất đăng ký</h1>
            <CardDescription>@Guidance</CardDescription>
        </CardHeader>
        <CardContent Class="grid gap-4 pt-4">
            <Alert Variant="destructive">
                <AlertTitle>Không có phiên đăng nhập nào được tạo</AlertTitle>
                <AlertDescription>Bạn có thể thử lại an toàn. Không gửi lại mã hoặc thông tin bí mật cho bộ phận hỗ trợ.</AlertDescription>
            </Alert>
            <p class="text-sm text-muted-foreground">Mã tra cứu: <code class="rounded bg-muted px-1.5 py-1">@SafeCorrelationId</code></p>
            <Button Href="/account/register" Variant="outline">Thử đăng ký lại</Button>
        </CardContent>
    </Card>
</div>

@code {
    [SupplyParameterFromQuery(Name = "reason")] private string? Reason { get; set; }
    [SupplyParameterFromQuery(Name = "cid")] private string? CorrelationId { get; set; }
    private string Guidance => Reason == "verification"
        ? "Hãy hoàn tất xác minh email tại nhà cung cấp danh tính rồi thử lại."
        : "Nhà cung cấp danh tính không xác nhận được yêu cầu. Vui lòng thử lại sau.";
    private string SafeCorrelationId => CorrelationId is { Length: > 0 and <= 64 } && CorrelationId.All(char.IsLetterOrDigit)
        ? CorrelationId : "không-có";
}

```

## Untracked file: src/Pos.Commercial.Web/Components/Pages/RegistrationRequired.razor
```
<Card Size="sm" Class="mx-auto mt-12 max-w-lg shadow-none">
    <CardHeader Class="border-b border-border">
        <h1 class="font-display text-3xl font-semibold tracking-tight">Cần đăng nhập</h1>
        <CardDescription>Tạo tài khoản đã xác minh để tiếp tục vào khu vực thương mại.</CardDescription>
    </CardHeader>
    <CardContent Class="pt-4">
        <Button Href="/account/register?returnUrl=%2Fportal">Tiếp tục an toàn</Button>
    </CardContent>
</Card>

```

## Untracked file: src/Pos.Commercial.Web/Components/Routes.razor
```
<Router AppAssembly="typeof(Program).Assembly">
    <Found Context="routeData">
        <AuthorizeRouteView RouteData="routeData" DefaultLayout="typeof(CommercialLayout)">
            <NotAuthorized>
                <RegistrationRequired />
            </NotAuthorized>
        </AuthorizeRouteView>
        <FocusOnNavigate RouteData="routeData" Selector="h1" />
    </Found>
</Router>

```

## Untracked file: src/Pos.Commercial.Web/Components/_Imports.razor
```
@using System.Security.Claims
@using Microsoft.AspNetCore.Authorization
@using Microsoft.AspNetCore.Components.Authorization
@using Microsoft.AspNetCore.Components.Forms
@using Microsoft.AspNetCore.Components.Routing
@using Microsoft.AspNetCore.Components.Web
@using Unpoly.Blazor.Shadcn
@using Unpoly.Blazor.Shadcn.Components
@using Pos.Commercial.Web.Components.Layout
@using Pos.Commercial.Web.Components.Pages

```

## Untracked file: src/Pos.Commercial.Web/Pos.Commercial.Web.csproj
```
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.AspNetCore.Authentication.OpenIdConnect" />
    <ProjectReference Include="..\Pos.Commercial\Pos.Commercial.csproj" />
    <ProjectReference Include="..\Pos.Commercial.Infrastructure\Pos.Commercial.Infrastructure.csproj" />
    <ProjectReference Include="..\Pos.Commercial.Contracts\Pos.Commercial.Contracts.csproj" />
    <ProjectReference Include="..\..\vendor\Unpoly.Blazor.Shadcn\src\Unpoly.Blazor.Shadcn\Unpoly.Blazor.Shadcn.csproj" />
  </ItemGroup>
  <ItemGroup>
    <Content Include="..\Pos.App\wwwroot\brand.css" Link="wwwroot\brand.css" CopyToOutputDirectory="PreserveNewest" />
    <Content Include="..\Pos.App\wwwroot\compact.css" Link="wwwroot\compact.css" CopyToOutputDirectory="PreserveNewest" />
    <Content Include="..\Pos.App\wwwroot\fonts.css" Link="wwwroot\fonts.css" CopyToOutputDirectory="PreserveNewest" />
    <Content Include="..\Pos.App\wwwroot\fonts\**\*" Link="wwwroot\fonts\%(RecursiveDir)%(Filename)%(Extension)" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
  <Target Name="BuildTailwind" BeforeTargets="BeforeBuild">
    <Exec Command="npm exec --prefix &quot;$(MSBuildProjectDirectory)\..\..&quot; --offline -- tailwindcss -i Styles/app.tailwind.css -o wwwroot/app.css --minify" WorkingDirectory="$(MSBuildProjectDirectory)" />
  </Target>
</Project>

```

## Untracked file: src/Pos.Commercial.Web/Program.cs
```
using System.Security.Claims;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Pos.Commercial.Contracts;
using Pos.Commercial.Infrastructure;
using Pos.Commercial.Infrastructure.IdentityAccess;
using Pos.Commercial.Infrastructure.Persistence;
using Pos.Commercial.Modules.IdentityAccess;
using Pos.Commercial.Modules.Platform;
using Pos.Commercial.Web.Components;

const string CookieScheme = "commercial-session";
const string OidcScheme = "commercial-oidc";

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Commercial")
    ?? builder.Configuration["Commercial:Database"]
    ?? Environment.GetEnvironmentVariable("POS_COMMERCIAL_DATABASE")
    ?? throw new InvalidOperationException("Commercial PostgreSQL configuration is required.");
var oidc = builder.Configuration.GetSection("Commercial:Oidc").Get<OidcSettings>() ?? new();
oidc.Validate(builder.Environment);

builder.Services.AddCommercialInfrastructure(connectionString);
builder.Services.AddRazorComponents();
builder.Services.AddAntiforgery();
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();

var dataProtection = builder.Services.AddDataProtection().SetApplicationName("BeansAndBills.Commercial");
builder.Services.AddOptions<KeyManagementOptions>()
    .Configure<PostgresXmlRepository>((options, repository) => options.XmlRepository = repository);
if (!string.IsNullOrWhiteSpace(oidc.DataProtectionCertificatePath))
{
    var certificate = X509CertificateLoader.LoadPkcs12FromFile(
        oidc.DataProtectionCertificatePath,
        oidc.DataProtectionCertificatePassword,
        X509KeyStorageFlags.EphemeralKeySet);
    dataProtection.ProtectKeysWithCertificate(certificate);
}
else if (!builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing"))
{
    throw new InvalidOperationException("A Data Protection certificate is required outside Development/Testing.");
}

builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = CookieScheme;
    options.DefaultChallengeScheme = OidcScheme;
}).AddCookie(CookieScheme, options =>
{
    options.Cookie.Name = "__Host-bb-commercial";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.Path = "/";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = false;
}).AddOpenIdConnect(OidcScheme, options =>
{
    options.Authority = oidc.Authority;
    options.ClientId = oidc.ClientId;
    options.ClientSecret = oidc.ClientSecret;
    options.CallbackPath = "/signin-oidc";
    options.ResponseType = OpenIdConnectResponseType.Code;
    options.UsePkce = true;
    options.RequireHttpsMetadata = !builder.Environment.IsEnvironment("Testing");
    options.SaveTokens = true;
    options.MapInboundClaims = false;
    options.Scope.Clear();
    options.Scope.Add("openid");
    options.Scope.Add("profile");
    options.Scope.Add("email");
    options.Events = new OpenIdConnectEvents
    {
        OnRedirectToIdentityProvider = context =>
        {
            if (context.Properties.Items.TryGetValue("registration", out var registration) && registration == "true")
                context.ProtocolMessage.SetParameter("screen_hint", "signup");
            return Task.CompletedTask;
        },
        OnTokenValidated = async context =>
        {
            var principal = context.Principal;
            var verified = principal?.FindFirst("email_verified")?.Value;
            var command = new RegisterVerifiedIdentityCommand(
                context.SecurityToken.Issuer,
                principal?.FindFirst("sub")?.Value ?? string.Empty,
                principal?.FindFirst("email")?.Value ?? string.Empty,
                string.Equals(verified, "true", StringComparison.OrdinalIgnoreCase),
                new(context.HttpContext.TraceIdentifier));
            try
            {
                var handler = context.HttpContext.RequestServices.GetRequiredService<RegisterVerifiedIdentityHandler>();
                var result = await handler.HandleAsync(command, context.HttpContext.RequestAborted);
                var identity = (ClaimsIdentity?)principal?.Identity;
                identity?.AddClaim(new("bb_account_id", result.AccountId.ToString()));
            }
            catch (EmailVerificationRequiredException exception) { context.Fail(exception); }
            catch (InvalidExternalIdentityException exception) { context.Fail(exception); }
        },
        OnRemoteFailure = context =>
        {
            var category = IdentityFailureClassifier.Classify(context.Failure);
            var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Commercial.IdentityAccess");
            logger.LogWarning("OIDC registration failed: {FailureCategory}; correlation {CorrelationId}", category, context.HttpContext.TraceIdentifier);
            var reason = category == IdentityFailureCategory.VerificationRequired ? "verification" : "invalid";
            context.Response.Redirect($"/account/registration-failed?reason={reason}&cid={Uri.EscapeDataString(context.HttpContext.TraceIdentifier)}");
            context.HandleResponse();
            return Task.CompletedTask;
        }
    };
});
builder.Services.AddOptions<CookieAuthenticationOptions>(CookieScheme)
    .Configure<PostgresTicketStore>((options, store) => options.SessionStore = store);

var app = builder.Build();
if (!app.Environment.IsDevelopment()) { app.UseExceptionHandler("/error"); app.UseHsts(); }
app.Use(async (context, next) =>
{
    context.TraceIdentifier = CorrelationId.New().Value;
    context.Response.Headers["X-Correlation-ID"] = context.TraceIdentifier;
    await next();
});
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapGet("/health/live", () => Results.Ok(new { status = "healthy" })).AllowAnonymous();
app.MapGet("/health/ready", async (IDbContextFactory<CommercialDbContext> factory, CancellationToken ct) =>
{
    await using var db = await factory.CreateDbContextAsync(ct);
    return await db.Database.CanConnectAsync(ct)
        ? Results.Ok(new { status = "ready" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
}).AllowAnonymous();
app.MapPost("/account/register", async (HttpContext context, IAntiforgery antiforgery) =>
{
    await antiforgery.ValidateRequestAsync(context);
    var form = await context.Request.ReadFormAsync(context.RequestAborted);
    if (!SafeReturnIntent.TryNormalize(form["returnUrl"], out var destination))
        return Results.Problem(statusCode: 400, title: "Yêu cầu không hợp lệ.", detail: "Liên kết tiếp tục không được chấp nhận.",
            extensions: new Dictionary<string, object?> { ["code"] = CommercialProblemCodes.RegistrationInvalid, ["correlationId"] = context.TraceIdentifier });
    var properties = new AuthenticationProperties { RedirectUri = destination };
    properties.Items["registration"] = "true";
    return Results.Challenge(properties, [OidcScheme]);
}).WithOrder(-1).AllowAnonymous();
app.MapRazorComponents<App>();
app.Run();

public sealed class OidcSettings
{
    public string Authority { get; init; } = "";
    public string ClientId { get; init; } = "";
    public string ClientSecret { get; init; } = "";
    public string? DataProtectionCertificatePath { get; init; }
    public string? DataProtectionCertificatePassword { get; init; }

    public void Validate(IHostEnvironment environment)
    {
        if (!Uri.TryCreate(Authority, UriKind.Absolute, out var authority) ||
            (!environment.IsEnvironment("Testing") && authority.Scheme != Uri.UriSchemeHttps) ||
            string.IsNullOrWhiteSpace(ClientId) || string.IsNullOrWhiteSpace(ClientSecret))
            throw new InvalidOperationException("Valid Commercial OIDC configuration is required.");
    }
}

public partial class Program;

```

## Untracked file: src/Pos.Commercial.Web/Properties/launchSettings.json
```
{
  "profiles": {
    "Pos.Commercial.Web": {
      "commandName": "Project",
      "launchBrowser": true,
      "environmentVariables": {
        "ASPNETCORE_ENVIRONMENT": "Development"
      },
      "applicationUrl": "https://localhost:62445;http://localhost:62446"
    }
  }
}
```

## Untracked file: src/Pos.Commercial.Web/Styles/app.tailwind.css
```
@import "../../Pos.App/Styles/app.tailwind.css";
@source "../Components/**/*.razor";

@layer base {
  body { background: var(--background); color: var(--foreground); }
  :focus-visible { outline: 2px solid var(--ring); outline-offset: 2px; }
}

@media (prefers-reduced-motion: reduce) {
  *, *::before, *::after { animation-duration: 0.01ms !important; transition-duration: 0.01ms !important; scroll-behavior: auto !important; }
}

```

## Untracked file: src/Pos.Commercial.Web/packages.lock.json
```
{
  "version": 2,
  "dependencies": {
    "net10.0": {
      "Microsoft.AspNetCore.App.Internal.Assets": {
        "type": "Direct",
        "requested": "[10.0.11, )",
        "resolved": "10.0.11",
        "contentHash": "tYYYBZsuF2DSz1I3hcfB8qC4nNekIKufkYZOJ2R28fNK3PkS7fJao/mIX5H84NH94UACZQ4dhvt8GDlkrJFwLg=="
      },
      "Microsoft.AspNetCore.Authentication.OpenIdConnect": {
        "type": "Direct",
        "requested": "[10.0.12, )",
        "resolved": "10.0.12",
        "contentHash": "UfkKr9EP+LBgnFfxwkfnZzta7XkalCroZWoxg2yW9dt8iPXO7bJYpcmyFIeM+FLcAlOKZeduP93XhuCcfWaYIQ==",
        "dependencies": {
          "Microsoft.IdentityModel.Protocols.OpenIdConnect": "8.19.2"
        }
      },
      "Microsoft.Bcl.Cryptography": {
        "type": "Transitive",
        "resolved": "10.0.2",
        "contentHash": "LG9Yll3B5aNpxv0+D47g6LiOiKBIlodhcHdQwcYzo8VeexFLGqx5ymetmA2aBRyo9cCcWsQWrFsdbsr8LvmWDw=="
      },
      "Microsoft.EntityFrameworkCore.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "kDrux7T6C3V/YYYe2LXr7x6AEsVyq5Y2YoTE9er1SwbDtap3z1g8RgxNh5eKQVyB4T+DKvBBJ4Ezd/VZzJQJZg=="
      },
      "Microsoft.EntityFrameworkCore.Analyzers": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "Kd4o2oO1A6dfKxjz5LS16QyLtpCFTUiFWwmBABETAXRsSImBdRdWeKjSgbbRhAMiV3a3/nWr95ZtzClT4uaADQ=="
      },
      "Microsoft.IdentityModel.Abstractions": {
        "type": "Transitive",
        "resolved": "8.19.2",
        "contentHash": "HJbo/lnSfNHUfphPRT910poQc4T2/9+8svFLvzuaYHGAOJ2Tu+oEDqpX0BVP3BJ4OuUM1kylEKyaiX2fCAK3Cw=="
      },
      "Microsoft.IdentityModel.Logging": {
        "type": "Transitive",
        "resolved": "8.19.2",
        "contentHash": "r5YLDIxGOnkVJHrqXv/iD1FM1CgGrQOdriXuvuWvTPmKbnGANhEysq9XKmN6IHjf2a+9bAGEpnoRBsAQlvJU5w==",
        "dependencies": {
          "Microsoft.IdentityModel.Abstractions": "8.19.2"
        }
      },
      "Microsoft.IdentityModel.Protocols": {
        "type": "Transitive",
        "resolved": "8.19.2",
        "contentHash": "sGxSsSrZXNmca6D+jHH2rVRyo2nNRd/g4H9CFbPmLLq0xgoH1U0orLWE5minfijw7+zq49tBs7txenbfAErRoQ==",
        "dependencies": {
          "Microsoft.IdentityModel.Tokens": "8.19.2"
        }
      },
      "Microsoft.IdentityModel.Protocols.OpenIdConnect": {
        "type": "Transitive",
        "resolved": "8.19.2",
        "contentHash": "1XOcyY36cVymzE3qKdzKaUEZ4Pzt7ZpSa14JZoPPK1NLFUkQDs85TCqpV6XDo0YjFXj6nVK00AfOHppjghjhtw==",
        "dependencies": {
          "Microsoft.IdentityModel.Protocols": "8.19.2",
          "System.IdentityModel.Tokens.Jwt": "8.19.2"
        }
      },
      "Microsoft.IdentityModel.Tokens": {
        "type": "Transitive",
        "resolved": "8.19.2",
        "contentHash": "GtPC1S02uH1gOO4fQ+zRysIicKmEXaYFP8PIkdJYXqMyruYhopre4ozVHp0XiDSA0+GJvOZH9prxCPvgBMg4Ww==",
        "dependencies": {
          "Microsoft.Bcl.Cryptography": "10.0.2",
          "Microsoft.IdentityModel.Logging": "8.19.2"
        }
      },
      "Npgsql": {
        "type": "Transitive",
        "resolved": "10.0.3",
        "contentHash": "7nb5YzXuvWWJxB0J8DiyL3we+X4FOctZrt0fIBnucOIaIevFEEwGQVZKtiu9olXdlNAK1eNgqSral6r/jlhI4w=="
      },
      "Planetarium.LruCacheNet": {
        "type": "Transitive",
        "resolved": "1.2.0",
        "contentHash": "WE2eblbDjsOoJhOBA+Jiwk/c+xrbFTRu+KaUOhhRWklCyScWSGCFS3gNmuc7zjjdJPSjotGAoKjAJIkHsXPXxQ=="
      },
      "System.IdentityModel.Tokens.Jwt": {
        "type": "Transitive",
        "resolved": "8.19.2",
        "contentHash": "gqhDC/icByKEutygpr+OFgAmjwTVowyzFjWB8K0q1ww8uFj5a1BQNL+QvijUl9uhq4p8OdDwcAIrjVC+eC9FVA==",
        "dependencies": {
          "Microsoft.IdentityModel.JsonWebTokens": "8.19.2",
          "Microsoft.IdentityModel.Tokens": "8.19.2"
        }
      },
      "TailwindMerge.NET": {
        "type": "Transitive",
        "resolved": "1.4.0",
        "contentHash": "GA2Dz+vekwhcvbR3vpBavu7xFcd66GSoOutkArNKHt5gstbnJNaJMKZ59DA49RJPr6jEkupURNTg0MpGuc0uPA==",
        "dependencies": {
          "Planetarium.LruCacheNet": "1.2.0"
        }
      },
      "pos.commercial": {
        "type": "Project",
        "dependencies": {
          "Pos.Commercial.Contracts": "[1.0.0, )"
        }
      },
      "pos.commercial.contracts": {
        "type": "Project"
      },
      "pos.commercial.infrastructure": {
        "type": "Project",
        "dependencies": {
          "Microsoft.EntityFrameworkCore": "[10.0.12, )",
          "Npgsql.EntityFrameworkCore.PostgreSQL": "[10.0.3, )",
          "Pos.Commercial": "[1.0.0, )",
          "Pos.Commercial.Contracts": "[1.0.0, )"
        }
      },
      "unpoly.blazor.shadcn": {
        "type": "Project",
        "dependencies": {
          "TailwindMerge.NET": "[1.4.0, )"
        }
      },
      "Microsoft.EntityFrameworkCore": {
        "type": "CentralTransitive",
        "requested": "[10.0.12, )",
        "resolved": "10.0.12",
        "contentHash": "e7OrVN8U5yr4kuwdTHWBHGVQIVsGfMkAr0Ej1/BnrS989Q0XBVANpIzNZ2bc1GvMZ0/XwMt5InTnmKskxGy99Q==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore.Abstractions": "10.0.12",
          "Microsoft.EntityFrameworkCore.Analyzers": "10.0.12"
        }
      },
      "Microsoft.EntityFrameworkCore.Relational": {
        "type": "CentralTransitive",
        "requested": "[10.0.12, )",
        "resolved": "10.0.12",
        "contentHash": "OiHmr8XzX96dbgMsYGe8qoqg4KxibdZG2r0QUVJBGktFInOp8IrABe8jvcbo5hrqeWfbwpK7fCEBiEPbY/ik4A==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore": "10.0.12"
        }
      },
      "Microsoft.IdentityModel.JsonWebTokens": {
        "type": "CentralTransitive",
        "requested": "[8.19.2, )",
        "resolved": "8.19.2",
        "contentHash": "ui3fuBT4fs8kdKfBthI4NzLYIBIneEVS8UrL1JVBzAn80UiKmngBBi0BEByE7n/9c+EElcfFlCMFFTqpkBSLNA==",
        "dependencies": {
          "Microsoft.IdentityModel.Tokens": "8.19.2"
        }
      },
      "Npgsql.EntityFrameworkCore.PostgreSQL": {
        "type": "CentralTransitive",
        "requested": "[10.0.3, )",
        "resolved": "10.0.3",
        "contentHash": "IPGrrZnRkuW7OlHDhUESZz4G5DLkW7Nej/O3Cx+0iTsgyU5XJxBgpsvTHLloo3WWuAKKbDHXBvWPVkX1deRh1Q==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore": "[10.0.4, 11.0.0)",
          "Microsoft.EntityFrameworkCore.Relational": "[10.0.4, 11.0.0)",
          "Npgsql": "10.0.3"
        }
      }
    }
  }
}
```

## Untracked file: src/Pos.Commercial.Web/wwwroot/app.css
```
/*! tailwindcss v4.3.3 | MIT License | https://tailwindcss.com */
@layer properties{@supports (((-webkit-hyphens:none)) and (not (margin-trim:inline))) or ((-moz-orient:inline) and (not (color:rgb(from red r g b)))){:root,:host{--shimmer-angle:20deg}*,:before,:after,::backdrop{--tw-border-spacing-x:0;--tw-border-spacing-y:0;--tw-translate-x:0;--tw-translate-y:0;--tw-translate-z:0;--tw-rotate-x:initial;--tw-rotate-y:initial;--tw-rotate-z:initial;--tw-skew-x:initial;--tw-skew-y:initial;--tw-scroll-snap-strictness:proximity;--tw-space-y-reverse:0;--tw-space-x-reverse:0;--tw-divide-y-reverse:0;--tw-border-style:solid;--tw-leading:initial;--tw-font-weight:initial;--tw-tracking:initial;--tw-ordinal:initial;--tw-slashed-zero:initial;--tw-numeric-figure:initial;--tw-numeric-spacing:initial;--tw-numeric-fraction:initial;--tw-shadow:0 0 #0000;--tw-shadow-color:initial;--tw-shadow-alpha:100%;--tw-inset-shadow:0 0 #0000;--tw-inset-shadow-color:initial;--tw-inset-shadow-alpha:100%;--tw-ring-color:initial;--tw-ring-shadow:0 0 #0000;--tw-inset-ring-color:initial;--tw-inset-ring-shadow:0 0 #0000;--tw-ring-inset:initial;--tw-ring-offset-width:0px;--tw-ring-offset-color:#fff;--tw-ring-offset-shadow:0 0 #0000;--tw-outline-style:solid;--tw-blur:initial;--tw-brightness:initial;--tw-contrast:initial;--tw-grayscale:initial;--tw-hue-rotate:initial;--tw-invert:initial;--tw-opacity:initial;--tw-saturate:initial;--tw-sepia:initial;--tw-drop-shadow:initial;--tw-drop-shadow-color:initial;--tw-drop-shadow-alpha:100%;--tw-drop-shadow-size:initial;--tw-backdrop-blur:initial;--tw-backdrop-brightness:initial;--tw-backdrop-contrast:initial;--tw-backdrop-grayscale:initial;--tw-backdrop-hue-rotate:initial;--tw-backdrop-invert:initial;--tw-backdrop-opacity:initial;--tw-backdrop-saturate:initial;--tw-backdrop-sepia:initial;--tw-duration:initial;--tw-ease:initial;--tw-scale-x:1;--tw-scale-y:1;--tw-scale-z:1;--tw-content:"";--scroll-fade-b:0px;--scroll-fade-s:0px;--scroll-fade-e:0px}}}@layer theme{:root,:host{--font-sans:"Manrope", system-ui, sans-serif;--font-mono:ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, "Liberation Mono", "Courier New", monospace;--color-black:#000;--color-white:#fff;--spacing:.25rem;--container-xs:20rem;--container-sm:24rem;--container-md:28rem;--container-lg:32rem;--container-xl:36rem;--container-2xl:42rem;--container-3xl:48rem;--container-4xl:56rem;--container-5xl:64rem;--container-6xl:72rem;--container-7xl:80rem;--text-xs:.75rem;--text-xs--line-height:calc(1 / .75);--text-sm:.875rem;--text-sm--line-height:calc(1.25 / .875);--text-base:1rem;--text-base--line-height:calc(1.5 / 1);--text-lg:1.125rem;--text-lg--line-height:calc(1.75 / 1.125);--text-xl:1.25rem;--text-xl--line-height:calc(1.75 / 1.25);--text-2xl:1.5rem;--text-2xl--line-height:calc(2 / 1.5);--text-3xl:1.875rem;--text-3xl--line-height:calc(2.25 / 1.875);--text-4xl:2.25rem;--text-4xl--line-height:calc(2.5 / 2.25);--text-5xl:3rem;--text-5xl--line-height:1;--font-weight-normal:400;--font-weight-medium:500;--font-weight-semibold:600;--font-weight-bold:700;--tracking-tight:-.025em;--tracking-wide:.025em;--tracking-wider:.05em;--tracking-widest:.1em;--leading-tight:1.25;--leading-snug:1.375;--leading-normal:1.5;--leading-relaxed:1.625;--radius-xs:.125rem;--radius-lg:var(--radius);--radius-2xl:1rem;--ease-in-out:cubic-bezier(.4, 0, .2, 1);--animate-spin:spin 1s linear infinite;--animate-pulse:pulse 2s cubic-bezier(.4, 0, .6, 1) infinite;--blur-2xl:40px;--blur-3xl:64px;--aspect-video:16 / 9;--default-transition-timing-function:cubic-bezier(.4, 0, .2, 1);--default-font-family:"Manrope", system-ui, sans-serif;--default-mono-font-family:var(--font-mono);--color-foreground:var(--foreground);--color-card:var(--card);--color-primary:var(--primary);--color-muted:var(--muted);--color-accent:var(--accent);--color-accent-foreground:var(--accent-foreground);--color-ring:var(--ring);--height-control:var(--control-h);--shadow-e1:var(--shadow-e1);--shadow-e2:var(--shadow-e2);--shadow-e3:var(--shadow-e3);--color-warning-light:var(--warning-light);--color-warning-text:var(--warning-text)}}@layer base{*,:after,:before,::backdrop{box-sizing:border-box;border:0 solid;margin:0;padding:0}::file-selector-button{box-sizing:border-box;border:0 solid;margin:0;padding:0}html,:host{-webkit-text-size-adjust:100%;tab-size:4;line-height:1.5;font-family:var(--default-font-family,-apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, "Helvetica Neue", "Noto Sans", Arial, sans-serif, "Apple Color Emoji", "Segoe UI Emoji", "Segoe UI Symbol", "Noto Color Emoji");font-feature-settings:var(--default-font-feature-settings,normal);font-variation-settings:var(--default-font-variation-settings,normal);-webkit-tap-highlight-color:transparent}hr{height:0;color:inherit;border-top-width:1px}abbr:where([title]){-webkit-text-decoration:underline dotted;text-decoration:underline dotted}h1,h2,h3,h4,h5,h6{font-size:inherit;font-weight:inherit}a{color:inherit;-webkit-text-decoration:inherit;-webkit-text-decoration:inherit;-webkit-text-decoration:inherit;text-decoration:inherit}b,strong{font-weight:bolder}code,kbd,samp,pre{font-family:var(--default-mono-font-family,ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, "Liberation Mono", "Courier New", monospace);font-feature-settings:var(--default-mono-font-feature-settings,normal);font-variation-settings:var(--default-mono-font-variation-settings,normal);font-size:1em}small{font-size:80%}sub,sup{vertical-align:baseline;font-size:75%;line-height:0;position:relative}sub{bottom:-.25em}sup{top:-.5em}table{text-indent:0;border-color:inherit;border-collapse:collapse}:-moz-focusring:where(:not(iframe)){outline:auto}progress{vertical-align:baseline}summary{display:list-item}ol,ul,menu{list-style:none}img,svg,video,canvas,audio,iframe,embed,object{vertical-align:middle;display:block}img,video{max-width:100%;height:auto}button,input,select,optgroup,textarea{font:inherit;font-feature-settings:inherit;font-variation-settings:inherit;letter-spacing:inherit;color:inherit;opacity:1;background-color:#0000;border-radius:0}::file-selector-button{font:inherit;font-feature-settings:inherit;font-variation-settings:inherit;letter-spacing:inherit;color:inherit;opacity:1;background-color:#0000;border-radius:0}:where(select:is([multiple],[size])) optgroup{font-weight:bolder}:where(select:is([multiple],[size])) optgroup option{padding-inline-start:20px}::file-selector-button{margin-inline-end:4px}::placeholder{opacity:1}@supports (not ((-webkit-appearance:-apple-pay-button))) or (contain-intrinsic-size:1px){::placeholder{color:currentColor}@supports (color:color-mix(in lab, red, red)){::placeholder{color:color-mix(in oklab, currentcolor 50%, transparent)}}}textarea{resize:vertical}::-webkit-search-decoration{-webkit-appearance:none}::-webkit-date-and-time-value{min-height:1lh;text-align:inherit}::-webkit-datetime-edit{display:inline-flex}::-webkit-datetime-edit-fields-wrapper{padding:0}::-webkit-datetime-edit{padding-block:0}::-webkit-datetime-edit-year-field{padding-block:0}::-webkit-datetime-edit-month-field{padding-block:0}::-webkit-datetime-edit-day-field{padding-block:0}::-webkit-datetime-edit-hour-field{padding-block:0}::-webkit-datetime-edit-minute-field{padding-block:0}::-webkit-datetime-edit-second-field{padding-block:0}::-webkit-datetime-edit-millisecond-field{padding-block:0}::-webkit-datetime-edit-meridiem-field{padding-block:0}::-webkit-calendar-picker-indicator{line-height:1}:-moz-ui-invalid{box-shadow:none}button,input:where([type=button],[type=reset],[type=submit]){appearance:button}::file-selector-button{appearance:button}::-webkit-inner-spin-button{height:auto}::-webkit-outer-spin-button{height:auto}[hidden]:where(:not([hidden=until-found])){display:none!important}*,:after,:before,::backdrop{border-color:var(--border);outline-color:var(--ring)}::file-selector-button{border-color:var(--border);outline-color:var(--ring)}@supports (color:color-mix(in lab, red, red)){::file-selector-button{outline-color:color-mix(in oklab, var(--ring) 50%, transparent)}*,:after,:before,::backdrop{outline-color:color-mix(in oklab, var(--ring) 50%, transparent)}}body{background:var(--background);color:var(--foreground)}:focus-visible{outline:2px solid var(--ring);outline-offset:2px}}@layer components{[data-slot=dialog][open],[data-slot=alert-dialog][open]{justify-items:center;inline-size:100%;display:grid}[data-slot=dialog],[data-slot=alert-dialog],[data-slot=command-dialog]{max-width:none;max-height:none;color:inherit;background:0 0;border:0;margin:auto;padding:0;overflow:visible}[data-slot=command-dialog]{inline-size:min(32rem,100vw - 2rem);margin-block-start:12vh}[data-slot=command-dialog]>[data-slot=command]{border:1px solid var(--border);border-radius:var(--radius);box-shadow:var(--elevation-4)}[data-slot=dialog]::backdrop,[data-slot=alert-dialog]::backdrop,[data-slot=command-dialog]::backdrop,[data-slot=sheet]::backdrop{background:#00000080;animation:.15s ease-out sh-fade-in}[data-slot=dialog][open]>*,[data-slot=alert-dialog][open]>*,[data-slot=command-dialog][open]>*{animation:.2s cubic-bezier(.16,1,.3,1) sh-dialog-in}[data-slot=dialog]>[data-slot=dialog-content],[data-slot=alert-dialog]>[data-slot=alert-dialog-content]{grid-template-rows:auto minmax(0,1fr) auto;max-block-size:calc(100dvh - 4rem);position:relative;overflow:hidden}[data-slot=dialog-content]:has(>[data-slot=dialog-close])>[data-slot=dialog-header],[data-slot=alert-dialog-content]:has(>[data-slot=dialog-close])>[data-slot=alert-dialog-header]{padding-inline-end:1.5rem}[data-slot=select-content],[data-slot=command-list],[data-slot=combobox-list],[data-slot=dropdown-menu-content],[data-slot=context-menu-content],[data-slot=menubar-content],[data-slot$=sub-content],[data-slot=popover-content],[data-slot=navigation-menu-content],[data-slot=table-container],[data-slot=message-scroller-viewport],[data-slot=code-block-pre],[data-slot=sidebar-content],[data-slot=dialog-content] *,[data-slot=alert-dialog-content] *,[data-slot=drawer-content] *,[data-slot=sheet-content] *{scrollbar-width:none}[data-slot=select-content]::-webkit-scrollbar{display:none}[data-slot=command-list]::-webkit-scrollbar{display:none}[data-slot=combobox-list]::-webkit-scrollbar{display:none}[data-slot=dropdown-menu-content]::-webkit-scrollbar{display:none}[data-slot=context-menu-content]::-webkit-scrollbar{display:none}[data-slot=menubar-content]::-webkit-scrollbar{display:none}[data-slot$=sub-content]::-webkit-scrollbar{display:none}[data-slot=popover-content]::-webkit-scrollbar{display:none}[data-slot=navigation-menu-content]::-webkit-scrollbar{display:none}[data-slot=table-container]::-webkit-scrollbar{display:none}[data-slot=message-scroller-viewport]::-webkit-scrollbar{display:none}[data-slot=code-block-pre]::-webkit-scrollbar{display:none}[data-slot=sidebar-content]::-webkit-scrollbar{display:none}[data-slot=dialog-content] ::-webkit-scrollbar{display:none}[data-slot=alert-dialog-content] ::-webkit-scrollbar{display:none}[data-slot=drawer-content] ::-webkit-scrollbar{display:none}[data-slot=sheet-content] ::-webkit-scrollbar{display:none}[popover][data-slot]{max-inline-size:calc(100vw - 1rem)}[popover][data-slot]:where(:not([class*=w-])){inline-size:fit-content}[data-slot=scroll-area-viewport]{scrollbar-width:thin}[data-slot=scroll-area-viewport]::-webkit-scrollbar{display:initial}[data-slot=dialog]>[data-slot=dialog-content]:not(:has(>[data-slot=dialog-header])),[data-slot=dialog]>[data-slot=dialog-content]:not(:has(>[data-slot=dialog-footer])){grid-template-rows:none}[data-slot=sheet]{max-width:none;max-height:none;color:inherit;background:0 0;border:0;margin:0;padding:0;overflow:visible}[data-slot=sheet][data-side=right]{margin-left:auto}[data-slot=sheet][data-side=left]{margin-right:auto}[data-slot=sheet][data-side=top]{margin-bottom:auto}[data-slot=sheet][data-side=bottom]{margin-top:auto}[data-slot=sheet][data-side=right][open]>*{animation:.32s cubic-bezier(.32,.72,0,1) sh-slide-from-right}[data-slot=sheet][data-side=left][open]>*{animation:.32s cubic-bezier(.32,.72,0,1) sh-slide-from-left}[data-slot=sheet][data-side=top][open]>*{animation:.32s cubic-bezier(.32,.72,0,1) sh-slide-from-top}[data-slot=sheet][data-side=bottom][open]>*{animation:.32s cubic-bezier(.32,.72,0,1) sh-slide-from-bottom}[data-slot=message-scroller-viewport]{overflow-anchor:auto;overscroll-behavior-y:contain;overflow-y:auto}[data-slot=drawer]{block-size:100%;inline-size:100%;max-width:none;max-height:none;color:inherit;background:0 0;border:0;margin:0;padding:0;overflow:visible}[data-slot=drawer]::backdrop{background:#00000080;animation:.15s ease-out sh-fade-in}[data-slot=drawer][data-modal=false]{pointer-events:none}[data-slot=drawer][data-modal=false]>[data-slot=drawer-content]{pointer-events:auto}[data-slot=drawer]>[data-slot=drawer-content]{border-radius:var(--radius-lg,.75rem);box-shadow:var(--elevation-4)}[data-slot=drawer][data-direction=bottom]>[data-slot=drawer-content]{max-block-size:82vh;inset:auto .5rem .5rem}[data-slot=drawer][data-direction=top]>[data-slot=drawer-content]{max-block-size:82vh;inset:.5rem .5rem auto}[data-slot=drawer][data-direction=right]>[data-slot=drawer-content]{inline-size:min(24rem,100vw - 1rem);inset:.5rem .5rem .5rem auto}[data-slot=drawer][data-direction=left]>[data-slot=drawer-content]{inline-size:min(24rem,100vw - 1rem);inset:.5rem auto .5rem .5rem}[data-slot=drawer][data-direction=bottom][open]>*{animation:.32s cubic-bezier(.32,.72,0,1) sh-slide-from-bottom}[data-slot=drawer][data-direction=top][open]>*{animation:.32s cubic-bezier(.32,.72,0,1) sh-slide-from-top}[data-slot=drawer][data-direction=right][open]>*{animation:.32s cubic-bezier(.32,.72,0,1) sh-slide-from-right}[data-slot=drawer][data-direction=left][open]>*{animation:.32s cubic-bezier(.32,.72,0,1) sh-slide-from-left}[data-slot=drawer-content]{touch-action:none;-webkit-user-select:none;user-select:none}[data-slot=drawer-content] :is(input,textarea,[contenteditable]){-webkit-user-select:text;user-select:text}[data-slot=accordion-trigger]::-webkit-details-marker{display:none}[data-slot=collapsible-trigger]::-webkit-details-marker{display:none}[data-slot=accordion-trigger]::marker{content:""}[data-slot=collapsible-trigger]::marker{content:""}[data-slot=collapsible-trigger]{cursor:pointer;list-style:none}[data-slot=scroll-area-viewport]{scrollbar-width:thin;scrollbar-color:var(--border) transparent}[data-slot=accordion-item][open] [data-chevron]{rotate:180deg}[data-slot=accordion-item][open] [data-slot=accordion-content]{animation:.2s ease-out sh-accordion-down}[popover]{background:0 0;border-width:0;margin:0;padding:0;position:fixed;overflow:visible}[popover]:is(:popover-open,.\:popover-open){animation:.12s ease-out sh-dialog-in}[data-slot=tooltip-content]{opacity:0;transition:opacity .12s ease-out}[data-slot=tooltip-content][data-state=delayed-open],[data-slot=tooltip-content]:is(:popover-open,.\:popover-open){opacity:1;animation:sh-tip-in .15s var(--ease-ui,cubic-bezier(.16, 1, .3, 1))}[data-slot=tooltip-content][data-placed-side=top]{--sh-tip-from:0 .5rem}[data-slot=tooltip-content][data-placed-side=bottom]{--sh-tip-from:0 -.5rem}[data-slot=tooltip-content][data-placed-side=left]{--sh-tip-from:.5rem 0}[data-slot=tooltip-content][data-placed-side=right]{--sh-tip-from:-.5rem 0}@keyframes sh-tip-in{0%{opacity:0;scale:.95;translate:var(--sh-tip-from,0 0)}to{opacity:1;translate:0;scale:1}}[data-slot=hover-card-content]:is(:popover-open,.\:popover-open){animation:sh-tip-in .15s var(--ease-ui,cubic-bezier(.16, 1, .3, 1))}[data-slot=hover-card-content][data-placed-side=top]{--sh-tip-from:0 .5rem}[data-slot=hover-card-content][data-placed-side=bottom]{--sh-tip-from:0 -.5rem}[data-slot=hover-card-content][data-placed-side=left]{--sh-tip-from:.5rem 0}[data-slot=hover-card-content][data-placed-side=right]{--sh-tip-from:-.5rem 0}[data-slot=tooltip-content]:after{content:"";background:var(--foreground);border-radius:2px;block-size:.625rem;inline-size:.625rem;position:absolute;rotate:45deg}[data-slot=tooltip-content][data-placed-side=top]:after{bottom:0;left:50%;translate:-50% calc(50% - 2px)}[data-slot=tooltip-content][data-placed-side=bottom]:after{top:0;left:50%;translate:-50% calc(2px - 50%)}[data-slot=tooltip-content][data-placed-side=left]:after{top:50%;right:0;translate:calc(50% - 2px) -50%}[data-slot=tooltip-content][data-placed-side=right]:after{top:50%;left:0;translate:calc(2px - 50%) -50%}[data-slot=button].up-active{pointer-events:none}[data-slot=button].up-active:after{content:"";vertical-align:-2px;border:2px solid;border-right-color:#0000;border-radius:9999px;flex-shrink:0;block-size:.875rem;inline-size:.875rem;margin-left:.5rem;animation:.6s linear infinite sh-spin;display:inline-block}@media (prefers-reduced-motion:reduce){[data-slot=button].up-active:after{opacity:.5;border-right-color:currentColor;animation:none}[data-slot=dialog][open]>*,[data-slot=alert-dialog][open]>*,[data-slot=sheet][open]>*,[data-slot=accordion-item][open] [data-slot=accordion-content]{animation:none}}:where([data-slot=card]){--card-spacing:calc(var(--spacing) * 6)}:where([data-slot=card][data-size=sm]){--card-spacing:calc(var(--spacing) * 4)}[data-slot=card],[data-slot=alert],[data-slot=dropdown-menu-content],[data-slot=dropdown-menu-sub-content],[data-slot=select-content],[data-slot=dialog-content],[data-slot=alert-dialog-content],[data-slot=code-block]{border-color:var(--surface-border)}[data-slot=checkbox],[data-slot=radio-group-item],[data-slot=switch]{appearance:none;vertical-align:middle;cursor:pointer;place-items:center;display:grid}[data-slot=checkbox]:disabled,[data-slot=radio-group-item]:disabled,[data-slot=switch]:disabled{cursor:not-allowed}[data-slot=checkbox]:after{content:"";block-size:100%;inline-size:100%;-webkit-mask:var(--sh-check) center / .75rem .75rem no-repeat;-webkit-mask:var(--sh-check) center / .75rem .75rem no-repeat;-webkit-mask:var(--sh-check) center / .75rem .75rem no-repeat;mask:var(--sh-check) center / .75rem .75rem no-repeat;background:currentColor;transition:scale .1s;scale:0}[data-slot=checkbox]:checked:after{scale:1}[data-slot=checkbox]:indeterminate:after{-webkit-mask:var(--sh-minus) center / .75rem .75rem no-repeat;-webkit-mask:var(--sh-minus) center / .75rem .75rem no-repeat;-webkit-mask:var(--sh-minus) center / .75rem .75rem no-repeat;mask:var(--sh-minus) center / .75rem .75rem no-repeat;scale:1}[data-slot=radio-group-item]:after{content:"";background:currentColor;border-radius:9999px;block-size:.5rem;inline-size:.5rem;transition:scale .1s;scale:0}[data-slot=radio-group-item]:checked:after{scale:1}[data-slot=switch]{place-items:center start}[data-slot=switch]:after{content:"";background:var(--background);border-radius:9999px;block-size:1rem;inline-size:1rem;margin-inline:1px;transition:translate .16s cubic-bezier(.32,.72,0,1);box-shadow:0 1px 2px #00000040}[data-slot=switch]:checked:after{translate:calc(1rem - 4px)}[data-slot=switch]:checked:where([dir=rtl] *):after{translate:calc(4px - 1rem)}[data-slot=switch][data-size=sm]:after{block-size:.75rem;inline-size:.75rem}[data-slot=switch][data-size=sm]:checked:after{translate:calc(.75rem - 4px)}[data-slot=switch][data-size=sm]:checked:where([dir=rtl] *):after{translate:calc(4px - .75rem)}[data-slot=code-block-copy][data-copied] svg{display:none}[data-slot=code-block-copy][data-copied]:before{content:"";block-size:1rem;inline-size:1rem;-webkit-mask:var(--sh-check) center / contain no-repeat;-webkit-mask:var(--sh-check) center / contain no-repeat;-webkit-mask:var(--sh-check) center / contain no-repeat;mask:var(--sh-check) center / contain no-repeat;background:currentColor}[data-slot=command-input]::-webkit-search-cancel-button{margin-inline-start:.25rem}button[data-slot=dropdown-menu-item],button[data-slot=dropdown-menu-checkbox-item],button[data-slot=dropdown-menu-radio-item],button[data-slot=dropdown-menu-sub-trigger],button[data-slot=context-menu-item],button[data-slot=context-menu-checkbox-item],button[data-slot=context-menu-radio-item],button[data-slot=context-menu-sub-trigger],button[data-slot=menubar-item],button[data-slot=menubar-checkbox-item],button[data-slot=menubar-radio-item],button[data-slot=menubar-sub-trigger],button[data-slot=command-item],button[data-slot=combobox-item],button[data-slot=sidebar-menu-button],button[data-slot=sidebar-menu-sub-button]{width:100%}@media (max-width:767.98px){[data-slot=sidebar]{width:100%;display:block!important}[data-slot=sidebar-gap]{display:none!important}[data-slot=sidebar-container]{position:relative;width:100%!important;height:auto!important;display:flex!important}}input[type=range][data-slot=slider]{appearance:none;cursor:pointer;background:0 0;block-size:1rem;inline-size:100%}input[type=range][data-slot=slider][data-orientation=vertical]{block-size:auto;inline-size:auto}input[type=range][data-slot=slider]:disabled{cursor:not-allowed}input[type=range][data-slot=slider]::-webkit-slider-runnable-track{background:linear-gradient(to right, var(--primary) 0 var(--slider-fill,0%), var(--muted) var(--slider-fill,0%) 100%);border-radius:9999px;height:.375rem}input[type=range][data-slot=slider]::-moz-range-track{background:linear-gradient(to right, var(--primary) 0 var(--slider-fill,0%), var(--muted) var(--slider-fill,0%) 100%);border-radius:9999px;height:.375rem}input[type=range][data-slot=slider]::-webkit-slider-thumb{appearance:none;border:1px solid var(--primary);width:1rem;height:1rem;box-shadow:var(--elevation-1,0 1px 2px 0 #0000000d);transition:box-shadow var(--duration-ui,.15s) var(--ease-ui,ease);background:#fff;border-radius:9999px;margin-top:-.3125rem}input[type=range][data-slot=slider-input]::-webkit-slider-thumb{appearance:none;border:1px solid var(--primary);width:1rem;height:1rem;box-shadow:var(--elevation-1,0 1px 2px 0 #0000000d);transition:box-shadow var(--duration-ui,.15s) var(--ease-ui,ease);background:#fff;border-radius:9999px;margin-top:-.3125rem}input[type=range][data-slot=slider]::-moz-range-thumb{border:1px solid var(--primary);width:1rem;height:1rem;box-shadow:var(--elevation-1,0 1px 2px 0 #0000000d);background:#fff;border-radius:9999px}input[type=range][data-slot=slider-input]::-moz-range-thumb{border:1px solid var(--primary);width:1rem;height:1rem;box-shadow:var(--elevation-1,0 1px 2px 0 #0000000d);background:#fff;border-radius:9999px}input[type=range][data-slot=slider]:hover::-webkit-slider-thumb{box-shadow:0 0 0 4px var(--ring)}input[type=range][data-slot=slider-input]:hover::-webkit-slider-thumb{box-shadow:0 0 0 4px var(--ring)}input[type=range][data-slot=slider]:focus-visible::-webkit-slider-thumb{box-shadow:0 0 0 4px var(--ring)}input[type=range][data-slot=slider-input]:focus-visible::-webkit-slider-thumb{box-shadow:0 0 0 4px var(--ring)}input[type=range][data-slot=slider]:hover::-moz-range-thumb{box-shadow:0 0 0 4px var(--ring)}input[type=range][data-slot=slider]:focus-visible::-moz-range-thumb{box-shadow:0 0 0 4px var(--ring)}input[type=range][data-slot=slider-input]:focus-visible::-moz-range-thumb{box-shadow:0 0 0 4px var(--ring)}input[type=range][data-slot=slider]:focus-visible{outline:none}input[type=range][data-slot=slider][data-orientation=vertical]{writing-mode:vertical-lr;direction:rtl}input[type=range][data-slot=slider]:where([dir=rtl] *)::-webkit-slider-runnable-track{background:linear-gradient(to left, var(--primary) 0 var(--slider-fill,0%), var(--muted) var(--slider-fill,0%) 100%)}input[type=range][data-slot=slider]:where([dir=rtl] *)::-moz-range-track{background:linear-gradient(to left, var(--primary) 0 var(--slider-fill,0%), var(--muted) var(--slider-fill,0%) 100%)}input[type=range][data-slot=slider][data-orientation=vertical]::-webkit-slider-runnable-track{background:linear-gradient(to top, var(--primary) 0 var(--slider-fill,0%), var(--muted) var(--slider-fill,0%) 100%);width:.375rem;height:100%}input[type=range][data-slot=slider][data-orientation=vertical]::-moz-range-track{background:linear-gradient(to top, var(--primary) 0 var(--slider-fill,0%), var(--muted) var(--slider-fill,0%) 100%);width:.375rem;height:100%}input[type=range][data-slot=slider][data-orientation=vertical]::-webkit-slider-thumb{margin-top:0;margin-left:-.3125rem}[data-slot=slider][data-range]:before,[data-slot=slider][data-range]:after{content:"";border-radius:9999px;block-size:.375rem;position:absolute;inset-block-start:50%;translate:0 -50%}[data-slot=slider][data-range]:before{background:var(--muted);inset-inline:0}[data-slot=slider][data-range]:after{inline-size:calc(var(--slider-to,0%) - var(--slider-from,0%));background:var(--primary);inset-inline-start:var(--slider-from,0%)}input[type=range][data-slot=slider-input]{appearance:none;z-index:1;cursor:pointer;pointer-events:none;background:0 0;block-size:100%;inline-size:100%;margin:0;position:absolute;inset:0}input[type=range][data-slot=slider-input]:disabled{cursor:not-allowed}input[type=range][data-slot=slider-input]:focus-visible{outline:none}input[type=range][data-slot=slider-input]::-webkit-slider-runnable-track{background:0 0;height:.375rem}input[type=range][data-slot=slider-input]::-moz-range-track{background:0 0;height:.375rem}input[type=range][data-slot=slider-input]::-webkit-slider-thumb{pointer-events:auto}input[type=range][data-slot=slider-input]::-moz-range-thumb{pointer-events:auto}[data-date-label][data-empty]{color:var(--muted-foreground)}[data-slot=input-group] :is(input[type=time],input[type=date],input[type=datetime-local],input[type=month],input[type=week])::-webkit-calendar-picker-indicator{display:none}[data-slot=input-group] :is(input[type=time],input[type=date],input[type=datetime-local],input[type=month],input[type=week]){appearance:none}[data-slot=carousel-content]{scroll-snap-type:x mandatory;scrollbar-width:none;overscroll-behavior-x:contain;overflow-x:auto}[data-slot=carousel-content]::-webkit-scrollbar{display:none}[data-slot=carousel-item]{scroll-snap-align:start}[data-orientation=vertical]>[data-slot=carousel-content]{scroll-snap-type:y mandatory;max-height:100%;overflow:hidden auto}[data-slot=resizable-panel-group][data-orientation=vertical]{flex-direction:column}[data-slot=resizable-panel]{overflow:hidden}[data-slot=resizable-handle]{cursor:col-resize;touch-action:none}[data-slot=resizable-handle][aria-orientation=horizontal]{cursor:row-resize}[data-slot=resizable-handle]:hover,[data-slot=resizable-handle][data-dragging]{background-color:var(--ring)}select[data-slot=select]{appearance:none;background-image:var(--sh-chevron-down);background-position:right .7rem center;background-repeat:no-repeat;background-size:1rem 1rem}[data-slot=select-chevron]{-webkit-mask:var(--sh-chevron-down) center / 1rem 1rem no-repeat;-webkit-mask:var(--sh-chevron-down) center / 1rem 1rem no-repeat;-webkit-mask:var(--sh-chevron-down) center / 1rem 1rem no-repeat;mask:var(--sh-chevron-down) center / 1rem 1rem no-repeat;background:currentColor}[data-slot=select-item][data-selected=true]:after{content:"";block-size:.875rem;inline-size:.875rem;-webkit-mask:var(--sh-check) center / contain no-repeat;-webkit-mask:var(--sh-check) center / contain no-repeat;-webkit-mask:var(--sh-check) center / contain no-repeat;mask:var(--sh-check) center / contain no-repeat;background:currentColor;position:absolute;right:.5rem}input[type=search]::-webkit-search-cancel-button{appearance:none;cursor:pointer;opacity:.5;background:var(--sh-clear-icon) center / contain no-repeat;width:14px;height:14px}input[type=search]::-webkit-search-cancel-button:hover{opacity:.9}select option{background-color:var(--popover);color:var(--popover-foreground)}input[type=number][data-slot=input],[data-slot=date-picker]{font-family:var(--font-numeric)}input[type=number][data-slot=input]{appearance:textfield}input[type=number][data-slot=input]::-webkit-outer-spin-button{-webkit-appearance:none;margin:0}input[type=number][data-slot=input]::-webkit-inner-spin-button{-webkit-appearance:none;margin:0}.pos-combobox-search{border-bottom-style:var(--tw-border-style);border-bottom-width:1px;border-color:var(--border);padding:calc(var(--spacing) * 2)}.pos-date-calendar>[data-slot=calendar-nav]{display:none}}@layer utilities{.\@container\/card-header{container:card-header/inline-size}.\@container\/field-group{container:field-group/inline-size}.pointer-events-none{pointer-events:none}.collapse{visibility:collapse}.invisible{visibility:hidden}.visible{visibility:visible}.sr-only{clip-path:inset(50%);white-space:nowrap;border-width:0;width:1px;height:1px;margin:-1px;padding:0;position:absolute;overflow:hidden}.absolute{position:absolute}.fixed{position:fixed}.relative{position:relative}.static{position:static}.inset-0{inset:0}.inset-x-0{inset-inline:0}.inset-y-0{inset-block:0}.-start-12{inset-inline-start:calc(var(--spacing) * -12)}.inset-s-1\/2{inset-inline-start:50%}.start-0{inset-inline-start:calc(var(--spacing) * 0)}.start-2\.5{inset-inline-start:calc(var(--spacing) * 2.5)}.start-3{inset-inline-start:calc(var(--spacing) * 3)}.-end-12{inset-inline-end:calc(var(--spacing) * -12)}.end-1{inset-inline-end:calc(var(--spacing) * 1)}.end-2{inset-inline-end:calc(var(--spacing) * 2)}.end-3{inset-inline-end:calc(var(--spacing) * 3)}.end-4{inset-inline-end:calc(var(--spacing) * 4)}.-top-2{top:calc(var(--spacing) * -2)}.-top-12{top:calc(var(--spacing) * -12)}.-top-16{top:calc(var(--spacing) * -16)}.top-0{top:0}.top-1\.5{top:calc(var(--spacing) * 1.5)}.top-1\/2{top:50%}.top-2{top:calc(var(--spacing) * 2)}.top-3{top:calc(var(--spacing) * 3)}.top-3\.5{top:calc(var(--spacing) * 3.5)}.top-4{top:calc(var(--spacing) * 4)}.top-7{top:calc(var(--spacing) * 7)}.top-\[1px\]{top:1px}.top-\[14\%\]{top:14%}.-right-16{right:calc(var(--spacing) * -16)}.right-0{right:0}.right-0\.5{right:calc(var(--spacing) * .5)}.right-2{right:calc(var(--spacing) * 2)}.right-3\.5{right:calc(var(--spacing) * 3.5)}.right-4{right:calc(var(--spacing) * 4)}.right-\[8\%\]{right:8%}.-bottom-12{bottom:calc(var(--spacing) * -12)}.-bottom-20{bottom:calc(var(--spacing) * -20)}.bottom-0{bottom:0}.bottom-\[8\%\]{bottom:8%}.-left-16{left:calc(var(--spacing) * -16)}.left-1\/2{left:50%}.left-2{left:calc(var(--spacing) * 2)}.left-3{left:calc(var(--spacing) * 3)}.left-3\.5{left:calc(var(--spacing) * 3.5)}.left-7{left:calc(var(--spacing) * 7)}.left-\[8\%\]{left:8%}.left-\[13px\]{left:13px}.z-10{z-index:10}.z-20{z-index:20}.z-50{z-index:50}.order-first{order:-9999}.order-last{order:9999}.col-span-4{grid-column:span 4/span 4}.col-span-6{grid-column:span 6/span 6}.col-span-8{grid-column:span 8/span 8}.col-span-12{grid-column:span 12/span 12}.col-start-2{grid-column-start:2}.row-span-2{grid-row:span 2/span 2}.row-start-1{grid-row-start:1}.container{width:100%}@media (min-width:40rem){.container{max-width:40rem}}@media (min-width:48rem){.container{max-width:48rem}}@media (min-width:64rem){.container{max-width:64rem}}@media (min-width:80rem){.container{max-width:80rem}}@media (min-width:96rem){.container{max-width:96rem}}.m-0\!{margin:0!important}.m-auto{margin:auto}.-mx-1{margin-inline:calc(var(--spacing) * -1)}.mx-2{margin-inline:calc(var(--spacing) * 2)}.mx-3\.5{margin-inline:calc(var(--spacing) * 3.5)}.mx-5{margin-inline:calc(var(--spacing) * 5)}.mx-auto{margin-inline:auto}.-my-2{margin-block:calc(var(--spacing) * -2)}.my-0{margin-block:0}.my-1{margin-block:var(--spacing)}.my-2{margin-block:calc(var(--spacing) * 2)}.-ms-1{margin-inline-start:calc(var(--spacing) * -1)}.-ms-4{margin-inline-start:calc(var(--spacing) * -4)}.ms-1{margin-inline-start:var(--spacing)}.ms-2{margin-inline-start:calc(var(--spacing) * 2)}.ms-auto{margin-inline-start:auto}.-mt-4{margin-top:calc(var(--spacing) * -4)}.mt-0\.5{margin-top:calc(var(--spacing) * .5)}.mt-1{margin-top:var(--spacing)}.mt-1\.5{margin-top:calc(var(--spacing) * 1.5)}.mt-2{margin-top:calc(var(--spacing) * 2)}.mt-3{margin-top:calc(var(--spacing) * 3)}.mt-4{margin-top:calc(var(--spacing) * 4)}.mt-5{margin-top:calc(var(--spacing) * 5)}.mt-6{margin-top:calc(var(--spacing) * 6)}.mt-7{margin-top:calc(var(--spacing) * 7)}.mt-12{margin-top:calc(var(--spacing) * 12)}.mt-auto{margin-top:auto}.mr-1{margin-right:var(--spacing)}.mb-0\.5{margin-bottom:calc(var(--spacing) * .5)}.mb-1{margin-bottom:var(--spacing)}.mb-2{margin-bottom:calc(var(--spacing) * 2)}.mb-3{margin-bottom:calc(var(--spacing) * 3)}.mb-4{margin-bottom:calc(var(--spacing) * 4)}.mb-6{margin-bottom:calc(var(--spacing) * 6)}.ml-auto{margin-left:auto}.line-clamp-1{-webkit-line-clamp:1;-webkit-box-orient:vertical;display:-webkit-box;overflow:hidden}.line-clamp-2{-webkit-line-clamp:2;-webkit-box-orient:vertical;display:-webkit-box;overflow:hidden}.block{display:block}.flex{display:flex}.grid{display:grid}.hidden{display:none}.inline{display:inline}.inline-block{display:inline-block}.inline-flex{display:inline-flex}.table{display:table}.table-caption{display:table-caption}.table-cell{display:table-cell}.table-row{display:table-row}.field-sizing-content{field-sizing:content}.aspect-square{aspect-ratio:1}.aspect-video{aspect-ratio:var(--aspect-video)}.size-\(--cell-size\){width:var(--cell-size);height:var(--cell-size)}.size-1\.5{width:calc(var(--spacing) * 1.5);height:calc(var(--spacing) * 1.5)}.size-2{width:calc(var(--spacing) * 2);height:calc(var(--spacing) * 2)}.size-2\.5{width:calc(var(--spacing) * 2.5);height:calc(var(--spacing) * 2.5)}.size-3{width:calc(var(--spacing) * 3);height:calc(var(--spacing) * 3)}.size-3\.5{width:calc(var(--spacing) * 3.5);height:calc(var(--spacing) * 3.5)}.size-4{width:calc(var(--spacing) * 4);height:calc(var(--spacing) * 4)}.size-5{width:calc(var(--spacing) * 5);height:calc(var(--spacing) * 5)}.size-6{width:calc(var(--spacing) * 6);height:calc(var(--spacing) * 6)}.size-7{width:calc(var(--spacing) * 7);height:calc(var(--spacing) * 7)}.size-8{width:calc(var(--spacing) * 8);height:calc(var(--spacing) * 8)}.size-9{width:calc(var(--spacing) * 9);height:calc(var(--spacing) * 9)}.size-10{width:calc(var(--spacing) * 10);height:calc(var(--spacing) * 10)}.size-11{width:calc(var(--spacing) * 11);height:calc(var(--spacing) * 11)}.size-12{width:calc(var(--spacing) * 12);height:calc(var(--spacing) * 12)}.size-14{width:calc(var(--spacing) * 14);height:calc(var(--spacing) * 14)}.size-16{width:calc(var(--spacing) * 16);height:calc(var(--spacing) * 16)}.size-48{width:calc(var(--spacing) * 48);height:calc(var(--spacing) * 48)}.size-56{width:calc(var(--spacing) * 56);height:calc(var(--spacing) * 56)}.size-64{width:calc(var(--spacing) * 64);height:calc(var(--spacing) * 64)}.size-72{width:calc(var(--spacing) * 72);height:calc(var(--spacing) * 72)}.size-80{width:calc(var(--spacing) * 80);height:calc(var(--spacing) * 80)}.size-full{width:100%;height:100%}.h-2{height:calc(var(--spacing) * 2)}.h-2\.5{height:calc(var(--spacing) * 2.5)}.h-3{height:calc(var(--spacing) * 3)}.h-4{height:calc(var(--spacing) * 4)}.h-5{height:calc(var(--spacing) * 5)}.h-6{height:calc(var(--spacing) * 6)}.h-7{height:calc(var(--spacing) * 7)}.h-8{height:calc(var(--spacing) * 8)}.h-10{height:calc(var(--spacing) * 10)}.h-12{height:calc(var(--spacing) * 12)}.h-20{height:calc(var(--spacing) * 20)}.h-24{height:calc(var(--spacing) * 24)}.h-28{height:calc(var(--spacing) * 28)}.h-32{height:calc(var(--spacing) * 32)}.h-36{height:calc(var(--spacing) * 36)}.h-40{height:calc(var(--spacing) * 40)}.h-72{height:calc(var(--spacing) * 72)}.h-\[1\.625rem\]{height:1.625rem}.h-\[calc\(--spacing\(5\.5\)\)\]{height:calc(calc(var(--spacing) * 5.5))}.h-\[calc\(100\%-1px\)\]{height:calc(100% - 1px)}.h-\[calc\(100\%-8px\)\]{height:calc(100% - 8px)}.h-auto{height:auto}.h-control{height:var(--control-h)}.h-fit{height:fit-content}.h-full{height:100%}.h-max{height:max-content}.h-px{height:1px}.h-svh{height:100svh}.max-h-\(--available-height\){max-height:var(--available-height)}.max-h-\(--radix-context-menu-content-available-height\){max-height:var(--radix-context-menu-content-available-height)}.max-h-36{max-height:calc(var(--spacing) * 36)}.max-h-40{max-height:calc(var(--spacing) * 40)}.max-h-48{max-height:calc(var(--spacing) * 48)}.max-h-60{max-height:calc(var(--spacing) * 60)}.max-h-64{max-height:calc(var(--spacing) * 64)}.max-h-96{max-height:calc(var(--spacing) * 96)}.max-h-\[22rem\]{max-height:22rem}.max-h-\[60vh\]{max-height:60vh}.max-h-\[68vh\]{max-height:68vh}.max-h-\[70vh\]{max-height:70vh}.max-h-\[85vh\]{max-height:85vh}.max-h-\[90vh\]{max-height:90vh}.max-h-\[92vh\]{max-height:92vh}.max-h-\[300px\]{max-height:300px}.max-h-\[calc\(100vh-2rem\)\]{max-height:calc(100vh - 2rem)}.max-h-\[min\(calc\(--spacing\(96\)---spacing\(9\)\)\,calc\(var\(--available-height\)---spacing\(9\)\)\)\]{max-height:min(calc(calc(var(--spacing) * 96) - calc(var(--spacing) * 9)), calc(var(--available-height) - calc(var(--spacing) * 9)))}.min-h-0{min-height:0}.min-h-4{min-height:calc(var(--spacing) * 4)}.min-h-9{min-height:calc(var(--spacing) * 9)}.min-h-10{min-height:calc(var(--spacing) * 10)}.min-h-14{min-height:calc(var(--spacing) * 14)}.min-h-16{min-height:calc(var(--spacing) * 16)}.min-h-40{min-height:calc(var(--spacing) * 40)}.min-h-\[28rem\]{min-height:28rem}.min-h-\[38rem\]{min-height:38rem}.min-h-\[65vh\]{min-height:65vh}.min-h-\[520px\]{min-height:520px}.min-h-\[540px\]{min-height:540px}.min-h-full{min-height:100%}.min-h-screen{min-height:100vh}.min-h-svh{min-height:100svh}.w-\(--anchor-width\){width:var(--anchor-width)}.w-\(--sidebar-width\){width:var(--sidebar-width)}.w-0{width:0}.w-1{width:var(--spacing)}.w-2{width:calc(var(--spacing) * 2)}.w-2\.5{width:calc(var(--spacing) * 2.5)}.w-3{width:calc(var(--spacing) * 3)}.w-3\/4{width:75%}.w-4{width:calc(var(--spacing) * 4)}.w-5{width:calc(var(--spacing) * 5)}.w-7{width:calc(var(--spacing) * 7)}.w-9{width:calc(var(--spacing) * 9)}.w-10{width:calc(var(--spacing) * 10)}.w-12{width:calc(var(--spacing) * 12)}.w-16{width:calc(var(--spacing) * 16)}.w-20{width:calc(var(--spacing) * 20)}.w-24{width:calc(var(--spacing) * 24)}.w-28{width:calc(var(--spacing) * 28)}.w-36{width:calc(var(--spacing) * 36)}.w-48{width:calc(var(--spacing) * 48)}.w-52{width:calc(var(--spacing) * 52)}.w-64{width:calc(var(--spacing) * 64)}.w-72{width:calc(var(--spacing) * 72)}.w-80{width:calc(var(--spacing) * 80)}.w-\[100px\]{width:100px}.w-\[calc\(100\%-1\.75rem\)\]{width:calc(100% - 1.75rem)}.w-\[min\(28rem\,calc\(100vw-2rem\)\)\]{width:min(28rem,100vw - 2rem)}.w-\[min\(94vw\,640px\)\]{width:min(94vw,640px)}.w-\[min\(94vw\,720px\)\]{width:min(94vw,720px)}.w-\[min\(94vw\,760px\)\]{width:min(94vw,760px)}.w-auto{width:auto}.w-fit{width:fit-content}.w-full{width:100%}.w-max{width:max-content}.w-px{width:1px}.max-w-\(--available-width\){max-width:var(--available-width)}.max-w-\(--skeleton-width\){max-width:var(--skeleton-width)}.max-w-2xl{max-width:var(--container-2xl)}.max-w-3xl{max-width:var(--container-3xl)}.max-w-4xl{max-width:var(--container-4xl)}.max-w-6xl{max-width:var(--container-6xl)}.max-w-7xl{max-width:var(--container-7xl)}.max-w-40{max-width:calc(var(--spacing) * 40)}.max-w-48{max-width:calc(var(--spacing) * 48)}.max-w-64{max-width:calc(var(--spacing) * 64)}.max-w-72{max-width:calc(var(--spacing) * 72)}.max-w-\[80\%\]{max-width:80%}.max-w-\[170px\]{max-width:170px}.max-w-\[calc\(100\%-2rem\)\]{max-width:calc(100% - 2rem)}.max-w-full{max-width:100%}.max-w-lg{max-width:var(--container-lg)}.max-w-max{max-width:max-content}.max-w-md{max-width:var(--container-md)}.max-w-sm{max-width:var(--container-sm)}.max-w-xs{max-width:var(--container-xs)}.min-w-0{min-width:0}.min-w-5{min-width:calc(var(--spacing) * 5)}.min-w-7{min-width:calc(var(--spacing) * 7)}.min-w-8{min-width:calc(var(--spacing) * 8)}.min-w-9{min-width:calc(var(--spacing) * 9)}.min-w-10{min-width:calc(var(--spacing) * 10)}.min-w-16{min-width:calc(var(--spacing) * 16)}.min-w-20{min-width:calc(var(--spacing) * 20)}.min-w-24{min-width:calc(var(--spacing) * 24)}.min-w-40{min-width:calc(var(--spacing) * 40)}.min-w-52{min-width:calc(var(--spacing) * 52)}.min-w-\[8rem\]{min-width:8rem}.min-w-\[12rem\]{min-width:12rem}.min-w-\[720px\]{min-width:720px}.min-w-\[calc\(var\(--anchor-width\)\+--spacing\(7\)\)\]{min-width:calc(var(--anchor-width) + calc(var(--spacing) * 7))}.flex-1{flex:1}.flex-none{flex:none}.shrink{flex-shrink:1}.shrink-0{flex-shrink:0}.flex-grow,.grow{flex-grow:1}.grow-0{flex-grow:0}.basis-full{flex-basis:100%}.caption-bottom{caption-side:bottom}.border-separate{border-collapse:separate}.border-spacing-y-1{--tw-border-spacing-y:var(--spacing);border-spacing:var(--tw-border-spacing-x) var(--tw-border-spacing-y)}.origin-\(--radix-context-menu-content-transform-origin\){transform-origin:var(--radix-context-menu-content-transform-origin)}.origin-\(--radix-dropdown-menu-content-transform-origin\){transform-origin:var(--radix-dropdown-menu-content-transform-origin)}.origin-\(--radix-hover-card-content-transform-origin\){transform-origin:var(--radix-hover-card-content-transform-origin)}.origin-\(--radix-menubar-content-transform-origin\){transform-origin:var(--radix-menubar-content-transform-origin)}.origin-\(--radix-popover-content-transform-origin\){transform-origin:var(--radix-popover-content-transform-origin)}.origin-\(--transform-origin\){transform-origin:var(--transform-origin)}.-translate-x-1\/2{--tw-translate-x:calc(calc(1 / 2 * 100%) * -1);translate:var(--tw-translate-x) var(--tw-translate-y)}.-translate-x-px{--tw-translate-x:-1px;translate:var(--tw-translate-x) var(--tw-translate-y)}.translate-x-px{--tw-translate-x:1px;translate:var(--tw-translate-x) var(--tw-translate-y)}.-translate-y-1\/2{--tw-translate-y:calc(calc(1 / 2 * 100%) * -1);translate:var(--tw-translate-x) var(--tw-translate-y)}.-translate-y-3\/4{--tw-translate-y:calc(calc(3 / 4 * 100%) * -1);translate:var(--tw-translate-x) var(--tw-translate-y)}.translate-y-0\.5{--tw-translate-y:calc(var(--spacing) * .5);translate:var(--tw-translate-x) var(--tw-translate-y)}.translate-y-3\/4{--tw-translate-y:calc(3 / 4 * 100%);translate:var(--tw-translate-x) var(--tw-translate-y)}.rotate-90{rotate:90deg}.transform{transform:var(--tw-rotate-x,) var(--tw-rotate-y,) var(--tw-rotate-z,) var(--tw-skew-x,) var(--tw-skew-y,)}.scroll-fade-x{--_scroll-fade-size-s:var(--scroll-fade-size,min(12%, calc(var(--spacing) * 10)));--_scroll-fade-size-e:var(--scroll-fade-size,min(12%, calc(var(--spacing) * 10)));--scroll-fade-inline:linear-gradient(to right, transparent 0, #000 var(--scroll-fade-s,0px), #000 calc(100% - var(--scroll-fade-e,0px)), transparent 100%)}.scroll-fade-x:where([dir=rtl],[dir=rtl] *){--scroll-fade-inline:linear-gradient(to left, transparent 0, #000 var(--scroll-fade-s,0px), #000 calc(100% - var(--scroll-fade-e,0px)), transparent 100%)}.scroll-fade-x{-webkit-mask-image:var(--scroll-fade-mask,var(--scroll-fade-inline));-webkit-mask-image:var(--scroll-fade-mask,var(--scroll-fade-inline));-webkit-mask-image:var(--scroll-fade-mask,var(--scroll-fade-inline));mask-image:var(--scroll-fade-mask,var(--scroll-fade-inline));-webkit-mask-composite:source-in;-webkit-mask-composite:source-in;-webkit-mask-repeat:no-repeat;mask-repeat:no-repeat;-webkit-mask-composite:source-in;mask-composite:intersect}@supports (animation-timeline:scroll()){.scroll-fade-x{animation:1ms ease-in-out scroll-fade-reveal-s,1ms ease-in-out scroll-fade-reveal-e;animation-timeline:scroll(self inline),scroll(self inline);animation-range:0 var(--scroll-fade-reveal,calc(var(--spacing) * 24)), calc(100% - var(--scroll-fade-reveal,calc(var(--spacing) * 24))) 100%;animation-fill-mode:both}}@supports not (animation-timeline:scroll()){.scroll-fade-x{--scroll-fade-s:var(--_scroll-fade-size-s);--scroll-fade-e:var(--_scroll-fade-size-e)}}.scroll-fade-b{--_scroll-fade-size-b:var(--scroll-fade-size,min(12%, calc(var(--spacing) * 10)));--scroll-fade-mask:linear-gradient(to bottom, #000 0, #000 calc(100% - var(--scroll-fade-b,0px)), transparent 100%);-webkit-mask-image:var(--scroll-fade-mask);-webkit-mask-image:var(--scroll-fade-mask);-webkit-mask-image:var(--scroll-fade-mask);mask-image:var(--scroll-fade-mask);-webkit-mask-composite:source-in;-webkit-mask-composite:source-in;-webkit-mask-repeat:no-repeat;mask-repeat:no-repeat;-webkit-mask-composite:source-in;mask-composite:intersect}@supports (animation-timeline:scroll()){.scroll-fade-b{animation:1ms ease-in-out scroll-fade-reveal-b;animation-timeline:scroll(self y);animation-range:calc(100% - var(--scroll-fade-reveal,calc(var(--spacing) * 24))) 100%;animation-fill-mode:both}}@supports not (animation-timeline:scroll()){.scroll-fade-b{--scroll-fade-b:var(--_scroll-fade-size-b)}}.animate-pulse{animation:var(--animate-pulse)}.animate-spin{animation:var(--animate-spin)}.cursor-default{cursor:default}.cursor-pointer{cursor:pointer}.cursor-text{cursor:text}.touch-none{touch-action:none}.resize{resize:both}.resize-none{resize:none}.snap-x{scroll-snap-type:x var(--tw-scroll-snap-strictness)}.snap-mandatory{--tw-scroll-snap-strictness:mandatory}.scroll-px-1{scroll-padding-inline:var(--spacing)}.scroll-py-1{scroll-padding-block:var(--spacing)}.scrollbar-none{scrollbar-width:none}.scrollbar-thin{scrollbar-width:thin}.scrollbar-gutter-stable{scrollbar-gutter:stable}.list-disc{list-style-type:disc}.list-none{list-style-type:none}.appearance-none{appearance:none}.auto-rows-min{grid-auto-rows:min-content}.grid-cols-1{grid-template-columns:repeat(1,minmax(0,1fr))}.grid-cols-2{grid-template-columns:repeat(2,minmax(0,1fr))}.grid-cols-3{grid-template-columns:repeat(3,minmax(0,1fr))}.grid-cols-12{grid-template-columns:repeat(12,minmax(0,1fr))}.grid-cols-\[0_1fr\]{grid-template-columns:0 1fr}.grid-cols-\[auto_1fr_1fr_auto\]{grid-template-columns:auto 1fr 1fr auto}.grid-cols-\[auto_1fr_7rem\]{grid-template-columns:auto 1fr 7rem}.grid-rows-\[auto_1fr\]{grid-template-rows:auto 1fr}.grid-rows-\[auto_auto\]{grid-template-rows:auto auto}.flex-col{flex-direction:column}.flex-col-reverse{flex-direction:column-reverse}.flex-row{flex-direction:row}.flex-wrap{flex-wrap:wrap}.place-items-center{place-items:center}.content-center{align-content:center}.items-baseline{align-items:baseline}.items-center{align-items:center}.items-end{align-items:flex-end}.items-start{align-items:flex-start}.items-stretch{align-items:stretch}.justify-between{justify-content:space-between}.justify-center{justify-content:center}.justify-end{justify-content:flex-end}.justify-start{justify-content:flex-start}.justify-items-start{justify-items:start}.gap-\(--card-spacing\){gap:var(--card-spacing)}.gap-0{gap:0}.gap-0\.5{gap:calc(var(--spacing) * .5)}.gap-1{gap:var(--spacing)}.gap-1\.5{gap:calc(var(--spacing) * 1.5)}.gap-2{gap:calc(var(--spacing) * 2)}.gap-2\.5{gap:calc(var(--spacing) * 2.5)}.gap-3{gap:calc(var(--spacing) * 3)}.gap-4{gap:calc(var(--spacing) * 4)}.gap-5{gap:calc(var(--spacing) * 5)}.gap-6{gap:calc(var(--spacing) * 6)}.gap-7{gap:calc(var(--spacing) * 7)}.gap-8{gap:calc(var(--spacing) * 8)}.gap-\[--spacing\(var\(--gap\)\)\]{gap:calc(var(--spacing) * var(--gap))}:where(.space-y-1>:not(:last-child)){--tw-space-y-reverse:0;margin-block-start:calc(var(--spacing) * var(--tw-space-y-reverse));margin-block-end:calc(var(--spacing) * calc(1 - var(--tw-space-y-reverse)))}:where(.space-y-2>:not(:last-child)){--tw-space-y-reverse:0;margin-block-start:calc(calc(var(--spacing) * 2) * var(--tw-space-y-reverse));margin-block-end:calc(calc(var(--spacing) * 2) * calc(1 - var(--tw-space-y-reverse)))}:where(.space-y-3>:not(:last-child)){--tw-space-y-reverse:0;margin-block-start:calc(calc(var(--spacing) * 3) * var(--tw-space-y-reverse));margin-block-end:calc(calc(var(--spacing) * 3) * calc(1 - var(--tw-space-y-reverse)))}:where(.space-y-4>:not(:last-child)){--tw-space-y-reverse:0;margin-block-start:calc(calc(var(--spacing) * 4) * var(--tw-space-y-reverse));margin-block-end:calc(calc(var(--spacing) * 4) * calc(1 - var(--tw-space-y-reverse)))}:where(.space-y-5>:not(:last-child)){--tw-space-y-reverse:0;margin-block-start:calc(calc(var(--spacing) * 5) * var(--tw-space-y-reverse));margin-block-end:calc(calc(var(--spacing) * 5) * calc(1 - var(--tw-space-y-reverse)))}.gap-x-4{column-gap:calc(var(--spacing) * 4)}.gap-x-5{column-gap:calc(var(--spacing) * 5)}.gap-x-6{column-gap:calc(var(--spacing) * 6)}:where(.-space-x-2>:not(:last-child)){--tw-space-x-reverse:0;margin-inline-start:calc(calc(var(--spacing) * -2) * var(--tw-space-x-reverse));margin-inline-end:calc(calc(var(--spacing) * -2) * calc(1 - var(--tw-space-x-reverse)))}.gap-y-0\.5{row-gap:calc(var(--spacing) * .5)}.gap-y-1{row-gap:var(--spacing)}.gap-y-3{row-gap:calc(var(--spacing) * 3)}.gap-y-4{row-gap:calc(var(--spacing) * 4)}:where(.divide-y>:not(:last-child)){--tw-divide-y-reverse:0;border-bottom-style:var(--tw-border-style);border-top-style:var(--tw-border-style);border-top-width:calc(1px * var(--tw-divide-y-reverse));border-bottom-width:calc(1px * calc(1 - var(--tw-divide-y-reverse)))}:where(.divide-border>:not(:last-child)){border-color:var(--border)}.self-end{align-self:flex-end}.self-start{align-self:flex-start}.self-stretch{align-self:stretch}.justify-self-end{justify-self:flex-end}.truncate{text-overflow:ellipsis;white-space:nowrap;overflow:hidden}.overflow-auto{overflow:auto}.overflow-hidden{overflow:hidden}.overflow-visible{overflow:visible}.overflow-x-auto{overflow-x:auto}.overflow-x-hidden{overflow-x:hidden}.overflow-y-auto{overflow-y:auto}.overscroll-contain{overscroll-behavior:contain}.overscroll-x-contain{overscroll-behavior-x:contain}.rounded{border-radius:.25rem}.rounded-2xl{border-radius:var(--radius-2xl)}.rounded-\[2px\]{border-radius:2px}.rounded-\[4px\]{border-radius:4px}.rounded-\[calc\(var\(--radius\)-5px\)\]{border-radius:calc(var(--radius) - 5px)}.rounded-\[inherit\]{border-radius:inherit}.rounded-full{border-radius:3.40282e38px}.rounded-lg{border-radius:var(--radius)}.rounded-md{border-radius:var(--radius-control)}.rounded-none{border-radius:0}.rounded-sm{border-radius:calc(var(--radius) - 4px)}.rounded-xl{border-radius:calc(var(--radius) + 4px)}.rounded-xs{border-radius:var(--radius-xs)}.rounded-s-md{border-start-start-radius:var(--radius-control);border-end-start-radius:var(--radius-control)}.rounded-e-md{border-start-end-radius:var(--radius-control);border-end-end-radius:var(--radius-control)}.rounded-l{border-top-left-radius:.25rem;border-bottom-left-radius:.25rem}.border{border-style:var(--tw-border-style);border-width:1px}.border-0{border-style:var(--tw-border-style);border-width:0}.border-2{border-style:var(--tw-border-style);border-width:2px}.border-\[1\.5px\]{border-style:var(--tw-border-style);border-width:1.5px}.border-y{border-block-style:var(--tw-border-style);border-block-width:1px}.border-s{border-inline-start-style:var(--tw-border-style);border-inline-start-width:1px}.border-e{border-inline-end-style:var(--tw-border-style);border-inline-end-width:1px}.border-t{border-top-style:var(--tw-border-style);border-top-width:1px}.border-b{border-bottom-style:var(--tw-border-style);border-bottom-width:1px}.border-l-2{border-left-style:var(--tw-border-style);border-left-width:2px}.border-dashed{--tw-border-style:dashed;border-style:dashed}.border-none{--tw-border-style:none;border-style:none}.border-border,.border-border\/50{border-color:var(--border)}@supports (color:color-mix(in lab, red, red)){.border-border\/50{border-color:color-mix(in oklab, var(--border) 50%, transparent)}}.border-border\/60{border-color:var(--border)}@supports (color:color-mix(in lab, red, red)){.border-border\/60{border-color:color-mix(in oklab, var(--border) 60%, transparent)}}.border-border\/70{border-color:var(--border)}@supports (color:color-mix(in lab, red, red)){.border-border\/70{border-color:color-mix(in oklab, var(--border) 70%, transparent)}}.border-destructive,.border-destructive\/20{border-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.border-destructive\/20{border-color:color-mix(in oklab, var(--destructive) 20%, transparent)}}.border-destructive\/30{border-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.border-destructive\/30{border-color:color-mix(in oklab, var(--destructive) 30%, transparent)}}.border-input{border-color:var(--input)}.border-positive\/20{border-color:var(--positive)}@supports (color:color-mix(in lab, red, red)){.border-positive\/20{border-color:color-mix(in oklab, var(--positive) 20%, transparent)}}.border-positive\/25{border-color:var(--positive)}@supports (color:color-mix(in lab, red, red)){.border-positive\/25{border-color:color-mix(in oklab, var(--positive) 25%, transparent)}}.border-positive\/30{border-color:var(--positive)}@supports (color:color-mix(in lab, red, red)){.border-positive\/30{border-color:color-mix(in oklab, var(--positive) 30%, transparent)}}.border-primary{border-color:var(--primary)}.border-primary-foreground\/25{border-color:var(--primary-foreground)}@supports (color:color-mix(in lab, red, red)){.border-primary-foreground\/25{border-color:color-mix(in oklab, var(--primary-foreground) 25%, transparent)}}.border-primary\/20{border-color:var(--primary)}@supports (color:color-mix(in lab, red, red)){.border-primary\/20{border-color:color-mix(in oklab, var(--primary) 20%, transparent)}}.border-primary\/40{border-color:var(--primary)}@supports (color:color-mix(in lab, red, red)){.border-primary\/40{border-color:color-mix(in oklab, var(--primary) 40%, transparent)}}.border-sidebar-border{border-color:var(--sidebar-border)}.border-transparent{border-color:#0000}.border-warning\/20{border-color:var(--warning)}@supports (color:color-mix(in lab, red, red)){.border-warning\/20{border-color:color-mix(in oklab, var(--warning) 20%, transparent)}}.border-warning\/30{border-color:var(--warning)}@supports (color:color-mix(in lab, red, red)){.border-warning\/30{border-color:color-mix(in oklab, var(--warning) 30%, transparent)}}.border-white\/15{border-color:#ffffff26}@supports (color:color-mix(in lab, red, red)){.border-white\/15{border-color:color-mix(in oklab, var(--color-white) 15%, transparent)}}.border-white\/20{border-color:#fff3}@supports (color:color-mix(in lab, red, red)){.border-white\/20{border-color:color-mix(in oklab, var(--color-white) 20%, transparent)}}.bg-\[Canvas\]{background-color:canvas}.bg-accent,.bg-accent\/40{background-color:var(--accent)}@supports (color:color-mix(in lab, red, red)){.bg-accent\/40{background-color:color-mix(in oklab, var(--accent) 40%, transparent)}}.bg-accent\/50{background-color:var(--accent)}@supports (color:color-mix(in lab, red, red)){.bg-accent\/50{background-color:color-mix(in oklab, var(--accent) 50%, transparent)}}.bg-accent\/70{background-color:var(--accent)}@supports (color:color-mix(in lab, red, red)){.bg-accent\/70{background-color:color-mix(in oklab, var(--accent) 70%, transparent)}}.bg-background,.bg-background\/40{background-color:var(--background)}@supports (color:color-mix(in lab, red, red)){.bg-background\/40{background-color:color-mix(in oklab, var(--background) 40%, transparent)}}.bg-black\/10{background-color:#0000001a}@supports (color:color-mix(in lab, red, red)){.bg-black\/10{background-color:color-mix(in oklab, var(--color-black) 10%, transparent)}}.bg-black\/60{background-color:#0009}@supports (color:color-mix(in lab, red, red)){.bg-black\/60{background-color:color-mix(in oklab, var(--color-black) 60%, transparent)}}.bg-border{background-color:var(--border)}.bg-card,.bg-card\/40{background-color:var(--card)}@supports (color:color-mix(in lab, red, red)){.bg-card\/40{background-color:color-mix(in oklab, var(--card) 40%, transparent)}}.bg-card\/80{background-color:var(--card)}@supports (color:color-mix(in lab, red, red)){.bg-card\/80{background-color:color-mix(in oklab, var(--card) 80%, transparent)}}.bg-card\/90{background-color:var(--card)}@supports (color:color-mix(in lab, red, red)){.bg-card\/90{background-color:color-mix(in oklab, var(--card) 90%, transparent)}}.bg-current{background-color:currentColor}.bg-destructive{background-color:var(--destructive)}.bg-destructive-light{background-color:var(--destructive-light)}.bg-destructive\/10{background-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.bg-destructive\/10{background-color:color-mix(in oklab, var(--destructive) 10%, transparent)}}.bg-foreground{background-color:var(--foreground)}.bg-input{background-color:var(--input)}.bg-muted,.bg-muted\/30{background-color:var(--muted)}@supports (color:color-mix(in lab, red, red)){.bg-muted\/30{background-color:color-mix(in oklab, var(--muted) 30%, transparent)}}.bg-muted\/40{background-color:var(--muted)}@supports (color:color-mix(in lab, red, red)){.bg-muted\/40{background-color:color-mix(in oklab, var(--muted) 40%, transparent)}}.bg-muted\/50{background-color:var(--muted)}@supports (color:color-mix(in lab, red, red)){.bg-muted\/50{background-color:color-mix(in oklab, var(--muted) 50%, transparent)}}.bg-popover{background-color:var(--popover)}.bg-positive{background-color:var(--positive)}.bg-positive-light{background-color:var(--positive-light)}.bg-primary{background-color:var(--primary)}.bg-primary-foreground,.bg-primary-foreground\/20{background-color:var(--primary-foreground)}@supports (color:color-mix(in lab, red, red)){.bg-primary-foreground\/20{background-color:color-mix(in oklab, var(--primary-foreground) 20%, transparent)}}.bg-primary\/5{background-color:var(--primary)}@supports (color:color-mix(in lab, red, red)){.bg-primary\/5{background-color:color-mix(in oklab, var(--primary) 5%, transparent)}}.bg-primary\/10{background-color:var(--primary)}@supports (color:color-mix(in lab, red, red)){.bg-primary\/10{background-color:color-mix(in oklab, var(--primary) 10%, transparent)}}.bg-primary\/20{background-color:var(--primary)}@supports (color:color-mix(in lab, red, red)){.bg-primary\/20{background-color:color-mix(in oklab, var(--primary) 20%, transparent)}}.bg-secondary,.bg-secondary\/40{background-color:var(--secondary)}@supports (color:color-mix(in lab, red, red)){.bg-secondary\/40{background-color:color-mix(in oklab, var(--secondary) 40%, transparent)}}.bg-secondary\/50{background-color:var(--secondary)}@supports (color:color-mix(in lab, red, red)){.bg-secondary\/50{background-color:color-mix(in oklab, var(--secondary) 50%, transparent)}}.bg-secondary\/60{background-color:var(--secondary)}@supports (color:color-mix(in lab, red, red)){.bg-secondary\/60{background-color:color-mix(in oklab, var(--secondary) 60%, transparent)}}.bg-sidebar{background-color:var(--sidebar)}.bg-sidebar-border{background-color:var(--sidebar-border)}.bg-transparent{background-color:#0000}.bg-warning{background-color:var(--warning)}.bg-warning-light{background-color:var(--warning-light)}.bg-white{background-color:var(--color-white)}.bg-white\/10{background-color:#ffffff1a}@supports (color:color-mix(in lab, red, red)){.bg-white\/10{background-color:color-mix(in oklab, var(--color-white) 10%, transparent)}}.bg-clip-padding{background-clip:padding-box}.object-cover{object-fit:cover}.p-0{padding:0}.p-0\.5{padding:calc(var(--spacing) * .5)}.p-1{padding:var(--spacing)}.p-2{padding:calc(var(--spacing) * 2)}.p-3{padding:calc(var(--spacing) * 3)}.p-4{padding:calc(var(--spacing) * 4)}.p-5{padding:calc(var(--spacing) * 5)}.p-6{padding:calc(var(--spacing) * 6)}.p-7{padding:calc(var(--spacing) * 7)}.p-8{padding:calc(var(--spacing) * 8)}.p-\[3px\]{padding:3px}.px-\(--card-spacing\){padding-inline:var(--card-spacing)}.px-0{padding-inline:0}.px-1{padding-inline:var(--spacing)}.px-1\.5{padding-inline:calc(var(--spacing) * 1.5)}.px-2{padding-inline:calc(var(--spacing) * 2)}.px-2\.5{padding-inline:calc(var(--spacing) * 2.5)}.px-3{padding-inline:calc(var(--spacing) * 3)}.px-4{padding-inline:calc(var(--spacing) * 4)}.px-5{padding-inline:calc(var(--spacing) * 5)}.px-6{padding-inline:calc(var(--spacing) * 6)}.px-8{padding-inline:calc(var(--spacing) * 8)}.py-\(--card-spacing\){padding-block:var(--card-spacing)}.py-0{padding-block:0}.py-0\.5{padding-block:calc(var(--spacing) * .5)}.py-1{padding-block:var(--spacing)}.py-1\.5{padding-block:calc(var(--spacing) * 1.5)}.py-2{padding-block:calc(var(--spacing) * 2)}.py-2\.5{padding-block:calc(var(--spacing) * 2.5)}.py-3{padding-block:calc(var(--spacing) * 3)}.py-4{padding-block:calc(var(--spacing) * 4)}.py-5{padding-block:calc(var(--spacing) * 5)}.py-6{padding-block:calc(var(--spacing) * 6)}.py-7{padding-block:calc(var(--spacing) * 7)}.py-8{padding-block:calc(var(--spacing) * 8)}.py-10{padding-block:calc(var(--spacing) * 10)}.py-12{padding-block:calc(var(--spacing) * 12)}.py-14{padding-block:calc(var(--spacing) * 14)}.py-16{padding-block:calc(var(--spacing) * 16)}.ps-2{padding-inline-start:calc(var(--spacing) * 2)}.ps-3{padding-inline-start:calc(var(--spacing) * 3)}.ps-4{padding-inline-start:calc(var(--spacing) * 4)}.ps-8{padding-inline-start:calc(var(--spacing) * 8)}.ps-9{padding-inline-start:calc(var(--spacing) * 9)}.pe-1{padding-inline-end:var(--spacing)}.pe-2\.5{padding-inline-end:calc(var(--spacing) * 2.5)}.pe-3{padding-inline-end:calc(var(--spacing) * 3)}.pe-8{padding-inline-end:calc(var(--spacing) * 8)}.pe-9{padding-inline-end:calc(var(--spacing) * 9)}.pe-12{padding-inline-end:calc(var(--spacing) * 12)}.pe-14{padding-inline-end:calc(var(--spacing) * 14)}.pt-0{padding-top:0}.pt-1{padding-top:var(--spacing)}.pt-2{padding-top:calc(var(--spacing) * 2)}.pt-3{padding-top:calc(var(--spacing) * 3)}.pt-4{padding-top:calc(var(--spacing) * 4)}.pt-5{padding-top:calc(var(--spacing) * 5)}.pr-8{padding-right:calc(var(--spacing) * 8)}.pr-9{padding-right:calc(var(--spacing) * 9)}.pb-1{padding-bottom:var(--spacing)}.pb-2{padding-bottom:calc(var(--spacing) * 2)}.pb-3{padding-bottom:calc(var(--spacing) * 3)}.pb-4{padding-bottom:calc(var(--spacing) * 4)}.pb-5{padding-bottom:calc(var(--spacing) * 5)}.pb-6{padding-bottom:calc(var(--spacing) * 6)}.pl-2{padding-left:calc(var(--spacing) * 2)}.pl-3\.5{padding-left:calc(var(--spacing) * 3.5)}.pl-6{padding-left:calc(var(--spacing) * 6)}.pl-10{padding-left:calc(var(--spacing) * 10)}.text-center{text-align:center}.text-left{text-align:left}.text-right{text-align:right}.text-start{text-align:start}.align-middle{vertical-align:middle}.font-display{font-family:EB Garamond,Georgia,serif}.font-mono{font-family:var(--font-mono)}.font-sans{font-family:Manrope,system-ui,sans-serif}.text-2xl{font-size:var(--text-2xl);line-height:var(--tw-leading,var(--text-2xl--line-height))}.text-3xl{font-size:var(--text-3xl);line-height:var(--tw-leading,var(--text-3xl--line-height))}.text-4xl{font-size:var(--text-4xl);line-height:var(--tw-leading,var(--text-4xl--line-height))}.text-base{font-size:var(--text-base);line-height:var(--tw-leading,var(--text-base--line-height))}.text-lg{font-size:var(--text-lg);line-height:var(--tw-leading,var(--text-lg--line-height))}.text-sm{font-size:var(--text-sm);line-height:var(--tw-leading,var(--text-sm--line-height))}.text-sm\/relaxed{font-size:var(--text-sm);line-height:var(--leading-relaxed)}.text-xl{font-size:var(--text-xl);line-height:var(--tw-leading,var(--text-xl--line-height))}.text-xs{font-size:var(--text-xs);line-height:var(--tw-leading,var(--text-xs--line-height))}.text-\[9px\]{font-size:9px}.text-\[10px\]{font-size:10px}.text-\[11px\]{font-size:11px}.text-\[12\.5px\]{font-size:12.5px}.text-\[17px\]{font-size:17px}.text-\[20px\]{font-size:20px}.text-control{font-size:var(--control-text)}.leading-5{--tw-leading:calc(var(--spacing) * 5);line-height:calc(var(--spacing) * 5)}.leading-7{--tw-leading:calc(var(--spacing) * 7);line-height:calc(var(--spacing) * 7)}.leading-none{--tw-leading:1;line-height:1}.leading-normal{--tw-leading:var(--leading-normal);line-height:var(--leading-normal)}.leading-relaxed{--tw-leading:var(--leading-relaxed);line-height:var(--leading-relaxed)}.leading-snug{--tw-leading:var(--leading-snug);line-height:var(--leading-snug)}.leading-tight{--tw-leading:var(--leading-tight);line-height:var(--leading-tight)}.font-bold{--tw-font-weight:var(--font-weight-bold);font-weight:var(--font-weight-bold)}.font-medium{--tw-font-weight:var(--font-weight-medium);font-weight:var(--font-weight-medium)}.font-normal{--tw-font-weight:var(--font-weight-normal);font-weight:var(--font-weight-normal)}.font-semibold{--tw-font-weight:var(--font-weight-semibold);font-weight:var(--font-weight-semibold)}.tracking-\[\.18em\]{--tw-tracking:.18em;letter-spacing:.18em}.tracking-\[0\.12em\]{--tw-tracking:.12em;letter-spacing:.12em}.tracking-\[0\.14em\]{--tw-tracking:.14em;letter-spacing:.14em}.tracking-\[0\.16em\]{--tw-tracking:.16em;letter-spacing:.16em}.tracking-tight{--tw-tracking:var(--tracking-tight);letter-spacing:var(--tracking-tight)}.tracking-wide{--tw-tracking:var(--tracking-wide);letter-spacing:var(--tracking-wide)}.tracking-wider{--tw-tracking:var(--tracking-wider);letter-spacing:var(--tracking-wider)}.tracking-widest{--tw-tracking:var(--tracking-widest);letter-spacing:var(--tracking-widest)}.text-balance{text-wrap:balance}.break-words,.wrap-break-word{overflow-wrap:break-word}.break-all{word-break:break-all}.text-ellipsis{text-overflow:ellipsis}.whitespace-normal{white-space:normal}.whitespace-nowrap{white-space:nowrap}.whitespace-pre-wrap{white-space:pre-wrap}.text-\[CanvasText\]{color:canvastext}.text-accent-foreground{color:var(--accent-foreground)}.text-background{color:var(--background)}.text-card-foreground{color:var(--card-foreground)}.text-destructive{color:var(--destructive)}.text-destructive-text{color:var(--destructive-text)}.text-foreground,.text-foreground\/60{color:var(--foreground)}@supports (color:color-mix(in lab, red, red)){.text-foreground\/60{color:color-mix(in oklab, var(--foreground) 60%, transparent)}}.text-foreground\/80{color:var(--foreground)}@supports (color:color-mix(in lab, red, red)){.text-foreground\/80{color:color-mix(in oklab, var(--foreground) 80%, transparent)}}.text-muted-foreground{color:var(--muted-foreground)}.text-popover-foreground{color:var(--popover-foreground)}.text-positive-text{color:var(--positive-text)}.text-primary{color:var(--primary)}.text-primary-foreground,.text-primary-foreground\/65{color:var(--primary-foreground)}@supports (color:color-mix(in lab, red, red)){.text-primary-foreground\/65{color:color-mix(in oklab, var(--primary-foreground) 65%, transparent)}}.text-primary-foreground\/70{color:var(--primary-foreground)}@supports (color:color-mix(in lab, red, red)){.text-primary-foreground\/70{color:color-mix(in oklab, var(--primary-foreground) 70%, transparent)}}.text-primary-foreground\/85{color:var(--primary-foreground)}@supports (color:color-mix(in lab, red, red)){.text-primary-foreground\/85{color:color-mix(in oklab, var(--primary-foreground) 85%, transparent)}}.text-secondary-foreground{color:var(--secondary-foreground)}.text-sidebar-foreground,.text-sidebar-foreground\/70{color:var(--sidebar-foreground)}@supports (color:color-mix(in lab, red, red)){.text-sidebar-foreground\/70{color:color-mix(in oklab, var(--sidebar-foreground) 70%, transparent)}}.text-warning{color:var(--warning)}.text-warning-text{color:var(--warning-text)}.text-white{color:var(--color-white)}.uppercase{text-transform:uppercase}.italic{font-style:italic}.tabular-nums{--tw-numeric-spacing:tabular-nums;font-variant-numeric:var(--tw-ordinal,) var(--tw-slashed-zero,) var(--tw-numeric-figure,) var(--tw-numeric-spacing,) var(--tw-numeric-fraction,)}.line-through{text-decoration-line:line-through}.no-underline{text-decoration-line:none}.underline{text-decoration-line:underline}.underline-offset-4{text-underline-offset:4px}.antialiased{-webkit-font-smoothing:antialiased;-moz-osx-font-smoothing:grayscale}.opacity-0{opacity:0}.opacity-40{opacity:.4}.opacity-50{opacity:.5}.opacity-60{opacity:.6}.opacity-70{opacity:.7}.shadow{--tw-shadow:0 1px 3px 0 var(--tw-shadow-color,#0000001a), 0 1px 2px -1px var(--tw-shadow-color,#0000001a);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.shadow-\[0_0_0_1px_var\(--sidebar-border\)\]{--tw-shadow:0 0 0 1px var(--tw-shadow-color,var(--sidebar-border));box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.shadow-lg{--tw-shadow:var(--elevation-4);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.shadow-md{--tw-shadow:var(--elevation-3);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.shadow-none{--tw-shadow:0 0 #0000;box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.shadow-sm{--tw-shadow:var(--elevation-2);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.shadow-xl{--tw-shadow:0 20px 25px -5px var(--tw-shadow-color,#0000001a), 0 8px 10px -6px var(--tw-shadow-color,#0000001a);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.shadow-xs{--tw-shadow:var(--elevation-1);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.ring,.ring-1{--tw-ring-shadow:var(--tw-ring-inset,) 0 0 0 calc(1px + var(--tw-ring-offset-width)) var(--tw-ring-color,currentcolor);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.ring-2{--tw-ring-shadow:var(--tw-ring-inset,) 0 0 0 calc(2px + var(--tw-ring-offset-width)) var(--tw-ring-color,currentcolor);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.ring-3{--tw-ring-shadow:var(--tw-ring-inset,) 0 0 0 calc(3px + var(--tw-ring-offset-width)) var(--tw-ring-color,currentcolor);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.ring-background{--tw-ring-color:var(--background)}.ring-card{--tw-ring-color:var(--card)}.ring-foreground\/10{--tw-ring-color:var(--foreground)}@supports (color:color-mix(in lab, red, red)){.ring-foreground\/10{--tw-ring-color:color-mix(in oklab, var(--foreground) 10%, transparent)}}.ring-primary{--tw-ring-color:var(--primary)}.ring-sidebar-ring{--tw-ring-color:var(--sidebar-ring)}.ring-offset-background{--tw-ring-offset-color:var(--background)}.outline-hidden{--tw-outline-style:none;outline-style:none}@media (forced-colors:active){.outline-hidden{outline-offset:2px;outline:2px solid #0000}}.outline{outline-style:var(--tw-outline-style);outline-width:1px}.blur{--tw-blur:blur(8px);filter:var(--tw-blur,) var(--tw-brightness,) var(--tw-contrast,) var(--tw-grayscale,) var(--tw-hue-rotate,) var(--tw-invert,) var(--tw-saturate,) var(--tw-sepia,) var(--tw-drop-shadow,)}.blur-2xl{--tw-blur:blur(var(--blur-2xl));filter:var(--tw-blur,) var(--tw-brightness,) var(--tw-contrast,) var(--tw-grayscale,) var(--tw-hue-rotate,) var(--tw-invert,) var(--tw-saturate,) var(--tw-sepia,) var(--tw-drop-shadow,)}.blur-3xl{--tw-blur:blur(var(--blur-3xl));filter:var(--tw-blur,) var(--tw-brightness,) var(--tw-contrast,) var(--tw-grayscale,) var(--tw-hue-rotate,) var(--tw-invert,) var(--tw-saturate,) var(--tw-sepia,) var(--tw-drop-shadow,)}.filter{filter:var(--tw-blur,) var(--tw-brightness,) var(--tw-contrast,) var(--tw-grayscale,) var(--tw-hue-rotate,) var(--tw-invert,) var(--tw-saturate,) var(--tw-sepia,) var(--tw-drop-shadow,)}.backdrop-blur{--tw-backdrop-blur:blur(8px);-webkit-backdrop-filter:var(--tw-backdrop-blur,) var(--tw-backdrop-brightness,) var(--tw-backdrop-contrast,) var(--tw-backdrop-grayscale,) var(--tw-backdrop-hue-rotate,) var(--tw-backdrop-invert,) var(--tw-backdrop-opacity,) var(--tw-backdrop-saturate,) var(--tw-backdrop-sepia,);backdrop-filter:var(--tw-backdrop-blur,) var(--tw-backdrop-brightness,) var(--tw-backdrop-contrast,) var(--tw-backdrop-grayscale,) var(--tw-backdrop-hue-rotate,) var(--tw-backdrop-invert,) var(--tw-backdrop-opacity,) var(--tw-backdrop-saturate,) var(--tw-backdrop-sepia,)}.transition{transition-property:color,background-color,border-color,outline-color,text-decoration-color,fill,stroke,--tw-gradient-from,--tw-gradient-via,--tw-gradient-to,opacity,box-shadow,transform,translate,scale,rotate,filter,-webkit-backdrop-filter,backdrop-filter,display,content-visibility,overlay,pointer-events;transition-timing-function:var(--tw-ease,var(--default-transition-timing-function));transition-duration:var(--tw-duration,var(--duration-ui))}.transition-\[color\,box-shadow\]{transition-property:color,box-shadow;transition-timing-function:var(--tw-ease,var(--default-transition-timing-function));transition-duration:var(--tw-duration,var(--duration-ui))}.transition-\[left\,right\,width\]{transition-property:left,right,width;transition-timing-function:var(--tw-ease,var(--default-transition-timing-function));transition-duration:var(--tw-duration,var(--duration-ui))}.transition-\[margin\,opacity\]{transition-property:margin,opacity;transition-timing-function:var(--tw-ease,var(--default-transition-timing-function));transition-duration:var(--tw-duration,var(--duration-ui))}.transition-\[opacity\,color\,background-color\]{transition-property:opacity,color,background-color;transition-timing-function:var(--tw-ease,var(--default-transition-timing-function));transition-duration:var(--tw-duration,var(--duration-ui))}.transition-\[translate\,scale\,opacity\]{transition-property:translate,scale,opacity;transition-timing-function:var(--tw-ease,var(--default-transition-timing-function));transition-duration:var(--tw-duration,var(--duration-ui))}.transition-\[width\,height\,padding\]{transition-property:width,height,padding;transition-timing-function:var(--tw-ease,var(--default-transition-timing-function));transition-duration:var(--tw-duration,var(--duration-ui))}.transition-\[width\]{transition-property:width;transition-timing-function:var(--tw-ease,var(--default-transition-timing-function));transition-duration:var(--tw-duration,var(--duration-ui))}.transition-all{transition-property:all;transition-timing-function:var(--tw-ease,var(--default-transition-timing-function));transition-duration:var(--tw-duration,var(--duration-ui))}.transition-colors{transition-property:color,background-color,border-color,outline-color,text-decoration-color,fill,stroke,--tw-gradient-from,--tw-gradient-via,--tw-gradient-to;transition-timing-function:var(--tw-ease,var(--default-transition-timing-function));transition-duration:var(--tw-duration,var(--duration-ui))}.transition-opacity{transition-property:opacity;transition-timing-function:var(--tw-ease,var(--default-transition-timing-function));transition-duration:var(--tw-duration,var(--duration-ui))}.transition-shadow{transition-property:box-shadow;transition-timing-function:var(--tw-ease,var(--default-transition-timing-function));transition-duration:var(--tw-duration,var(--duration-ui))}.transition-transform{transition-property:transform,translate,scale,rotate;transition-timing-function:var(--tw-ease,var(--default-transition-timing-function));transition-duration:var(--tw-duration,var(--duration-ui))}.duration-100{--tw-duration:.1s;transition-duration:.1s}.duration-200{--tw-duration:.2s;transition-duration:.2s}.duration-300{--tw-duration:.3s;transition-duration:.3s}.duration-500{--tw-duration:.5s;transition-duration:.5s}.ease-in-out{--tw-ease:var(--ease-in-out);transition-timing-function:var(--ease-in-out)}.ease-linear{--tw-ease:linear;transition-timing-function:linear}.contain-content{contain:content}.outline-none{--tw-outline-style:none;outline-style:none}.select-none{-webkit-user-select:none;user-select:none}.size-control{inline-size:var(--control-h);block-size:var(--control-h)}.\[--cell-size\:--spacing\(9\)\]{--cell-size:calc(var(--spacing) * 9)}.\[--cell-size\:…\]{--cell-size:…}.\[contain-intrinsic-size\:auto_10rem\]{contain-intrinsic-size:auto 10rem}.\[content-visibility\:auto\]{content-visibility:auto}.not-checked\:bg-input:not(:checked){background-color:var(--input)}.group-focus-within\/menu-item\:opacity-100:is(:where(.group\/menu-item):focus-within *){opacity:1}@media (hover:hover){.group-hover\:scale-105:is(:where(.group):hover *){--tw-scale-x:105%;--tw-scale-y:105%;--tw-scale-z:105%;scale:var(--tw-scale-x) var(--tw-scale-y)}.group-hover\:text-primary:is(:where(.group):hover *){color:var(--primary)}.group-hover\/file-upload\:opacity-100:is(:where(.group\/file-upload):hover *),.group-hover\/menu-item\:opacity-100:is(:where(.group\/menu-item):hover *){opacity:1}}.group-has-data-\[sidebar\=menu-action\]\/menu-item\:pe-8:is(:where(.group\/menu-item):has([data-sidebar=menu-action]) *){padding-inline-end:calc(var(--spacing) * 8)}.group-has-data-\[size\=lg\]\/avatar-group\:size-10:is(:where(.group\/avatar-group):has([data-size=lg]) *){width:calc(var(--spacing) * 10);height:calc(var(--spacing) * 10)}.group-has-data-\[size\=sm\]\/avatar-group\:size-6:is(:where(.group\/avatar-group):has([data-size=sm]) *){width:calc(var(--spacing) * 6);height:calc(var(--spacing) * 6)}.group-has-data-\[slot\=message-footer\]\/message\:-translate-y-8:is(:where(.group\/message):has([data-slot=message-footer]) *){--tw-translate-y:calc(var(--spacing) * -8);translate:var(--tw-translate-x) var(--tw-translate-y)}.group-has-data-\[variant\=ghost\]\/message\:px-0:is(:where(.group\/message):has([data-variant=ghost]) *){padding-inline:0}.group-has-\[\[data-orientation\=horizontal\]\]\/field\:text-balance:is(:where(.group\/field):has([data-orientation=horizontal]) *){text-wrap:balance}.group-has-\[\[data-slot\=item-description\]\]\/item\:translate-y-0\.5:is(:where(.group\/item):has([data-slot=item-description]) *){--tw-translate-y:calc(var(--spacing) * .5);translate:var(--tw-translate-x) var(--tw-translate-y)}.group-has-\[\[data-slot\=item-description\]\]\/item\:self-start:is(:where(.group\/item):has([data-slot=item-description]) *){align-self:flex-start}.group-has-\[\>input\]\/input-group\:pt-2\.5:is(:where(.group\/input-group):has(>input) *){padding-top:calc(var(--spacing) * 2.5)}.group-has-\[\>input\]\/input-group\:pb-2\.5:is(:where(.group\/input-group):has(>input) *){padding-bottom:calc(var(--spacing) * 2.5)}.group-data-empty\/combobox-content\:flex:is(:where(.group\/combobox-content)[data-empty] *){display:flex}.group-data-\[align\=end\]\/bubble\:self-end:is(:where(.group\/bubble)[data-align=end] *){align-self:flex-end}.group-data-\[align\=end\]\/message\:justify-end:is(:where(.group\/message)[data-align=end] *){justify-content:flex-end}.group-data-\[align\=end\]\/message\:self-end:is(:where(.group\/message)[data-align=end] *){align-self:flex-end}.group-data-\[collapsible\=icon\]\:-mt-8:is(:where(.group)[data-collapsible=icon] *){margin-top:calc(var(--spacing) * -8)}.group-data-\[collapsible\=icon\]\:hidden:is(:where(.group)[data-collapsible=icon] *){display:none}.group-data-\[collapsible\=icon\]\:size-8\!:is(:where(.group)[data-collapsible=icon] *){width:calc(var(--spacing) * 8)!important;height:calc(var(--spacing) * 8)!important}.group-data-\[collapsible\=icon\]\:w-\(--sidebar-width-icon\):is(:where(.group)[data-collapsible=icon] *){width:var(--sidebar-width-icon)}.group-data-\[collapsible\=icon\]\:w-\[calc\(var\(--sidebar-width-icon\)\+\(--spacing\(4\)\)\)\]:is(:where(.group)[data-collapsible=icon] *){width:calc(var(--sidebar-width-icon) + (calc(var(--spacing) * 4)))}.group-data-\[collapsible\=icon\]\:w-\[calc\(var\(--sidebar-width-icon\)\+\(--spacing\(4\)\)\+2px\)\]:is(:where(.group)[data-collapsible=icon] *){width:calc(var(--sidebar-width-icon) + (calc(var(--spacing) * 4)) + 2px)}.group-data-\[collapsible\=icon\]\:overflow-hidden:is(:where(.group)[data-collapsible=icon] *){overflow:hidden}.group-data-\[collapsible\=icon\]\:p-0\!:is(:where(.group)[data-collapsible=icon] *){padding:0!important}.group-data-\[collapsible\=icon\]\:p-2\!:is(:where(.group)[data-collapsible=icon] *){padding:calc(var(--spacing) * 2)!important}.group-data-\[collapsible\=icon\]\:opacity-0:is(:where(.group)[data-collapsible=icon] *){opacity:0}.group-data-\[collapsible\=offcanvas\]\:right-\[calc\(var\(--sidebar-width\)\*-1\)\]:is(:where(.group)[data-collapsible=offcanvas] *){right:calc(var(--sidebar-width) * -1)}.group-data-\[collapsible\=offcanvas\]\:left-\[calc\(var\(--sidebar-width\)\*-1\)\]:is(:where(.group)[data-collapsible=offcanvas] *){left:calc(var(--sidebar-width) * -1)}.group-data-\[collapsible\=offcanvas\]\:w-0:is(:where(.group)[data-collapsible=offcanvas] *){width:0}.group-data-\[collapsible\=offcanvas\]\:translate-x-0:is(:where(.group)[data-collapsible=offcanvas] *){--tw-translate-x:0px;translate:var(--tw-translate-x) var(--tw-translate-y)}.group-data-\[disabled\=true\]\:pointer-events-none:is(:where(.group)[data-disabled=true] *){pointer-events:none}.group-data-\[disabled\=true\]\:opacity-50:is(:where(.group)[data-disabled=true] *),.group-data-\[disabled\=true\]\/field\:opacity-50:is(:where(.group\/field)[data-disabled=true] *),.group-data-\[disabled\=true\]\/input-group\:opacity-50:is(:where(.group\/input-group)[data-disabled=true] *){opacity:.5}.group-data-\[orientation\=horizontal\]\/tabs\:h-9:is(:where(.group\/tabs)[data-orientation=horizontal] *){height:calc(var(--spacing) * 9)}.group-data-\[orientation\=vertical\]\/attachment\:absolute:is(:where(.group\/attachment)[data-orientation=vertical] *){position:absolute}.group-data-\[orientation\=vertical\]\/attachment\:end-3:is(:where(.group\/attachment)[data-orientation=vertical] *){inset-inline-end:calc(var(--spacing) * 3)}.group-data-\[orientation\=vertical\]\/attachment\:top-3:is(:where(.group\/attachment)[data-orientation=vertical] *){top:calc(var(--spacing) * 3)}.group-data-\[orientation\=vertical\]\/attachment\:w-full:is(:where(.group\/attachment)[data-orientation=vertical] *){width:100%}.group-data-\[orientation\=vertical\]\/attachment\:gap-1:is(:where(.group\/attachment)[data-orientation=vertical] *){gap:var(--spacing)}.group-data-\[orientation\=vertical\]\/attachment\:px-1:is(:where(.group\/attachment)[data-orientation=vertical] *){padding-inline:var(--spacing)}.group-data-\[orientation\=vertical\]\/tabs\:h-fit:is(:where(.group\/tabs)[data-orientation=vertical] *){height:fit-content}.group-data-\[orientation\=vertical\]\/tabs\:w-full:is(:where(.group\/tabs)[data-orientation=vertical] *){width:100%}.group-data-\[orientation\=vertical\]\/tabs\:flex-col:is(:where(.group\/tabs)[data-orientation=vertical] *){flex-direction:column}.group-data-\[orientation\=vertical\]\/tabs\:justify-start:is(:where(.group\/tabs)[data-orientation=vertical] *){justify-content:flex-start}.group-data-\[side\=left\]\:-right-4:is(:where(.group)[data-side=left] *){right:calc(var(--spacing) * -4)}.group-data-\[side\=left\]\:border-r:is(:where(.group)[data-side=left] *){border-right-style:var(--tw-border-style);border-right-width:1px}.group-data-\[side\=right\]\:left-0:is(:where(.group)[data-side=right] *){left:0}.group-data-\[side\=right\]\:rotate-180:is(:where(.group)[data-side=right] *){rotate:180deg}.group-data-\[side\=right\]\:border-l:is(:where(.group)[data-side=right] *){border-left-style:var(--tw-border-style);border-left-width:1px}.group-data-\[size\=default\]\/avatar\:size-2\.5:is(:where(.group\/avatar)[data-size=default] *){width:calc(var(--spacing) * 2.5);height:calc(var(--spacing) * 2.5)}.group-data-\[size\=lg\]\/avatar\:size-3:is(:where(.group\/avatar)[data-size=lg] *){width:calc(var(--spacing) * 3);height:calc(var(--spacing) * 3)}.group-data-\[size\=sm\]\/alert-dialog-content\:grid:is(:where(.group\/alert-dialog-content)[data-size=sm] *){display:grid}.group-data-\[size\=sm\]\/alert-dialog-content\:grid-cols-2:is(:where(.group\/alert-dialog-content)[data-size=sm] *){grid-template-columns:repeat(2,minmax(0,1fr))}.group-data-\[size\=sm\]\/attachment\:w-8:is(:where(.group\/attachment)[data-size=sm] *){width:calc(var(--spacing) * 8)}.group-data-\[size\=sm\]\/avatar\:size-2:is(:where(.group\/avatar)[data-size=sm] *){width:calc(var(--spacing) * 2);height:calc(var(--spacing) * 2)}.group-data-\[size\=sm\]\/avatar\:text-xs:is(:where(.group\/avatar)[data-size=sm] *){font-size:var(--text-xs);line-height:var(--tw-leading,var(--text-xs--line-height))}.group-data-\[size\=xs\]\/attachment\:w-7:is(:where(.group\/attachment)[data-size=xs] *){width:calc(var(--spacing) * 7)}.group-data-\[size\=xs\]\/attachment\:rounded-md:is(:where(.group\/attachment)[data-size=xs] *){border-radius:var(--radius-control)}.group-data-\[state\=done\]\/attachment\:opacity-100:is(:where(.group\/attachment)[data-state=done] *){opacity:1}.group-data-\[state\=error\]\/attachment\:bg-destructive\/10:is(:where(.group\/attachment)[data-state=error] *){background-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.group-data-\[state\=error\]\/attachment\:bg-destructive\/10:is(:where(.group\/attachment)[data-state=error] *){background-color:color-mix(in oklab, var(--destructive) 10%, transparent)}}.group-data-\[state\=error\]\/attachment\:text-destructive:is(:where(.group\/attachment)[data-state=error] *),.group-data-\[state\=error\]\/attachment\:text-destructive\/80:is(:where(.group\/attachment)[data-state=error] *){color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.group-data-\[state\=error\]\/attachment\:text-destructive\/80:is(:where(.group\/attachment)[data-state=error] *){color:color-mix(in oklab, var(--destructive) 80%, transparent)}}.group-data-\[state\=idle\]\/attachment\:opacity-100:is(:where(.group\/attachment)[data-state=idle] *){opacity:1}.group-data-\[state\=open\]\:rotate-180:is(:where(.group)[data-state=open] *){rotate:180deg}.group-data-\[state\=processing\]\/attachment\:shimmer:is(:where(.group\/attachment)[data-state=processing] *){--_spread:var(--shimmer-spread,calc(3ch + 40px));--_base:currentColor;--_highlight:var(--shimmer-color,oklch(from currentColor l c h / calc(alpha * .2)));background-image:var(--shimmer-image,linear-gradient(calc(90deg + var(--shimmer-angle)), var(--_base) calc(50% - var(--_spread)), var(--_highlight) calc(50% - var(--_spread) * .5), var(--_highlight) 50%, var(--_highlight) calc(50% + var(--_spread) * .5), var(--_base) calc(50% + var(--_spread))))}@supports (color:color-mix(in lab, red, red)){.group-data-\[state\=processing\]\/attachment\:shimmer:is(:where(.group\/attachment)[data-state=processing] *){background-image:var(--shimmer-image,linear-gradient(calc(90deg + var(--shimmer-angle)), var(--_base) calc(50% - var(--_spread)), color-mix(in oklch, var(--_highlight), var(--_base) 50%) calc(50% - var(--_spread) * .5), var(--_highlight) 50%, color-mix(in oklch, var(--_highlight), var(--_base) 50%) calc(50% + var(--_spread) * .5), var(--_base) calc(50% + var(--_spread))))}}.group-data-\[state\=processing\]\/attachment\:shimmer:is(:where(.group\/attachment)[data-state=processing] *){background-repeat:no-repeat;background-size:calc(200% + var(--_spread) * 2) 100%;-webkit-text-fill-color:var(--shimmer-text-fill,transparent);animation:tw-shimmer var(--shimmer-duration,2s) linear infinite;background-position:0 0;-webkit-background-clip:text;background-clip:text}.group-data-\[state\=processing\]\/attachment\:shimmer:is(:where(.group\/attachment)[data-state=processing] *):where(.dark,.dark *){--_highlight:var(--shimmer-color,oklch(from currentColor max(.8, calc(l + .4)) c h / calc(alpha + .4)))}.group-data-\[state\=processing\]\/attachment\:shimmer:is(:where(.group\/attachment)[data-state=processing] *):where([dir=rtl],[dir=rtl] *){animation-direction:reverse}@media (prefers-reduced-motion:reduce){.group-data-\[state\=processing\]\/attachment\:shimmer:is(:where(.group\/attachment)[data-state=processing] *){-webkit-text-fill-color:currentColor;animation:none}}.group-data-\[state\=uploading\]\/attachment\:shimmer:is(:where(.group\/attachment)[data-state=uploading] *){--_spread:var(--shimmer-spread,calc(3ch + 40px));--_base:currentColor;--_highlight:var(--shimmer-color,oklch(from currentColor l c h / calc(alpha * .2)));background-image:var(--shimmer-image,linear-gradient(calc(90deg + var(--shimmer-angle)), var(--_base) calc(50% - var(--_spread)), var(--_highlight) calc(50% - var(--_spread) * .5), var(--_highlight) 50%, var(--_highlight) calc(50% + var(--_spread) * .5), var(--_base) calc(50% + var(--_spread))))}@supports (color:color-mix(in lab, red, red)){.group-data-\[state\=uploading\]\/attachment\:shimmer:is(:where(.group\/attachment)[data-state=uploading] *){background-image:var(--shimmer-image,linear-gradient(calc(90deg + var(--shimmer-angle)), var(--_base) calc(50% - var(--_spread)), color-mix(in oklch, var(--_highlight), var(--_base) 50%) calc(50% - var(--_spread) * .5), var(--_highlight) 50%, color-mix(in oklch, var(--_highlight), var(--_base) 50%) calc(50% + var(--_spread) * .5), var(--_base) calc(50% + var(--_spread))))}}.group-data-\[state\=uploading\]\/attachment\:shimmer:is(:where(.group\/attachment)[data-state=uploading] *){background-repeat:no-repeat;background-size:calc(200% + var(--_spread) * 2) 100%;-webkit-text-fill-color:var(--shimmer-text-fill,transparent);animation:tw-shimmer var(--shimmer-duration,2s) linear infinite;background-position:0 0;-webkit-background-clip:text;background-clip:text}.group-data-\[state\=uploading\]\/attachment\:shimmer:is(:where(.group\/attachment)[data-state=uploading] *):where(.dark,.dark *){--_highlight:var(--shimmer-color,oklch(from currentColor max(.8, calc(l + .4)) c h / calc(alpha + .4)))}.group-data-\[state\=uploading\]\/attachment\:shimmer:is(:where(.group\/attachment)[data-state=uploading] *):where([dir=rtl],[dir=rtl] *){animation-direction:reverse}@media (prefers-reduced-motion:reduce){.group-data-\[state\=uploading\]\/attachment\:shimmer:is(:where(.group\/attachment)[data-state=uploading] *){-webkit-text-fill-color:currentColor;animation:none}}.group-data-\[variant\=floating\]\:rounded-lg:is(:where(.group)[data-variant=floating] *){border-radius:var(--radius)}.group-data-\[variant\=floating\]\:border:is(:where(.group)[data-variant=floating] *){border-style:var(--tw-border-style);border-width:1px}.group-data-\[variant\=floating\]\:border-sidebar-border:is(:where(.group)[data-variant=floating] *){border-color:var(--sidebar-border)}.group-data-\[variant\=floating\]\:shadow-sm:is(:where(.group)[data-variant=floating] *){--tw-shadow:var(--elevation-2);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.group-data-\[variant\=line\]\/tabs-list\:bg-transparent:is(:where(.group\/tabs-list)[data-variant=line] *){background-color:#0000}.group-data-\[variant\=outline\]\/field-group\:-mb-2:is(:where(.group\/field-group)[data-variant=outline] *){margin-bottom:calc(var(--spacing) * -2)}.group-data-\[variant\=separator\]\/marker\:flex-none:is(:where(.group\/marker)[data-variant=separator] *){flex:none}.group-data-\[variant\=separator\]\/marker\:text-center:is(:where(.group\/marker)[data-variant=separator] *){text-align:center}.group-data-\[vaul-drawer-direction\=bottom\]\/drawer-content\:block:is(:where(.group\/drawer-content)[data-vaul-drawer-direction=bottom] *){display:block}.group-data-\[vaul-drawer-direction\=bottom\]\/drawer-content\:text-center:is(:where(.group\/drawer-content)[data-vaul-drawer-direction=bottom] *),.group-data-\[vaul-drawer-direction\=top\]\/drawer-content\:text-center:is(:where(.group\/drawer-content)[data-vaul-drawer-direction=top] *){text-align:center}.group-data-\[viewport\=false\]\/navigation-menu\:top-full:is(:where(.group\/navigation-menu)[data-viewport=false] *){top:100%}.group-data-\[viewport\=false\]\/navigation-menu\:mt-1\.5:is(:where(.group\/navigation-menu)[data-viewport=false] *){margin-top:calc(var(--spacing) * 1.5)}.group-data-\[viewport\=false\]\/navigation-menu\:overflow-hidden:is(:where(.group\/navigation-menu)[data-viewport=false] *){overflow:hidden}.group-data-\[viewport\=false\]\/navigation-menu\:rounded-md:is(:where(.group\/navigation-menu)[data-viewport=false] *){border-radius:var(--radius-control)}.group-data-\[viewport\=false\]\/navigation-menu\:border:is(:where(.group\/navigation-menu)[data-viewport=false] *){border-style:var(--tw-border-style);border-width:1px}.group-data-\[viewport\=false\]\/navigation-menu\:bg-popover:is(:where(.group\/navigation-menu)[data-viewport=false] *){background-color:var(--popover)}.group-data-\[viewport\=false\]\/navigation-menu\:text-popover-foreground:is(:where(.group\/navigation-menu)[data-viewport=false] *){color:var(--popover-foreground)}.group-data-\[viewport\=false\]\/navigation-menu\:shadow:is(:where(.group\/navigation-menu)[data-viewport=false] *){--tw-shadow:0 1px 3px 0 var(--tw-shadow-color,#0000001a), 0 1px 2px -1px var(--tw-shadow-color,#0000001a);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.group-data-\[viewport\=false\]\/navigation-menu\:duration-200:is(:where(.group\/navigation-menu)[data-viewport=false] *){--tw-duration:.2s;transition-duration:.2s}.peer-checked\:opacity-100:is(:where(.peer):checked~*){opacity:1}@media (hover:hover){.peer-hover\/menu-button\:text-sidebar-accent-foreground:is(:where(.peer\/menu-button):hover~*){color:var(--sidebar-accent-foreground)}}.peer-disabled\:cursor-not-allowed:is(:where(.peer):disabled~*){cursor:not-allowed}.peer-disabled\:opacity-50:is(:where(.peer):disabled~*){opacity:.5}.peer-data-\[active\=true\]\/menu-button\:text-sidebar-accent-foreground:is(:where(.peer\/menu-button)[data-active=true]~*){color:var(--sidebar-accent-foreground)}.peer-data-\[size\=default\]\/menu-button\:top-1\.5:is(:where(.peer\/menu-button)[data-size=default]~*){top:calc(var(--spacing) * 1.5)}.peer-data-\[size\=lg\]\/menu-button\:top-2\.5:is(:where(.peer\/menu-button)[data-size=lg]~*){top:calc(var(--spacing) * 2.5)}.peer-data-\[size\=sm\]\/menu-button\:top-1:is(:where(.peer\/menu-button)[data-size=sm]~*){top:var(--spacing)}.selection\:bg-primary ::selection{background-color:var(--primary)}.selection\:bg-primary::selection{background-color:var(--primary)}.selection\:text-primary-foreground ::selection{color:var(--primary-foreground)}.selection\:text-primary-foreground::selection{color:var(--primary-foreground)}.file\:inline-flex::file-selector-button{display:inline-flex}.file\:h-7::file-selector-button{height:calc(var(--spacing) * 7)}.file\:border-0::file-selector-button{border-style:var(--tw-border-style);border-width:0}.file\:bg-transparent::file-selector-button{background-color:#0000}.file\:text-sm::file-selector-button{font-size:var(--text-sm);line-height:var(--tw-leading,var(--text-sm--line-height))}.file\:font-medium::file-selector-button{--tw-font-weight:var(--font-weight-medium);font-weight:var(--font-weight-medium)}.file\:text-foreground::file-selector-button{color:var(--foreground)}.placeholder\:text-muted-foreground::placeholder{color:var(--muted-foreground)}.before\:me-1:before{content:var(--tw-content);margin-inline-end:var(--spacing)}.before\:h-px:before{content:var(--tw-content);height:1px}.before\:min-w-0:before{content:var(--tw-content);min-width:0}.before\:flex-1:before{content:var(--tw-content);flex:1}.before\:bg-border:before{content:var(--tw-content);background-color:var(--border)}.after\:absolute:after{content:var(--tw-content);position:absolute}.after\:-inset-2:after{content:var(--tw-content);inset:calc(var(--spacing) * -2)}.after\:inset-y-0:after{content:var(--tw-content);inset-block:0}.after\:left-1\/2:after{content:var(--tw-content);left:50%}.after\:ms-1:after{content:var(--tw-content);margin-inline-start:var(--spacing)}.after\:h-px:after{content:var(--tw-content);height:1px}.after\:w-1:after{content:var(--tw-content);width:var(--spacing)}.after\:w-\[2px\]:after{content:var(--tw-content);width:2px}.after\:min-w-0:after{content:var(--tw-content);min-width:0}.after\:flex-1:after{content:var(--tw-content);flex:1}.after\:-translate-x-1\/2:after{content:var(--tw-content);--tw-translate-x:calc(calc(1 / 2 * 100%) * -1);translate:var(--tw-translate-x) var(--tw-translate-y)}.after\:bg-border:after{content:var(--tw-content);background-color:var(--border)}.after\:bg-foreground:after{content:var(--tw-content);background-color:var(--foreground)}.after\:opacity-0:after{content:var(--tw-content);opacity:0}.after\:transition-opacity:after{content:var(--tw-content);transition-property:opacity;transition-timing-function:var(--tw-ease,var(--default-transition-timing-function));transition-duration:var(--tw-duration,var(--duration-ui))}.group-data-\[collapsible\=offcanvas\]\:after\:left-full:is(:where(.group)[data-collapsible=offcanvas] *):after{content:var(--tw-content);left:100%}.group-data-\[orientation\=horizontal\]\/tabs\:after\:inset-x-0:is(:where(.group\/tabs)[data-orientation=horizontal] *):after{content:var(--tw-content);inset-inline:0}.group-data-\[orientation\=horizontal\]\/tabs\:after\:bottom-\[-5px\]:is(:where(.group\/tabs)[data-orientation=horizontal] *):after{content:var(--tw-content);bottom:-5px}.group-data-\[orientation\=horizontal\]\/tabs\:after\:h-0\.5:is(:where(.group\/tabs)[data-orientation=horizontal] *):after{content:var(--tw-content);height:calc(var(--spacing) * .5)}.group-data-\[orientation\=vertical\]\/tabs\:after\:inset-y-0:is(:where(.group\/tabs)[data-orientation=vertical] *):after{content:var(--tw-content);inset-block:0}.group-data-\[orientation\=vertical\]\/tabs\:after\:-end-1:is(:where(.group\/tabs)[data-orientation=vertical] *):after{content:var(--tw-content);inset-inline-end:calc(var(--spacing) * -1)}.group-data-\[orientation\=vertical\]\/tabs\:after\:w-0\.5:is(:where(.group\/tabs)[data-orientation=vertical] *):after{content:var(--tw-content);width:calc(var(--spacing) * .5)}.first\:rounded-s-md:first-child{border-start-start-radius:var(--radius-control);border-end-start-radius:var(--radius-control)}.first\:border-s:first-child{border-inline-start-style:var(--tw-border-style);border-inline-start-width:1px}.last\:mt-0:last-child{margin-top:0}.last\:rounded-e-md:last-child{border-start-end-radius:var(--radius-control);border-end-end-radius:var(--radius-control)}.last\:border-b-0:last-child{border-bottom-style:var(--tw-border-style);border-bottom-width:0}.checked\:border-primary:checked{border-color:var(--primary)}.checked\:bg-primary:checked{background-color:var(--primary)}.checked\:text-primary-foreground:checked{color:var(--primary-foreground)}.empty\:hidden:empty{display:none}.focus-within\:border-ring:focus-within{border-color:var(--ring)}.focus-within\:ring-1:focus-within{--tw-ring-shadow:var(--tw-ring-inset,) 0 0 0 calc(1px + var(--tw-ring-offset-width)) var(--tw-ring-color,currentcolor);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.focus-within\:ring-\[3px\]:focus-within{--tw-ring-shadow:var(--tw-ring-inset,) 0 0 0 calc(3px + var(--tw-ring-offset-width)) var(--tw-ring-color,currentcolor);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.focus-within\:ring-ring\/50:focus-within{--tw-ring-color:var(--ring)}@supports (color:color-mix(in lab, red, red)){.focus-within\:ring-ring\/50:focus-within{--tw-ring-color:color-mix(in oklab, var(--ring) 50%, transparent)}}@media (hover:hover){.hover\:border-primary:hover,.hover\:border-primary\/20:hover{border-color:var(--primary)}@supports (color:color-mix(in lab, red, red)){.hover\:border-primary\/20:hover{border-color:color-mix(in oklab, var(--primary) 20%, transparent)}}.hover\:border-primary\/40:hover{border-color:var(--primary)}@supports (color:color-mix(in lab, red, red)){.hover\:border-primary\/40:hover{border-color:color-mix(in oklab, var(--primary) 40%, transparent)}}.hover\:border-primary\/60:hover{border-color:var(--primary)}@supports (color:color-mix(in lab, red, red)){.hover\:border-primary\/60:hover{border-color:color-mix(in oklab, var(--primary) 60%, transparent)}}.hover\:bg-accent:hover,.hover\:bg-accent\/40:hover{background-color:var(--accent)}@supports (color:color-mix(in lab, red, red)){.hover\:bg-accent\/40:hover{background-color:color-mix(in oklab, var(--accent) 40%, transparent)}}.hover\:bg-destructive-light:hover{background-color:var(--destructive-light)}.hover\:bg-destructive\/90:hover{background-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.hover\:bg-destructive\/90:hover{background-color:color-mix(in oklab, var(--destructive) 90%, transparent)}}.hover\:bg-muted:hover,.hover\:bg-muted\/40:hover{background-color:var(--muted)}@supports (color:color-mix(in lab, red, red)){.hover\:bg-muted\/40:hover{background-color:color-mix(in oklab, var(--muted) 40%, transparent)}}.hover\:bg-muted\/50:hover{background-color:var(--muted)}@supports (color:color-mix(in lab, red, red)){.hover\:bg-muted\/50:hover{background-color:color-mix(in oklab, var(--muted) 50%, transparent)}}.hover\:bg-primary-hover:hover{background-color:var(--primary-hover)}.hover\:bg-primary\/5:hover{background-color:var(--primary)}@supports (color:color-mix(in lab, red, red)){.hover\:bg-primary\/5:hover{background-color:color-mix(in oklab, var(--primary) 5%, transparent)}}.hover\:bg-primary\/90:hover{background-color:var(--primary)}@supports (color:color-mix(in lab, red, red)){.hover\:bg-primary\/90:hover{background-color:color-mix(in oklab, var(--primary) 90%, transparent)}}.hover\:bg-secondary:hover{background-color:var(--secondary)}.hover\:bg-sidebar-accent:hover{background-color:var(--sidebar-accent)}.hover\:bg-transparent:hover{background-color:#0000}.hover\:text-accent-foreground:hover{color:var(--accent-foreground)}.hover\:text-destructive-text:hover{color:var(--destructive-text)}.hover\:text-foreground:hover{color:var(--foreground)}.hover\:text-muted-foreground:hover{color:var(--muted-foreground)}.hover\:text-primary:hover{color:var(--primary)}.hover\:text-sidebar-accent-foreground:hover{color:var(--sidebar-accent-foreground)}.hover\:underline:hover{text-decoration-line:underline}.hover\:opacity-100:hover{opacity:1}.hover\:shadow-\[0_0_0_1px_var\(--sidebar-accent\)\]:hover{--tw-shadow:0 0 0 1px var(--tw-shadow-color,var(--sidebar-accent));box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.hover\:group-data-\[collapsible\=offcanvas\]\:bg-sidebar:hover:is(:where(.group)[data-collapsible=offcanvas] *){background-color:var(--sidebar)}.hover\:after\:bg-sidebar-border:hover:after{content:var(--tw-content);background-color:var(--sidebar-border)}}.focus\:z-10:focus{z-index:10}.focus\:bg-accent:focus{background-color:var(--accent)}.focus\:text-accent-foreground:focus{color:var(--accent-foreground)}.focus\:ring-2:focus{--tw-ring-shadow:var(--tw-ring-inset,) 0 0 0 calc(2px + var(--tw-ring-offset-width)) var(--tw-ring-color,currentcolor);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.focus\:ring-ring:focus{--tw-ring-color:var(--ring)}.focus\:ring-offset-2:focus{--tw-ring-offset-width:2px;--tw-ring-offset-shadow:var(--tw-ring-inset,) 0 0 0 var(--tw-ring-offset-width) var(--tw-ring-offset-color)}.focus\:outline-hidden:focus{--tw-outline-style:none;outline-style:none}@media (forced-colors:active){.focus\:outline-hidden:focus{outline-offset:2px;outline:2px solid #0000}}.focus-visible\:z-10:focus-visible{z-index:10}.focus-visible\:border-ring:focus-visible{border-color:var(--ring)}.focus-visible\:opacity-100:focus-visible{opacity:1}.focus-visible\:ring-0:focus-visible{--tw-ring-shadow:var(--tw-ring-inset,) 0 0 0 calc(0px + var(--tw-ring-offset-width)) var(--tw-ring-color,currentcolor);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.focus-visible\:ring-1:focus-visible{--tw-ring-shadow:var(--tw-ring-inset,) 0 0 0 calc(1px + var(--tw-ring-offset-width)) var(--tw-ring-color,currentcolor);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.focus-visible\:ring-2:focus-visible{--tw-ring-shadow:var(--tw-ring-inset,) 0 0 0 calc(2px + var(--tw-ring-offset-width)) var(--tw-ring-color,currentcolor);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.focus-visible\:ring-\[3px\]:focus-visible{--tw-ring-shadow:var(--tw-ring-inset,) 0 0 0 calc(3px + var(--tw-ring-offset-width)) var(--tw-ring-color,currentcolor);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.focus-visible\:ring-destructive\/20:focus-visible{--tw-ring-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.focus-visible\:ring-destructive\/20:focus-visible{--tw-ring-color:color-mix(in oklab, var(--destructive) 20%, transparent)}}.focus-visible\:ring-ring:focus-visible,.focus-visible\:ring-ring\/50:focus-visible{--tw-ring-color:var(--ring)}@supports (color:color-mix(in lab, red, red)){.focus-visible\:ring-ring\/50:focus-visible{--tw-ring-color:color-mix(in oklab, var(--ring) 50%, transparent)}}.focus-visible\:ring-offset-1:focus-visible{--tw-ring-offset-width:1px;--tw-ring-offset-shadow:var(--tw-ring-inset,) 0 0 0 var(--tw-ring-offset-width) var(--tw-ring-offset-color)}.focus-visible\:outline-hidden:focus-visible{--tw-outline-style:none;outline-style:none}@media (forced-colors:active){.focus-visible\:outline-hidden:focus-visible{outline-offset:2px;outline:2px solid #0000}}.focus-visible\:outline-1:focus-visible{outline-style:var(--tw-outline-style);outline-width:1px}.focus-visible\:outline-ring:focus-visible{outline-color:var(--ring)}.active\:bg-sidebar-accent:active{background-color:var(--sidebar-accent)}.active\:text-sidebar-accent-foreground:active{color:var(--sidebar-accent-foreground)}.disabled\:pointer-events-none:disabled{pointer-events:none}.disabled\:cursor-not-allowed:disabled{cursor:not-allowed}.disabled\:opacity-50:disabled{opacity:.5}:is(.\*\:disabled\:cursor-not-allowed>*):disabled{cursor:not-allowed}:where([data-side=left]) .in-data-\[side\=left\]\:cursor-w-resize{cursor:w-resize}:where([data-side=right]) .in-data-\[side\=right\]\:cursor-e-resize{cursor:e-resize}.has-disabled\:pointer-events-none:has(:disabled){pointer-events:none}.has-disabled\:cursor-not-allowed:has(:disabled){cursor:not-allowed}.has-disabled\:opacity-50:has(:disabled){opacity:.5}.has-aria-expanded\:bg-muted\/50:has([aria-expanded=true]){background-color:var(--muted)}@supports (color:color-mix(in lab, red, red)){.has-aria-expanded\:bg-muted\/50:has([aria-expanded=true]){background-color:color-mix(in oklab, var(--muted) 50%, transparent)}}.has-aria-invalid\:border-destructive:has([aria-invalid=true]){border-color:var(--destructive)}.has-aria-invalid\:ring-\[3px\]:has([aria-invalid=true]){--tw-ring-shadow:var(--tw-ring-inset,) 0 0 0 calc(3px + var(--tw-ring-offset-width)) var(--tw-ring-color,currentcolor);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.has-aria-invalid\:ring-destructive\/20:has([aria-invalid=true]){--tw-ring-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.has-aria-invalid\:ring-destructive\/20:has([aria-invalid=true]){--tw-ring-color:color-mix(in oklab, var(--destructive) 20%, transparent)}}.has-data-\[slot\=alert-action\]\:pe-20:has([data-slot=alert-action]){padding-inline-end:calc(var(--spacing) * 20)}.has-data-\[slot\=alert-action\]\:pr-18:has([data-slot=alert-action]){padding-right:calc(var(--spacing) * 18)}.has-data-\[slot\=alert-dialog-media\]\:grid-rows-\[auto_auto_1fr\]:has([data-slot=alert-dialog-media]){grid-template-rows:auto auto 1fr}.has-data-\[slot\=alert-dialog-media\]\:gap-x-6:has([data-slot=alert-dialog-media]){column-gap:calc(var(--spacing) * 6)}.has-data-\[slot\=attachment-content\]\:w-30:has([data-slot=attachment-content]){width:calc(var(--spacing) * 30)}.has-data-\[slot\=attachment-content\]\:px-1\.5:has([data-slot=attachment-content]){padding-inline:calc(var(--spacing) * 1.5)}.has-data-\[slot\=attachment-content\]\:px-2:has([data-slot=attachment-content]){padding-inline:calc(var(--spacing) * 2)}.has-data-\[slot\=attachment-content\]\:px-2\.5:has([data-slot=attachment-content]){padding-inline:calc(var(--spacing) * 2.5)}.has-data-\[slot\=attachment-content\]\:py-1:has([data-slot=attachment-content]){padding-block:var(--spacing)}.has-data-\[slot\=attachment-content\]\:py-1\.5:has([data-slot=attachment-content]){padding-block:calc(var(--spacing) * 1.5)}.has-data-\[slot\=attachment-content\]\:py-2:has([data-slot=attachment-content]){padding-block:calc(var(--spacing) * 2)}.has-data-\[slot\=attachment-media\]\:p-1:has([data-slot=attachment-media]){padding:var(--spacing)}.has-data-\[slot\=attachment-media\]\:p-1\.5:has([data-slot=attachment-media]){padding:calc(var(--spacing) * 1.5)}.has-data-\[slot\=attachment-media\]\:p-2:has([data-slot=attachment-media]){padding:calc(var(--spacing) * 2)}.has-data-\[slot\=card-action\]\:grid-cols-\[1fr_auto\]:has([data-slot=card-action]){grid-template-columns:1fr auto}.has-data-\[slot\=combobox-chip\]\:px-1\.5:has([data-slot=combobox-chip]){padding-inline:calc(var(--spacing) * 1.5)}.has-data-\[slot\=combobox-chip-remove\]\:pe-0:has([data-slot=combobox-chip-remove]){padding-inline-end:0}.has-data-\[variant\=inset\]\:bg-sidebar:has([data-variant=inset]){background-color:var(--sidebar)}.has-\[\:checked\]\:border-primary:has(:checked){border-color:var(--primary)}.has-\[\:checked\]\:bg-accent:has(:checked){background-color:var(--accent)}.has-\[\:checked\]\:bg-primary:has(:checked),.has-\[\:checked\]\:bg-primary\/5:has(:checked){background-color:var(--primary)}@supports (color:color-mix(in lab, red, red)){.has-\[\:checked\]\:bg-primary\/5:has(:checked){background-color:color-mix(in oklab, var(--primary) 5%, transparent)}}.has-\[\:checked\]\:text-accent-foreground:has(:checked){color:var(--accent-foreground)}.has-\[\:checked\]\:text-primary-foreground:has(:checked){color:var(--primary-foreground)}.has-\[\:disabled\]\:pointer-events-none:has(:disabled){pointer-events:none}.has-\[\:disabled\]\:opacity-50:has(:disabled){opacity:.5}.has-\[\:focus-visible\]\:ring-\[3px\]:has(:focus-visible){--tw-ring-shadow:var(--tw-ring-inset,) 0 0 0 calc(3px + var(--tw-ring-offset-width)) var(--tw-ring-color,currentcolor);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.has-\[\:focus-visible\]\:ring-ring\/50:has(:focus-visible){--tw-ring-color:var(--ring)}@supports (color:color-mix(in lab, red, red)){.has-\[\:focus-visible\]\:ring-ring\/50:has(:focus-visible){--tw-ring-color:color-mix(in oklab, var(--ring) 50%, transparent)}}.has-\[\[data-slot\=input-group-control\]\:focus-visible\]\:border-ring:has([data-slot=input-group-control]:focus-visible){border-color:var(--ring)}.has-\[\[data-slot\=input-group-control\]\:focus-visible\]\:ring-\[3px\]:has([data-slot=input-group-control]:focus-visible){--tw-ring-shadow:var(--tw-ring-inset,) 0 0 0 calc(3px + var(--tw-ring-offset-width)) var(--tw-ring-color,currentcolor);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.has-\[\[data-slot\=input-group-control\]\:focus-visible\]\:ring-ring\/50:has([data-slot=input-group-control]:focus-visible){--tw-ring-color:var(--ring)}@supports (color:color-mix(in lab, red, red)){.has-\[\[data-slot\=input-group-control\]\:focus-visible\]\:ring-ring\/50:has([data-slot=input-group-control]:focus-visible){--tw-ring-color:color-mix(in oklab, var(--ring) 50%, transparent)}}.has-\[\[data-slot\]\[aria-invalid\=true\]\]\:border-destructive:has([data-slot][aria-invalid=true]){border-color:var(--destructive)}.has-\[\[data-slot\]\[aria-invalid\=true\]\]\:ring-destructive\/20:has([data-slot][aria-invalid=true]){--tw-ring-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.has-\[\[data-slot\]\[aria-invalid\=true\]\]\:ring-destructive\/20:has([data-slot][aria-invalid=true]){--tw-ring-color:color-mix(in oklab, var(--destructive) 20%, transparent)}}.has-\[button\]\:p-0:has(:is(button)){padding:0}.has-\[button\]\:ring-0:has(:is(button)){--tw-ring-shadow:var(--tw-ring-inset,) 0 0 0 calc(0px + var(--tw-ring-offset-width)) var(--tw-ring-color,currentcolor);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.has-\[select\:disabled\]\:opacity-50:has(:is(select:disabled)){opacity:.5}.has-\[\>\[data-align\=block-end\]\]\:h-auto:has(>[data-align=block-end]){height:auto}.has-\[\>\[data-align\=block-end\]\]\:flex-col:has(>[data-align=block-end]){flex-direction:column}.has-\[\>\[data-align\=block-start\]\]\:h-auto:has(>[data-align=block-start]){height:auto}.has-\[\>\[data-align\=block-start\]\]\:flex-col:has(>[data-align=block-start]){flex-direction:column}.has-\[\>\[data-slot\=button-group\]\]\:gap-2:has(>[data-slot=button-group]){gap:calc(var(--spacing) * 2)}.has-\[\>\[data-slot\=checkbox-group\]\]\:gap-3:has(>[data-slot=checkbox-group]){gap:calc(var(--spacing) * 3)}.has-\[\>\[data-slot\=field-content\]\]\:items-start:has(>[data-slot=field-content]){align-items:flex-start}.has-\[\>\[data-slot\=field\]\]\:w-full:has(>[data-slot=field]){width:100%}.has-\[\>\[data-slot\=field\]\]\:flex-col:has(>[data-slot=field]){flex-direction:column}.has-\[\>\[data-slot\=field\]\]\:rounded-md:has(>[data-slot=field]){border-radius:var(--radius-control)}.has-\[\>\[data-slot\=field\]\]\:border:has(>[data-slot=field]){border-style:var(--tw-border-style);border-width:1px}.has-\[\>\[data-slot\=radio-group\]\]\:gap-3:has(>[data-slot=radio-group]){gap:calc(var(--spacing) * 3)}@media (hover:hover){.has-\[\>a\]\:hover\:bg-muted\/50:has(>a):hover{background-color:var(--muted)}@supports (color:color-mix(in lab, red, red)){.has-\[\>a\]\:hover\:bg-muted\/50:has(>a):hover{background-color:color-mix(in oklab, var(--muted) 50%, transparent)}}}.has-\[\>button\]\:ms-\[-0\.45rem\]:has(>button){margin-inline-start:-.45rem}.has-\[\>button\]\:me-\[-0\.45rem\]:has(>button){margin-inline-end:-.45rem}@media (hover:hover){.has-\[\>button\]\:hover\:bg-muted\/50:has(>button):hover{background-color:var(--muted)}@supports (color:color-mix(in lab, red, red)){.has-\[\>button\]\:hover\:bg-muted\/50:has(>button):hover{background-color:color-mix(in oklab, var(--muted) 50%, transparent)}}}.has-\[\>kbd\]\:ms-\[-0\.35rem\]:has(>kbd){margin-inline-start:-.35rem}.has-\[\>kbd\]\:me-\[-0\.35rem\]:has(>kbd){margin-inline-end:-.35rem}.has-\[\>svg\]\:grid-cols-\[calc\(var\(--spacing\)\*4\)_1fr\]:has(>svg){grid-template-columns:calc(var(--spacing) * 4) 1fr}.has-\[\>svg\]\:gap-x-3:has(>svg){column-gap:calc(var(--spacing) * 3)}.has-\[\>svg\]\:p-0:has(>svg){padding:0}.has-\[\>svg\]\:px-2:has(>svg){padding-inline:calc(var(--spacing) * 2)}.has-\[\>svg\]\:px-2\.5:has(>svg){padding-inline:calc(var(--spacing) * 2.5)}.has-\[\>textarea\]\:h-auto:has(>textarea){height:auto}.aria-disabled\:pointer-events-none[aria-disabled=true]{pointer-events:none}.aria-disabled\:opacity-50[aria-disabled=true]{opacity:.5}.aria-invalid\:border-destructive[aria-invalid=true]{border-color:var(--destructive)}.aria-invalid\:ring-destructive\/20[aria-invalid=true]{--tw-ring-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.aria-invalid\:ring-destructive\/20[aria-invalid=true]{--tw-ring-color:color-mix(in oklab, var(--destructive) 20%, transparent)}}.focus-visible\:aria-invalid\:border-destructive:focus-visible[aria-invalid=true]{border-color:var(--destructive)}.focus-visible\:aria-invalid\:ring-destructive\/20:focus-visible[aria-invalid=true]{--tw-ring-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.focus-visible\:aria-invalid\:ring-destructive\/20:focus-visible[aria-invalid=true]{--tw-ring-color:color-mix(in oklab, var(--destructive) 20%, transparent)}}.aria-\[orientation\=horizontal\]\:h-px[aria-orientation=horizontal]{height:1px}.aria-\[orientation\=horizontal\]\:w-full[aria-orientation=horizontal]{width:100%}.aria-\[orientation\=horizontal\]\:after\:left-0[aria-orientation=horizontal]:after{content:var(--tw-content);left:0}.aria-\[orientation\=horizontal\]\:after\:h-1[aria-orientation=horizontal]:after{content:var(--tw-content);height:var(--spacing)}.aria-\[orientation\=horizontal\]\:after\:w-full[aria-orientation=horizontal]:after{content:var(--tw-content);width:100%}.aria-\[orientation\=horizontal\]\:after\:translate-x-0[aria-orientation=horizontal]:after{content:var(--tw-content);--tw-translate-x:0px;translate:var(--tw-translate-x) var(--tw-translate-y)}.aria-\[orientation\=horizontal\]\:after\:-translate-y-1\/2[aria-orientation=horizontal]:after{content:var(--tw-content);--tw-translate-y:calc(calc(1 / 2 * 100%) * -1);translate:var(--tw-translate-x) var(--tw-translate-y)}.aria-\[orientation\=vertical\]\:flex-col[aria-orientation=vertical]{flex-direction:column}.data-autoscrolling\:scrollbar-none[data-autoscrolling]{scrollbar-width:none}.data-empty\:p-0[data-empty]{padding:0}.data-highlighted\:bg-accent[data-highlighted]{background-color:var(--accent)}.data-highlighted\:text-accent-foreground[data-highlighted]{color:var(--accent-foreground)}:is(.group-data-\[align\=end\]\/message\:\*\:data-slot\:self-end:is(:where(.group\/message)[data-align=end] *)>*)[data-slot]{align-self:flex-end}.data-\[active\]\:bg-accent[data-active]{background-color:var(--accent)}.data-\[active\]\:text-accent-foreground[data-active]{color:var(--accent-foreground)}.data-\[active\=false\]\:pointer-events-none[data-active=false]{pointer-events:none}.data-\[active\=false\]\:scale-95[data-active=false]{--tw-scale-x:95%;--tw-scale-y:95%;--tw-scale-z:95%;scale:var(--tw-scale-x) var(--tw-scale-y)}.data-\[active\=false\]\:opacity-0[data-active=false]{opacity:0}.data-\[active\=false\]\:duration-400[data-active=false]{--tw-duration:.4s;transition-duration:.4s}.data-\[active\=false\]\:ease-\[cubic-bezier\(0\.7\,0\,0\.84\,0\)\][data-active=false]{--tw-ease:cubic-bezier(.7,0,.84,0);transition-timing-function:cubic-bezier(.7,0,.84,0)}.data-\[active\=true\]\:translate-y-0[data-active=true]{--tw-translate-y:0px;translate:var(--tw-translate-x) var(--tw-translate-y)}.data-\[active\=true\]\:scale-100[data-active=true]{--tw-scale-x:100%;--tw-scale-y:100%;--tw-scale-z:100%;scale:var(--tw-scale-x) var(--tw-scale-y)}.data-\[active\=true\]\:bg-accent\/50[data-active=true]{background-color:var(--accent)}@supports (color:color-mix(in lab, red, red)){.data-\[active\=true\]\:bg-accent\/50[data-active=true]{background-color:color-mix(in oklab, var(--accent) 50%, transparent)}}.data-\[active\=true\]\:bg-sidebar-accent[data-active=true]{background-color:var(--sidebar-accent)}.data-\[active\=true\]\:font-medium[data-active=true]{--tw-font-weight:var(--font-weight-medium);font-weight:var(--font-weight-medium)}.data-\[active\=true\]\:text-accent-foreground[data-active=true]{color:var(--accent-foreground)}.data-\[active\=true\]\:text-sidebar-accent-foreground[data-active=true]{color:var(--sidebar-accent-foreground)}.data-\[active\=true\]\:opacity-100[data-active=true]{opacity:1}.data-\[active\=true\]\:ease-\[cubic-bezier\(0\.23\,1\,0\.32\,1\)\][data-active=true]{--tw-ease:cubic-bezier(.23,1,.32,1);transition-timing-function:cubic-bezier(.23,1,.32,1)}@media (hover:hover){.data-\[active\=true\]\:hover\:bg-accent[data-active=true]:hover{background-color:var(--accent)}}.data-\[active\=true\]\:focus\:bg-accent[data-active=true]:focus{background-color:var(--accent)}.data-\[align\=end\]\:flex-row-reverse[data-align=end]{flex-direction:row-reverse}.data-\[align\=end\]\:self-end[data-align=end]{align-self:flex-end}.data-\[chips\=true\]\:min-w-\(--anchor-width\)[data-chips=true]{min-width:var(--anchor-width)}.data-\[clickable\=true\]\:cursor-pointer[data-clickable=true]{cursor:pointer}@media (hover:hover){.data-\[clickable\=true\]\:hover\:bg-accent\/50[data-clickable=true]:hover{background-color:var(--accent)}@supports (color:color-mix(in lab, red, red)){.data-\[clickable\=true\]\:hover\:bg-accent\/50[data-clickable=true]:hover{background-color:color-mix(in oklab, var(--accent) 50%, transparent)}}}.data-\[direction\=end\]\:bottom-4[data-direction=end]{bottom:calc(var(--spacing) * 4)}.data-\[direction\=end\]\:data-\[active\=false\]\:translate-y-full[data-direction=end][data-active=false]{--tw-translate-y:100%;translate:var(--tw-translate-x) var(--tw-translate-y)}.data-\[direction\=start\]\:top-4[data-direction=start]{top:calc(var(--spacing) * 4)}.data-\[direction\=start\]\:data-\[active\=false\]\:-translate-y-full[data-direction=start][data-active=false]{--tw-translate-y:-100%;translate:var(--tw-translate-x) var(--tw-translate-y)}.data-\[disabled\]\:pointer-events-none[data-disabled]{pointer-events:none}.data-\[disabled\]\:opacity-50[data-disabled]{opacity:.5}.data-\[disabled\=true\]\:pointer-events-none[data-disabled=true]{pointer-events:none}.data-\[disabled\=true\]\:opacity-50[data-disabled=true]{opacity:.5}.data-\[dragging\=true\]\:border-ring[data-dragging=true]{border-color:var(--ring)}.data-\[dragging\=true\]\:bg-accent\/60[data-dragging=true]{background-color:var(--accent)}@supports (color:color-mix(in lab, red, red)){.data-\[dragging\=true\]\:bg-accent\/60[data-dragging=true]{background-color:color-mix(in oklab, var(--accent) 60%, transparent)}}.data-\[error\=true\]\:text-destructive[data-error=true]{color:var(--destructive)}.data-\[filled\=true\]\:border-solid[data-filled=true]{--tw-border-style:solid;border-style:solid}.data-\[filled\=true\]\:border-transparent[data-filled=true]{border-color:#0000}.data-\[inset\]\:ps-8[data-inset]{padding-inline-start:calc(var(--spacing) * 8)}.data-\[invalid\=true\]\:text-destructive[data-invalid=true]{color:var(--destructive)}.data-\[orientation\=horizontal\]\:h-px[data-orientation=horizontal]{height:1px}.data-\[orientation\=horizontal\]\:w-full[data-orientation=horizontal]{width:100%}.data-\[orientation\=horizontal\]\:flex-col[data-orientation=horizontal]{flex-direction:column}.data-\[orientation\=horizontal\]\:flex-row[data-orientation=horizontal]{flex-direction:row}.data-\[orientation\=horizontal\]\:items-start[data-orientation=horizontal]{align-items:flex-start}.data-\[orientation\=vertical\]\:h-auto[data-orientation=vertical]{height:auto}.data-\[orientation\=vertical\]\:h-full[data-orientation=vertical]{height:100%}.data-\[orientation\=vertical\]\:min-h-44[data-orientation=vertical]{min-height:calc(var(--spacing) * 44)}.data-\[orientation\=vertical\]\:w-4[data-orientation=vertical]{width:calc(var(--spacing) * 4)}.data-\[orientation\=vertical\]\:w-px[data-orientation=vertical]{width:1px}.data-\[orientation\=vertical\]\:flex-col[data-orientation=vertical]{flex-direction:column}.data-\[orientation\=vertical\]\:items-stretch[data-orientation=vertical]{align-items:stretch}.data-\[placeholder\]\:text-muted-foreground[data-placeholder]{color:var(--muted-foreground)}.data-\[selected\=true\]\:bg-accent[data-selected=true]{background-color:var(--accent)}.data-\[selected\=true\]\:text-accent-foreground[data-selected=true]{color:var(--accent-foreground)}.data-\[size\=default\]\:h-\[1\.15rem\][data-size=default]{height:1.15rem}.data-\[size\=default\]\:w-8[data-size=default]{width:calc(var(--spacing) * 8)}.data-\[size\=lg\]\:size-10[data-size=lg]{width:calc(var(--spacing) * 10);height:calc(var(--spacing) * 10)}.data-\[size\=sm\]\:size-6[data-size=sm]{width:calc(var(--spacing) * 6);height:calc(var(--spacing) * 6)}.data-\[size\=sm\]\:h-3\.5[data-size=sm]{height:calc(var(--spacing) * 3.5)}.data-\[size\=sm\]\:h-8[data-size=sm]{height:calc(var(--spacing) * 8)}.data-\[size\=sm\]\:w-6[data-size=sm]{width:calc(var(--spacing) * 6)}.data-\[size\=sm\]\:max-w-xs[data-size=sm]{max-width:var(--container-xs)}.data-\[size\=sm\]\:py-1[data-size=sm]{padding-block:var(--spacing)}:is(.\*\:data-\[slot\=alert-description\]\:text-destructive\/90>*)[data-slot=alert-description]{color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){:is(.\*\:data-\[slot\=alert-description\]\:text-destructive\/90>*)[data-slot=alert-description]{color:color-mix(in oklab, var(--destructive) 90%, transparent)}}:is(.\*\:data-\[slot\=attachment\]\:flex-none>*)[data-slot=attachment]{flex:none}:is(.\*\:data-\[slot\=attachment\]\:snap-start>*)[data-slot=attachment]{scroll-snap-align:start}:is(.\*\:data-\[slot\=avatar\]\:ring-2>*)[data-slot=avatar]{--tw-ring-shadow:var(--tw-ring-inset,) 0 0 0 calc(2px + var(--tw-ring-offset-width)) var(--tw-ring-color,currentcolor);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}:is(.\*\:data-\[slot\=avatar\]\:ring-background>*)[data-slot=avatar]{--tw-ring-color:var(--background)}:is(.\*\:data-\[slot\=bubble-content\]\:rounded-none>*)[data-slot=bubble-content]{border-radius:0}:is(.\*\:data-\[slot\=bubble-content\]\:border-border>*)[data-slot=bubble-content]{border-color:var(--border)}:is(.\*\:data-\[slot\=bubble-content\]\:bg-\[oklch\(from_var\(--primary\)_0\.93_calc\(c\*0\.4\)_h\)\]>*)[data-slot=bubble-content]{background-color:oklch(from var(--primary) .93 calc(c * .4) h)}:is(.\*\:data-\[slot\=bubble-content\]\:bg-background>*)[data-slot=bubble-content]{background-color:var(--background)}:is(.\*\:data-\[slot\=bubble-content\]\:bg-destructive\/10>*)[data-slot=bubble-content]{background-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){:is(.\*\:data-\[slot\=bubble-content\]\:bg-destructive\/10>*)[data-slot=bubble-content]{background-color:color-mix(in oklab, var(--destructive) 10%, transparent)}}:is(.\*\:data-\[slot\=bubble-content\]\:bg-muted>*)[data-slot=bubble-content]{background-color:var(--muted)}:is(.\*\:data-\[slot\=bubble-content\]\:bg-primary>*)[data-slot=bubble-content]{background-color:var(--primary)}:is(.\*\:data-\[slot\=bubble-content\]\:bg-secondary>*)[data-slot=bubble-content]{background-color:var(--secondary)}:is(.\*\:data-\[slot\=bubble-content\]\:bg-transparent>*)[data-slot=bubble-content]{background-color:#0000}:is(.\*\:data-\[slot\=bubble-content\]\:p-0>*)[data-slot=bubble-content]{padding:0}:is(.\*\:data-\[slot\=bubble-content\]\:text-destructive>*)[data-slot=bubble-content]{color:var(--destructive)}:is(.\*\:data-\[slot\=bubble-content\]\:text-foreground>*)[data-slot=bubble-content]{color:var(--foreground)}:is(.\*\:data-\[slot\=bubble-content\]\:text-primary-foreground>*)[data-slot=bubble-content]{color:var(--primary-foreground)}:is(.\*\:data-\[slot\=bubble-content\]\:text-secondary-foreground>*)[data-slot=bubble-content]{color:var(--secondary-foreground)}.data-\[slot\=checkbox-group\]\:gap-3[data-slot=checkbox-group]{gap:calc(var(--spacing) * 3)}:is(.\*\:data-\[slot\=input-group\]\:m-1>*)[data-slot=input-group]{margin:var(--spacing)}:is(.\*\:data-\[slot\=input-group\]\:mb-0>*)[data-slot=input-group]{margin-bottom:0}:is(.\*\:data-\[slot\=input-group\]\:h-8>*)[data-slot=input-group]{height:calc(var(--spacing) * 8)}:is(.\*\:data-\[slot\=input-group\]\:w-auto>*)[data-slot=input-group]{width:auto}:is(.\*\:data-\[slot\=input-group\]\:border-input\/30>*)[data-slot=input-group]{border-color:var(--input)}@supports (color:color-mix(in lab, red, red)){:is(.\*\:data-\[slot\=input-group\]\:border-input\/30>*)[data-slot=input-group]{border-color:color-mix(in oklab, var(--input) 30%, transparent)}}:is(.\*\:data-\[slot\=input-group\]\:bg-input\/30>*)[data-slot=input-group]{background-color:var(--input)}@supports (color:color-mix(in lab, red, red)){:is(.\*\:data-\[slot\=input-group\]\:bg-input\/30>*)[data-slot=input-group]{background-color:color-mix(in oklab, var(--input) 30%, transparent)}}:is(.\*\:data-\[slot\=input-group\]\:shadow-none>*)[data-slot=input-group]{--tw-shadow:0 0 #0000;box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}:is(.\*\*\:data-\[slot\=navigation-menu-link\]\:focus\:ring-0 *)[data-slot=navigation-menu-link]:focus{--tw-ring-shadow:var(--tw-ring-inset,) 0 0 0 calc(0px + var(--tw-ring-offset-width)) var(--tw-ring-color,currentcolor);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}:is(.\*\*\:data-\[slot\=navigation-menu-link\]\:focus\:outline-none *)[data-slot=navigation-menu-link]:focus{--tw-outline-style:none;outline-style:none}:is(.group-data-\[orientation\=vertical\]\/attachment\:\*\:data-\[slot\=spinner\]\:size-6\!:is(:where(.group\/attachment)[data-orientation=vertical] *)>*)[data-slot=spinner]{width:calc(var(--spacing) * 6)!important;height:calc(var(--spacing) * 6)!important}.data-\[spacing\=0\]\:rounded-none[data-spacing="0"]{border-radius:0}.data-\[spacing\=0\]\:shadow-none[data-spacing="0"]{--tw-shadow:0 0 #0000;box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.data-\[spacing\=0\]\:first\:rounded-s-md[data-spacing="0"]:first-child{border-start-start-radius:var(--radius-control);border-end-start-radius:var(--radius-control)}.data-\[spacing\=0\]\:last\:rounded-e-md[data-spacing="0"]:last-child{border-start-end-radius:var(--radius-control);border-end-end-radius:var(--radius-control)}.data-\[state\=active\]\:bg-accent\/30[data-state=active]{background-color:var(--accent)}@supports (color:color-mix(in lab, red, red)){.data-\[state\=active\]\:bg-accent\/30[data-state=active]{background-color:color-mix(in oklab, var(--accent) 30%, transparent)}}.data-\[state\=active\]\:bg-background[data-state=active]{background-color:var(--background)}.data-\[state\=active\]\:text-foreground[data-state=active]{color:var(--foreground)}.group-data-\[variant\=default\]\/tabs-list\:data-\[state\=active\]\:shadow-sm:is(:where(.group\/tabs-list)[data-variant=default] *)[data-state=active]{--tw-shadow:var(--elevation-2);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.group-data-\[variant\=line\]\/tabs-list\:data-\[state\=active\]\:bg-transparent:is(:where(.group\/tabs-list)[data-variant=line] *)[data-state=active]{background-color:#0000}.group-data-\[variant\=line\]\/tabs-list\:data-\[state\=active\]\:shadow-none:is(:where(.group\/tabs-list)[data-variant=line] *)[data-state=active]{--tw-shadow:0 0 #0000;box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.group-data-\[variant\=line\]\/tabs-list\:data-\[state\=active\]\:after\:opacity-100:is(:where(.group\/tabs-list)[data-variant=line] *)[data-state=active]:after{content:var(--tw-content);opacity:1}.data-\[state\=closed\]\:duration-300[data-state=closed]{--tw-duration:.3s;transition-duration:.3s}.data-\[state\=error\]\:border-destructive\/30[data-state=error]{border-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.data-\[state\=error\]\:border-destructive\/30[data-state=error]{border-color:color-mix(in oklab, var(--destructive) 30%, transparent)}}.data-\[state\=idle\]\:border-dashed[data-state=idle]{--tw-border-style:dashed;border-style:dashed}.data-\[state\=open\]\:bg-accent[data-state=open],.data-\[state\=open\]\:bg-accent\/50[data-state=open]{background-color:var(--accent)}@supports (color:color-mix(in lab, red, red)){.data-\[state\=open\]\:bg-accent\/50[data-state=open]{background-color:color-mix(in oklab, var(--accent) 50%, transparent)}}.data-\[state\=open\]\:text-accent-foreground[data-state=open]{color:var(--accent-foreground)}.data-\[state\=open\]\:text-muted-foreground[data-state=open]{color:var(--muted-foreground)}.data-\[state\=open\]\:opacity-100[data-state=open]{opacity:1}.data-\[state\=open\]\:duration-500[data-state=open]{--tw-duration:.5s;transition-duration:.5s}@media (hover:hover){.data-\[state\=open\]\:hover\:bg-accent[data-state=open]:hover{background-color:var(--accent)}.data-\[state\=open\]\:hover\:bg-sidebar-accent[data-state=open]:hover{background-color:var(--sidebar-accent)}.data-\[state\=open\]\:hover\:text-sidebar-accent-foreground[data-state=open]:hover{color:var(--sidebar-accent-foreground)}}.data-\[state\=open\]\:focus\:bg-accent[data-state=open]:focus{background-color:var(--accent)}.data-\[state\=selected\]\:bg-muted[data-state=selected]{background-color:var(--muted)}.data-\[status\=error\]\:border-destructive[data-status=error]{border-color:var(--destructive)}.data-\[status\=error\]\:text-destructive[data-status=error]{color:var(--destructive)}.data-\[uploading\=true\]\:pointer-events-none[data-uploading=true]{pointer-events:none}.data-\[uploading\=true\]\:opacity-60[data-uploading=true]{opacity:.6}.data-\[variant\=destructive\]\:text-destructive[data-variant=destructive]{color:var(--destructive)}.data-\[variant\=destructive\]\:focus\:bg-destructive\/10[data-variant=destructive]:focus{background-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.data-\[variant\=destructive\]\:focus\:bg-destructive\/10[data-variant=destructive]:focus{background-color:color-mix(in oklab, var(--destructive) 10%, transparent)}}.data-\[variant\=destructive\]\:focus\:text-destructive[data-variant=destructive]:focus{color:var(--destructive)}.data-\[variant\=ghost\]\:max-w-full[data-variant=ghost]{max-width:100%}.data-\[variant\=label\]\:text-sm[data-variant=label]{font-size:var(--text-sm);line-height:var(--tw-leading,var(--text-sm--line-height))}.data-\[variant\=legend\]\:text-base[data-variant=legend]{font-size:var(--text-base);line-height:var(--tw-leading,var(--text-base--line-height))}.data-\[variant\=line\]\:rounded-none[data-variant=line]{border-radius:0}.data-\[spacing\=0\]\:data-\[variant\=outline\]\:border-s-0[data-spacing="0"][data-variant=outline]{border-inline-start-style:var(--tw-border-style);border-inline-start-width:0}.data-\[spacing\=0\]\:data-\[variant\=outline\]\:first\:border-s[data-spacing="0"][data-variant=outline]:first-child{border-inline-start-style:var(--tw-border-style);border-inline-start-width:1px}.data-\[spacing\=default\]\:data-\[variant\=outline\]\:shadow-xs[data-spacing=default][data-variant=outline]{--tw-shadow:var(--elevation-1);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.nth-last-2\:-mt-1:nth-last-child(2){margin-top:calc(var(--spacing) * -1)}@media (min-width:40rem){.sm\:col-span-1{grid-column:span 1/span 1}.sm\:col-span-2{grid-column:span 2/span 2}.sm\:col-span-3{grid-column:span 3/span 3}.sm\:col-span-4{grid-column:span 4/span 4}.sm\:block{display:block}.sm\:flex{display:flex}.sm\:max-w-2xl{max-width:var(--container-2xl)}.sm\:max-w-3xl{max-width:var(--container-3xl)}.sm\:max-w-5xl{max-width:var(--container-5xl)}.sm\:max-w-\[480px\]{max-width:480px}.sm\:max-w-\[760px\]{max-width:760px}.sm\:max-w-\[820px\]{max-width:820px}.sm\:max-w-lg{max-width:var(--container-lg)}.sm\:max-w-md{max-width:var(--container-md)}.sm\:max-w-sm{max-width:var(--container-sm)}.sm\:max-w-xl{max-width:var(--container-xl)}.sm\:grid-cols-2{grid-template-columns:repeat(2,minmax(0,1fr))}.sm\:grid-cols-3{grid-template-columns:repeat(3,minmax(0,1fr))}.sm\:grid-cols-4{grid-template-columns:repeat(4,minmax(0,1fr))}.sm\:grid-cols-\[\.6fr_1fr_auto\]{grid-template-columns:.6fr 1fr auto}.sm\:grid-cols-\[1fr_1\.2fr_auto\]{grid-template-columns:1fr 1.2fr auto}.sm\:grid-cols-\[1fr_1fr_auto\]{grid-template-columns:1fr 1fr auto}.sm\:grid-cols-\[1fr_8rem\]{grid-template-columns:1fr 8rem}.sm\:grid-cols-\[1fr_auto\]{grid-template-columns:1fr auto}.sm\:grid-cols-\[1fr_auto_auto\]{grid-template-columns:1fr auto auto}.sm\:grid-cols-\[auto_1fr_auto\]{grid-template-columns:auto 1fr auto}.sm\:grid-cols-\[minmax\(10rem\,1fr\)_auto\]{grid-template-columns:minmax(10rem,1fr) auto}.sm\:grid-cols-\[minmax\(14rem\,1fr\)_12rem_12rem\]{grid-template-columns:minmax(14rem,1fr) 12rem 12rem}.sm\:flex-row{flex-direction:row}.sm\:items-center{align-items:center}.sm\:items-end{align-items:flex-end}.sm\:items-start{align-items:flex-start}.sm\:justify-between{justify-content:space-between}.sm\:justify-end{justify-content:flex-end}.sm\:gap-2\.5{gap:calc(var(--spacing) * 2.5)}.sm\:gap-4{gap:calc(var(--spacing) * 4)}.sm\:p-6{padding:calc(var(--spacing) * 6)}.sm\:px-6{padding-inline:calc(var(--spacing) * 6)}.sm\:px-9{padding-inline:calc(var(--spacing) * 9)}.sm\:px-10{padding-inline:calc(var(--spacing) * 10)}.sm\:ps-2\.5{padding-inline-start:calc(var(--spacing) * 2.5)}.sm\:pe-2\.5{padding-inline-end:calc(var(--spacing) * 2.5)}.sm\:pt-6{padding-top:calc(var(--spacing) * 6)}.sm\:text-left{text-align:left}.sm\:text-right{text-align:right}.sm\:text-3xl{font-size:var(--text-3xl);line-height:var(--tw-leading,var(--text-3xl--line-height))}.sm\:text-5xl{font-size:var(--text-5xl);line-height:var(--tw-leading,var(--text-5xl--line-height))}.sm\:group-data-\[size\=default\]\/alert-dialog-content\:row-span-2:is(:where(.group\/alert-dialog-content)[data-size=default] *){grid-row:span 2/span 2}.sm\:group-data-\[size\=default\]\/alert-dialog-content\:place-items-start:is(:where(.group\/alert-dialog-content)[data-size=default] *){place-items:start}.sm\:group-data-\[size\=default\]\/alert-dialog-content\:text-left:is(:where(.group\/alert-dialog-content)[data-size=default] *){text-align:left}.sm\:group-data-\[size\=default\]\/alert-dialog-content\:group-has-data-\[slot\=alert-dialog-media\]\/alert-dialog-content\:col-start-2:is(:where(.group\/alert-dialog-content)[data-size=default] *):is(:where(.group\/alert-dialog-content):has([data-slot=alert-dialog-media]) *){grid-column-start:2}.sm\:group-data-\[size\=default\]\/alert-dialog-content\:has-data-\[slot\=alert-dialog-media\]\:grid-rows-\[auto_1fr\]:is(:where(.group\/alert-dialog-content)[data-size=default] *):has([data-slot=alert-dialog-media]){grid-template-rows:auto 1fr}.data-\[size\=default\]\:sm\:max-w-lg[data-size=default]{max-width:var(--container-lg)}}@media (min-width:48rem){.md\:col-span-2{grid-column:span 2/span 2}.md\:block{display:block}.md\:flex{display:flex}.md\:hidden{display:none}.md\:inline-flex{display:inline-flex}.md\:w-auto{width:auto}.md\:grid-cols-2{grid-template-columns:repeat(2,minmax(0,1fr))}.md\:grid-cols-4{grid-template-columns:repeat(4,minmax(0,1fr))}.md\:grid-cols-\[\.7fr_1fr_1fr_\.7fr_auto\]{grid-template-columns:.7fr 1fr 1fr .7fr auto}.md\:grid-cols-\[1fr_\.6fr_\.8fr_\.7fr_auto\]{grid-template-columns:1fr .6fr .8fr .7fr auto}.md\:grid-cols-\[1fr_\.8fr_\.7fr_1fr_auto\]{grid-template-columns:1fr .8fr .7fr 1fr auto}.md\:grid-cols-\[1fr_0\.9fr_0\.8fr_auto\]{grid-template-columns:1fr .9fr .8fr auto}.md\:grid-cols-\[1fr_1\.2fr\]{grid-template-columns:1fr 1.2fr}.md\:grid-cols-\[1fr_1\.5fr_auto_auto_auto\]{grid-template-columns:1fr 1.5fr auto auto auto}.md\:grid-cols-\[1fr_1fr_\.7fr_\.7fr_auto\]{grid-template-columns:1fr 1fr .7fr .7fr auto}.md\:grid-cols-\[1fr_1fr_0\.7fr_1fr_auto_auto\]{grid-template-columns:1fr 1fr .7fr 1fr auto auto}.md\:grid-cols-\[minmax\(12rem\,1fr\)_8rem_6rem_auto\]{grid-template-columns:minmax(12rem,1fr) 8rem 6rem auto}.md\:flex-row{flex-direction:row}.md\:items-center{align-items:center}.md\:items-end{align-items:flex-end}.md\:justify-between{justify-content:space-between}.md\:gap-1\.5{gap:calc(var(--spacing) * 1.5)}.md\:p-12{padding:calc(var(--spacing) * 12)}.md\:text-start{text-align:start}.md\:opacity-0{opacity:0}.md\:peer-data-\[variant\=inset\]\:m-2:is(:where(.peer)[data-variant=inset]~*){margin:calc(var(--spacing) * 2)}.md\:peer-data-\[variant\=inset\]\:ms-0:is(:where(.peer)[data-variant=inset]~*){margin-inline-start:0}.md\:peer-data-\[variant\=inset\]\:rounded-xl:is(:where(.peer)[data-variant=inset]~*){border-radius:calc(var(--radius) + 4px)}.md\:peer-data-\[variant\=inset\]\:shadow-sm:is(:where(.peer)[data-variant=inset]~*){--tw-shadow:var(--elevation-2);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.md\:peer-data-\[variant\=inset\]\:peer-data-\[state\=collapsed\]\:ms-2:is(:where(.peer)[data-variant=inset]~*):is(:where(.peer)[data-state=collapsed]~*){margin-inline-start:calc(var(--spacing) * 2)}.md\:after\:hidden:after{content:var(--tw-content);display:none}}@media (min-width:64rem){.lg\:col-span-1{grid-column:span 1/span 1}.lg\:col-span-2{grid-column:span 2/span 2}.lg\:col-span-3{grid-column:span 3/span 3}.lg\:col-span-4{grid-column:span 4/span 4}.lg\:col-span-5{grid-column:span 5/span 5}.lg\:block{display:block}.lg\:flex{display:flex}.lg\:h-full{height:100%}.lg\:min-h-0{min-height:0}.lg\:w-96{width:calc(var(--spacing) * 96)}.lg\:max-w-3xl{max-width:var(--container-3xl)}.lg\:flex-1{flex:1}.lg\:grid-cols-2{grid-template-columns:repeat(2,minmax(0,1fr))}.lg\:grid-cols-3{grid-template-columns:repeat(3,minmax(0,1fr))}.lg\:grid-cols-4{grid-template-columns:repeat(4,minmax(0,1fr))}.lg\:grid-cols-\[\.8fr_1\.2fr\]{grid-template-columns:.8fr 1.2fr}.lg\:grid-cols-\[\.65fr_1\.35fr\]{grid-template-columns:.65fr 1.35fr}.lg\:grid-cols-\[1fr_\.72fr\]{grid-template-columns:1fr .72fr}.lg\:grid-cols-\[1fr_0\.9fr_0\.8fr_1fr_0\.8fr_auto_auto_auto\]{grid-template-columns:1fr .9fr .8fr 1fr .8fr auto auto auto}.lg\:grid-cols-\[1fr_1fr_1fr_auto\]{grid-template-columns:1fr 1fr 1fr auto}.lg\:grid-cols-\[1fr_1fr_auto\]{grid-template-columns:1fr 1fr auto}.lg\:grid-cols-\[4fr_8fr\]{grid-template-columns:4fr 8fr}.lg\:grid-cols-\[5fr_7fr\]{grid-template-columns:5fr 7fr}.lg\:grid-cols-\[auto_minmax\(14rem\,1fr\)_minmax\(16rem\,1fr\)_auto\]{grid-template-columns:auto minmax(14rem,1fr) minmax(16rem,1fr) auto}.lg\:grid-cols-\[minmax\(0\,0\.8fr\)_minmax\(0\,1\.2fr\)\]{grid-template-columns:minmax(0,.8fr) minmax(0,1.2fr)}.lg\:grid-cols-\[minmax\(12rem\,1fr\)_5rem_8rem\]{grid-template-columns:minmax(12rem,1fr) 5rem 8rem}.lg\:flex-col{flex-direction:column}.lg\:flex-row{flex-direction:row}.lg\:items-center{align-items:center}.lg\:items-end{align-items:flex-end}.lg\:overflow-hidden{overflow:hidden}.lg\:overflow-y-auto{overflow-y:auto}.lg\:border-t-0{border-top-style:var(--tw-border-style);border-top-width:0}.lg\:border-l{border-left-style:var(--tw-border-style);border-left-width:1px}.lg\:px-12{padding-inline:calc(var(--spacing) * 12)}.lg\:py-12{padding-block:calc(var(--spacing) * 12)}}@media (min-width:80rem){.xl\:col-span-1{grid-column:span 1/span 1}.xl\:col-span-2{grid-column:span 2/span 2}.xl\:grid-cols-2{grid-template-columns:repeat(2,minmax(0,1fr))}.xl\:grid-cols-3{grid-template-columns:repeat(3,minmax(0,1fr))}.xl\:grid-cols-4{grid-template-columns:repeat(4,minmax(0,1fr))}.xl\:grid-cols-5{grid-template-columns:repeat(5,minmax(0,1fr))}.xl\:grid-cols-\[1\.1fr_\.9fr\]{grid-template-columns:1.1fr .9fr}.xl\:grid-cols-\[1fr_1fr\]{grid-template-columns:1fr 1fr}}@container card-header (min-width:28rem){.\@md\/card-header\:flex{display:flex}}@container field-group (min-width:28rem){.\@md\/field-group\:flex-row{flex-direction:row}.\@md\/field-group\:items-center{align-items:center}.\@md\/field-group\:has-\[\>\[data-slot\=field-content\]\]\:items-start:has(>[data-slot=field-content]){align-items:flex-start}}.rtl\:right-auto:where(:dir(rtl),[dir=rtl],[dir=rtl] *){right:auto}.rtl\:left-2:where(:dir(rtl),[dir=rtl],[dir=rtl] *){left:calc(var(--spacing) * 2)}.rtl\:-translate-x-px:where(:dir(rtl),[dir=rtl],[dir=rtl] *){--tw-translate-x:-1px;translate:var(--tw-translate-x) var(--tw-translate-y)}.rtl\:translate-x-1\/2:where(:dir(rtl),[dir=rtl],[dir=rtl] *){--tw-translate-x:calc(1 / 2 * 100%);translate:var(--tw-translate-x) var(--tw-translate-y)}.rtl\:translate-x-px:where(:dir(rtl),[dir=rtl],[dir=rtl] *){--tw-translate-x:1px;translate:var(--tw-translate-x) var(--tw-translate-y)}.rtl\:rotate-180:where(:dir(rtl),[dir=rtl],[dir=rtl] *){rotate:180deg}.dark\:bg-destructive\/60:where(.dark,.dark *){background-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.dark\:bg-destructive\/60:where(.dark,.dark *){background-color:color-mix(in oklab, var(--destructive) 60%, transparent)}}.dark\:bg-input\/30:where(.dark,.dark *){background-color:var(--input)}@supports (color:color-mix(in lab, red, red)){.dark\:bg-input\/30:where(.dark,.dark *){background-color:color-mix(in oklab, var(--input) 30%, transparent)}}.dark\:bg-transparent:where(.dark,.dark *){background-color:#0000}.dark\:text-muted-foreground:where(.dark,.dark *){color:var(--muted-foreground)}.dark\:not-checked\:bg-input\/80:where(.dark,.dark *):not(:checked){background-color:var(--input)}@supports (color:color-mix(in lab, red, red)){.dark\:not-checked\:bg-input\/80:where(.dark,.dark *):not(:checked){background-color:color-mix(in oklab, var(--input) 80%, transparent)}}.dark\:checked\:bg-primary:where(.dark,.dark *):checked{background-color:var(--primary)}@media (hover:hover){.dark\:hover\:bg-input\/50:where(.dark,.dark *):hover{background-color:var(--input)}@supports (color:color-mix(in lab, red, red)){.dark\:hover\:bg-input\/50:where(.dark,.dark *):hover{background-color:color-mix(in oklab, var(--input) 50%, transparent)}}.dark\:hover\:text-foreground:where(.dark,.dark *):hover{color:var(--foreground)}}.dark\:focus-visible\:ring-destructive\/40:where(.dark,.dark *):focus-visible{--tw-ring-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.dark\:focus-visible\:ring-destructive\/40:where(.dark,.dark *):focus-visible{--tw-ring-color:color-mix(in oklab, var(--destructive) 40%, transparent)}}.dark\:has-aria-invalid\:border-destructive\/50:where(.dark,.dark *):has([aria-invalid=true]){border-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.dark\:has-aria-invalid\:border-destructive\/50:where(.dark,.dark *):has([aria-invalid=true]){border-color:color-mix(in oklab, var(--destructive) 50%, transparent)}}.dark\:has-aria-invalid\:ring-destructive\/40:where(.dark,.dark *):has([aria-invalid=true]){--tw-ring-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.dark\:has-aria-invalid\:ring-destructive\/40:where(.dark,.dark *):has([aria-invalid=true]){--tw-ring-color:color-mix(in oklab, var(--destructive) 40%, transparent)}}.dark\:has-\[\:checked\]\:bg-primary\/10:where(.dark,.dark *):has(:checked){background-color:var(--primary)}@supports (color:color-mix(in lab, red, red)){.dark\:has-\[\:checked\]\:bg-primary\/10:where(.dark,.dark *):has(:checked){background-color:color-mix(in oklab, var(--primary) 10%, transparent)}}.dark\:has-\[\[data-slot\]\[aria-invalid\=true\]\]\:ring-destructive\/40:where(.dark,.dark *):has([data-slot][aria-invalid=true]){--tw-ring-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.dark\:has-\[\[data-slot\]\[aria-invalid\=true\]\]\:ring-destructive\/40:where(.dark,.dark *):has([data-slot][aria-invalid=true]){--tw-ring-color:color-mix(in oklab, var(--destructive) 40%, transparent)}}.dark\:aria-invalid\:ring-destructive\/40:where(.dark,.dark *)[aria-invalid=true]{--tw-ring-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.dark\:aria-invalid\:ring-destructive\/40:where(.dark,.dark *)[aria-invalid=true]{--tw-ring-color:color-mix(in oklab, var(--destructive) 40%, transparent)}}.dark\:focus-visible\:aria-invalid\:ring-destructive\/40:where(.dark,.dark *):focus-visible[aria-invalid=true]{--tw-ring-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.dark\:focus-visible\:aria-invalid\:ring-destructive\/40:where(.dark,.dark *):focus-visible[aria-invalid=true]{--tw-ring-color:color-mix(in oklab, var(--destructive) 40%, transparent)}}:is(.dark\:\*\:data-\[slot\=bubble-content\]\:bg-\[oklch\(from_var\(--primary\)_0\.3_calc\(c\*0\.4\)_h\)\]:where(.dark,.dark *)>*)[data-slot=bubble-content]{background-color:oklch(from var(--primary) .3 calc(c * .4) h)}:is(.dark\:\*\:data-\[slot\=bubble-content\]\:bg-destructive\/20:where(.dark,.dark *)>*)[data-slot=bubble-content]{background-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){:is(.dark\:\*\:data-\[slot\=bubble-content\]\:bg-destructive\/20:where(.dark,.dark *)>*)[data-slot=bubble-content]{background-color:color-mix(in oklab, var(--destructive) 20%, transparent)}}.dark\:data-\[state\=active\]\:border-input:where(.dark,.dark *)[data-state=active]{border-color:var(--input)}.dark\:data-\[state\=active\]\:bg-input\/30:where(.dark,.dark *)[data-state=active]{background-color:var(--input)}@supports (color:color-mix(in lab, red, red)){.dark\:data-\[state\=active\]\:bg-input\/30:where(.dark,.dark *)[data-state=active]{background-color:color-mix(in oklab, var(--input) 30%, transparent)}}.dark\:data-\[state\=active\]\:text-foreground:where(.dark,.dark *)[data-state=active]{color:var(--foreground)}.dark\:group-data-\[variant\=line\]\/tabs-list\:data-\[state\=active\]\:border-transparent:where(.dark,.dark *):is(:where(.group\/tabs-list)[data-variant=line] *)[data-state=active]{border-color:#0000}.dark\:group-data-\[variant\=line\]\/tabs-list\:data-\[state\=active\]\:bg-transparent:where(.dark,.dark *):is(:where(.group\/tabs-list)[data-variant=line] *)[data-state=active]{background-color:#0000}.dark\:data-\[variant\=destructive\]\:focus\:bg-destructive\/20:where(.dark,.dark *)[data-variant=destructive]:focus{background-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.dark\:data-\[variant\=destructive\]\:focus\:bg-destructive\/20:where(.dark,.dark *)[data-variant=destructive]:focus{background-color:color-mix(in oklab, var(--destructive) 20%, transparent)}}@media (pointer:coarse){.pointer-coarse\:px-3{padding-inline:calc(var(--spacing) * 3)}.pointer-coarse\:py-2{padding-block:calc(var(--spacing) * 2)}.pointer-coarse\:text-sm{font-size:var(--text-sm);line-height:var(--tw-leading,var(--text-sm--line-height))}}.\[\&_\.recharts-cartesian-axis-tick_text\]\:fill-muted-foreground .recharts-cartesian-axis-tick text{fill:var(--muted-foreground)}.\[\&_\.recharts-cartesian-grid_line\[stroke\=\'\#ccc\'\]\]\:stroke-border\/50 .recharts-cartesian-grid line[stroke=\#ccc]{stroke:var(--border)}@supports (color:color-mix(in lab, red, red)){.\[\&_\.recharts-cartesian-grid_line\[stroke\=\'\#ccc\'\]\]\:stroke-border\/50 .recharts-cartesian-grid line[stroke=\#ccc]{stroke:color-mix(in oklab, var(--border) 50%, transparent)}}.\[\&_\.recharts-curve\.recharts-tooltip-cursor\]\:stroke-border .recharts-curve.recharts-tooltip-cursor{stroke:var(--border)}.\[\&_\.recharts-dot\[stroke\=\'\#fff\'\]\]\:stroke-transparent .recharts-dot[stroke=\#fff]{stroke:#0000}.\[\&_\.recharts-layer\]\:outline-hidden .recharts-layer{--tw-outline-style:none;outline-style:none}@media (forced-colors:active){.\[\&_\.recharts-layer\]\:outline-hidden .recharts-layer{outline-offset:2px;outline:2px solid #0000}}.\[\&_\.recharts-polar-grid_\[stroke\=\'\#ccc\'\]\]\:stroke-border .recharts-polar-grid [stroke=\#ccc]{stroke:var(--border)}.\[\&_\.recharts-radial-bar-background-sector\]\:fill-muted .recharts-radial-bar-background-sector,.\[\&_\.recharts-rectangle\.recharts-tooltip-cursor\]\:fill-muted .recharts-rectangle.recharts-tooltip-cursor{fill:var(--muted)}.\[\&_\.recharts-reference-line_\[stroke\=\'\#ccc\'\]\]\:stroke-border .recharts-reference-line [stroke=\#ccc]{stroke:var(--border)}.\[\&_\.recharts-sector\]\:outline-hidden .recharts-sector{--tw-outline-style:none;outline-style:none}@media (forced-colors:active){.\[\&_\.recharts-sector\]\:outline-hidden .recharts-sector{outline-offset:2px;outline:2px solid #0000}}.\[\&_\.recharts-sector\[stroke\=\'\#fff\'\]\]\:stroke-transparent .recharts-sector[stroke=\#fff]{stroke:#0000}.\[\&_\.recharts-surface\]\:outline-hidden .recharts-surface{--tw-outline-style:none;outline-style:none}@media (forced-colors:active){.\[\&_\.recharts-surface\]\:outline-hidden .recharts-surface{outline-offset:2px;outline:2px solid #0000}}.\[\&_\[cmdk-group-heading\]\]\:px-2 [cmdk-group-heading]{padding-inline:calc(var(--spacing) * 2)}.\[\&_\[cmdk-group-heading\]\]\:py-1\.5 [cmdk-group-heading]{padding-block:calc(var(--spacing) * 1.5)}.\[\&_\[cmdk-group-heading\]\]\:text-xs [cmdk-group-heading]{font-size:var(--text-xs);line-height:var(--tw-leading,var(--text-xs--line-height))}.\[\&_\[cmdk-group-heading\]\]\:font-medium [cmdk-group-heading]{--tw-font-weight:var(--font-weight-medium);font-weight:var(--font-weight-medium)}.\[\&_\[cmdk-group-heading\]\]\:text-muted-foreground [cmdk-group-heading]{color:var(--muted-foreground)}.\[\&_\[data-chart-tooltip-indicator\]\]\:hidden [data-chart-tooltip-indicator],.\[\&_\[data-chart-tooltip-label\]\]\:hidden [data-chart-tooltip-label]{display:none}.\[\&_img\]\:size-full img{width:100%;height:100%}.\[\&_img\]\:object-cover img{object-fit:cover}.\[\&_p\]\:leading-relaxed p{--tw-leading:var(--leading-relaxed);line-height:var(--leading-relaxed)}.\[\&_svg\]\:pointer-events-none svg{pointer-events:none}.\[\&_svg\]\:size-3 svg{width:calc(var(--spacing) * 3);height:calc(var(--spacing) * 3)}.\[\&_svg\]\:size-3\.5 svg{width:calc(var(--spacing) * 3.5);height:calc(var(--spacing) * 3.5)}.\[\&_svg\]\:size-4 svg{width:calc(var(--spacing) * 4);height:calc(var(--spacing) * 4)}.\[\&_svg\]\:size-5 svg{width:calc(var(--spacing) * 5);height:calc(var(--spacing) * 5)}.\[\&_svg\]\:size-7 svg{width:calc(var(--spacing) * 7);height:calc(var(--spacing) * 7)}.\[\&_svg\]\:size-8 svg{width:calc(var(--spacing) * 8);height:calc(var(--spacing) * 8)}.\[\&_svg\]\:shrink-0 svg{flex-shrink:0}.data-\[direction\=start\]\:\[\&_svg\]\:rotate-180[data-direction=start] svg,.rtl\:data-\[orientation\=horizontal\]\:\[\&_svg\]\:rotate-180:where(:dir(rtl),[dir=rtl],[dir=rtl] *)[data-orientation=horizontal] svg{rotate:180deg}.\[\&_svg\:not\(\[class\*\=\'size-\'\]\)\]\:size-3 svg:not([class*=size-]){width:calc(var(--spacing) * 3);height:calc(var(--spacing) * 3)}.\[\&_svg\:not\(\[class\*\=\'size-\'\]\)\]\:size-4 svg:not([class*=size-]){width:calc(var(--spacing) * 4);height:calc(var(--spacing) * 4)}.group-data-\[orientation\=vertical\]\/attachment\:\[\&_svg\:not\(\[class\*\=\'size-\'\]\)\]\:size-6:is(:where(.group\/attachment)[data-orientation=vertical] *) svg:not([class*=size-]){width:calc(var(--spacing) * 6);height:calc(var(--spacing) * 6)}.group-data-\[size\=xs\]\/attachment\:\[\&_svg\:not\(\[class\*\=\'size-\'\]\)\]\:size-3\.5:is(:where(.group\/attachment)[data-size=xs] *) svg:not([class*=size-]){width:calc(var(--spacing) * 3.5);height:calc(var(--spacing) * 3.5)}.\[\&_svg\:not\(\[class\*\=\'text-\'\]\)\]\:text-muted-foreground svg:not([class*=text-]){color:var(--muted-foreground)}.\[\&_tr\]\:border-b tr{border-bottom-style:var(--tw-border-style);border-bottom-width:1px}.\[\&_tr\:last-child\]\:border-0 tr:last-child{border-style:var(--tw-border-style);border-width:0}.\[\&\+\[data-slot\=item-content\]\]\:flex-none+[data-slot=item-content]{flex:none}.\[\&\.up-current\]\:bg-accent\/50.up-current{background-color:var(--accent)}@supports (color:color-mix(in lab, red, red)){.\[\&\.up-current\]\:bg-accent\/50.up-current{background-color:color-mix(in oklab, var(--accent) 50%, transparent)}}.\[\&\.up-current\]\:bg-sidebar-accent.up-current{background-color:var(--sidebar-accent)}.\[\&\.up-current\]\:font-medium.up-current{--tw-font-weight:var(--font-weight-medium);font-weight:var(--font-weight-medium)}.\[\&\.up-current\]\:text-accent-foreground.up-current{color:var(--accent-foreground)}.\[\&\.up-current\]\:text-sidebar-accent-foreground.up-current{color:var(--sidebar-accent-foreground)}@media (hover:hover){.\[\&\.up-current\]\:hover\:bg-accent.up-current:hover{background-color:var(--accent)}}.\[\&\.up-current\]\:focus\:bg-accent.up-current:focus{background-color:var(--accent)}.\[\&\:\:-webkit-calendar-picker-indicator\]\:hidden::-webkit-calendar-picker-indicator{display:none}.\[\&\:has\(\[role\=checkbox\]\)\]\:pe-0:has([role=checkbox]){padding-inline-end:0}.\[\.border-b\]\:pb-\(--card-spacing\).border-b{padding-bottom:var(--card-spacing)}.\[\.border-b\]\:pb-3.border-b{padding-bottom:calc(var(--spacing) * 3)}.\[\.border-t\]\:pt-\(--card-spacing\).border-t{padding-top:var(--card-spacing)}.\[\.border-t\]\:pt-3.border-t{padding-top:calc(var(--spacing) * 3)}.\[a\]\:underline:is(a){text-decoration-line:underline}.\[a\]\:underline-offset-3:is(a){text-underline-offset:3px}.\[a\]\:transition-colors:is(a){transition-property:color,background-color,border-color,outline-color,text-decoration-color,fill,stroke,--tw-gradient-from,--tw-gradient-via,--tw-gradient-to;transition-timing-function:var(--tw-ease,var(--default-transition-timing-function));transition-duration:var(--tw-duration,var(--duration-ui))}:is(.\*\:\[a\]\:underline>*):is(a){text-decoration-line:underline}:is(.\*\:\[a\]\:underline-offset-3>*):is(a){text-underline-offset:3px}@media (hover:hover){.\[a\]\:hover\:bg-accent\/50:is(a):hover{background-color:var(--accent)}@supports (color:color-mix(in lab, red, red)){.\[a\]\:hover\:bg-accent\/50:is(a):hover{background-color:color-mix(in oklab, var(--accent) 50%, transparent)}}.\[a\]\:hover\:text-foreground:is(a):hover,:is(.\*\:\[a\]\:hover\:text-foreground>*):is(a):hover{color:var(--foreground)}}.\[button\]\:text-start:is(button){text-align:start}.\[button\,a\]\:transition-colors:is(button,a){transition-property:color,background-color,border-color,outline-color,text-decoration-color,fill,stroke,--tw-gradient-from,--tw-gradient-via,--tw-gradient-to;transition-timing-function:var(--tw-ease,var(--default-transition-timing-function));transition-duration:var(--tw-duration,var(--duration-ui))}.\[button\,a\]\:outline-none:is(button,a){--tw-outline-style:none;outline-style:none}.\[button\,a\]\:focus-visible\:border-ring:is(button,a):focus-visible{border-color:var(--ring)}.\[button\,a\]\:focus-visible\:ring-3:is(button,a):focus-visible{--tw-ring-shadow:var(--tw-ring-inset,) 0 0 0 calc(3px + var(--tw-ring-offset-width)) var(--tw-ring-color,currentcolor);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.\[button\,a\]\:focus-visible\:ring-ring\/50:is(button,a):focus-visible{--tw-ring-color:var(--ring)}@supports (color:color-mix(in lab, red, red)){.\[button\,a\]\:focus-visible\:ring-ring\/50:is(button,a):focus-visible{--tw-ring-color:color-mix(in oklab, var(--ring) 50%, transparent)}}:is(.\*\:\[img\]\:aspect-square>*):is(img){aspect-ratio:1}:is(.\*\:\[img\]\:w-full>*):is(img){width:100%}:is(.\*\:\[img\]\:object-cover>*):is(img){object-fit:cover}:is(.data-\[variant\=destructive\]\:\*\:\[svg\]\:text-destructive\![data-variant=destructive]>*):is(svg){color:var(--destructive)!important}:is(.\*\:\[svg\:not\(\[class\*\=\'size-\'\]\)\]\:size-8>*):is(svg:not([class*=size-])){width:calc(var(--spacing) * 8);height:calc(var(--spacing) * 8)}.\[\&\:not\(\:popover-open\)\]\:hidden:not(:popover-open){display:none}.\[\&\>\*\]\:focus-visible\:relative>:focus-visible{position:relative}.\[\&\>\*\]\:focus-visible\:z-10>:focus-visible{z-index:10}.\[\&\>\*\]\:data-\[slot\=field\]\:p-4>[data-slot=field]{padding:calc(var(--spacing) * 4)}.\[\&\>\*\:not\(\:first-child\)\]\:rounded-s-none>:not(:first-child){border-start-start-radius:0;border-end-start-radius:0}.\[\&\>\*\:not\(\:first-child\)\]\:rounded-t-none>:not(:first-child){border-top-left-radius:0;border-top-right-radius:0}.\[\&\>\*\:not\(\:first-child\)\]\:border-s-0>:not(:first-child){border-inline-start-style:var(--tw-border-style);border-inline-start-width:0}.\[\&\>\*\:not\(\:first-child\)\]\:border-t-0>:not(:first-child){border-top-style:var(--tw-border-style);border-top-width:0}.\[\&\>\*\:not\(\:last-child\)\]\:rounded-e-none>:not(:last-child){border-start-end-radius:0;border-end-end-radius:0}.\[\&\>\*\:not\(\:last-child\)\]\:rounded-b-none>:not(:last-child){border-bottom-right-radius:0;border-bottom-left-radius:0}.\[\&\>\*\:not\(\[popover\]\)\]\:w-full>:not([popover]){width:100%}@container field-group (min-width:28rem){.\@md\/field-group\:\[\&\>\*\:not\(\[popover\]\)\]\:w-auto>:not([popover]){width:auto}}.\[\&\>\.sr-only\]\:w-auto>.sr-only{width:auto}.\[\&\>\[data-slot\=bubble-content\]\:is\(button\,a\)\:hover\]\:bg-\[color-mix\(in_oklch\,var\(--muted\)\,var\(--foreground\)_5\%\)\]>[data-slot=bubble-content]:is(button,a):hover{background-color:var(--muted)}@supports (color:color-mix(in lab, red, red)){.\[\&\>\[data-slot\=bubble-content\]\:is\(button\,a\)\:hover\]\:bg-\[color-mix\(in_oklch\,var\(--muted\)\,var\(--foreground\)_5\%\)\]>[data-slot=bubble-content]:is(button,a):hover{background-color:color-mix(in oklch,var(--muted),var(--foreground) 5%)}}.\[\&\>\[data-slot\=bubble-content\]\:is\(button\,a\)\:hover\]\:bg-\[color-mix\(in_oklch\,var\(--secondary\)\,var\(--foreground\)_5\%\)\]>[data-slot=bubble-content]:is(button,a):hover{background-color:var(--secondary)}@supports (color:color-mix(in lab, red, red)){.\[\&\>\[data-slot\=bubble-content\]\:is\(button\,a\)\:hover\]\:bg-\[color-mix\(in_oklch\,var\(--secondary\)\,var\(--foreground\)_5\%\)\]>[data-slot=bubble-content]:is(button,a):hover{background-color:color-mix(in oklch,var(--secondary),var(--foreground) 5%)}}.\[\&\>\[data-slot\=bubble-content\]\:is\(button\,a\)\:hover\]\:bg-\[oklch\(from_var\(--primary\)_0\.88_calc\(c\*0\.5\)_h\)\]>[data-slot=bubble-content]:is(button,a):hover{background-color:oklch(from var(--primary) .88 calc(c * .5) h)}.\[\&\>\[data-slot\=bubble-content\]\:is\(button\,a\)\:hover\]\:bg-destructive\/20>[data-slot=bubble-content]:is(button,a):hover{background-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.\[\&\>\[data-slot\=bubble-content\]\:is\(button\,a\)\:hover\]\:bg-destructive\/20>[data-slot=bubble-content]:is(button,a):hover{background-color:color-mix(in oklab, var(--destructive) 20%, transparent)}}.\[\&\>\[data-slot\=bubble-content\]\:is\(button\,a\)\:hover\]\:bg-muted>[data-slot=bubble-content]:is(button,a):hover{background-color:var(--muted)}.\[\&\>\[data-slot\=bubble-content\]\:is\(button\,a\)\:hover\]\:bg-primary\/80>[data-slot=bubble-content]:is(button,a):hover{background-color:var(--primary)}@supports (color:color-mix(in lab, red, red)){.\[\&\>\[data-slot\=bubble-content\]\:is\(button\,a\)\:hover\]\:bg-primary\/80>[data-slot=bubble-content]:is(button,a):hover{background-color:color-mix(in oklab, var(--primary) 80%, transparent)}}.\[\&\>\[data-slot\=bubble-content\]\:is\(button\,a\)\:hover\]\:text-foreground>[data-slot=bubble-content]:is(button,a):hover{color:var(--foreground)}.dark\:\[\&\>\[data-slot\=bubble-content\]\:is\(button\,a\)\:hover\]\:bg-\[oklch\(from_var\(--primary\)_0\.35_calc\(c\*0\.5\)_h\)\]:where(.dark,.dark *)>[data-slot=bubble-content]:is(button,a):hover{background-color:oklch(from var(--primary) .35 calc(c * .5) h)}.dark\:\[\&\>\[data-slot\=bubble-content\]\:is\(button\,a\)\:hover\]\:bg-destructive\/30:where(.dark,.dark *)>[data-slot=bubble-content]:is(button,a):hover{background-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){.dark\:\[\&\>\[data-slot\=bubble-content\]\:is\(button\,a\)\:hover\]\:bg-destructive\/30:where(.dark,.dark *)>[data-slot=bubble-content]:is(button,a):hover{background-color:color-mix(in oklab, var(--destructive) 30%, transparent)}}.dark\:\[\&\>\[data-slot\=bubble-content\]\:is\(button\,a\)\:hover\]\:bg-input\/30:where(.dark,.dark *)>[data-slot=bubble-content]:is(button,a):hover{background-color:var(--input)}@supports (color:color-mix(in lab, red, red)){.dark\:\[\&\>\[data-slot\=bubble-content\]\:is\(button\,a\)\:hover\]\:bg-input\/30:where(.dark,.dark *)>[data-slot=bubble-content]:is(button,a):hover{background-color:color-mix(in oklab, var(--input) 30%, transparent)}}.dark\:\[\&\>\[data-slot\=bubble-content\]\:is\(button\,a\)\:hover\]\:bg-muted\/50:where(.dark,.dark *)>[data-slot=bubble-content]:is(button,a):hover{background-color:var(--muted)}@supports (color:color-mix(in lab, red, red)){.dark\:\[\&\>\[data-slot\=bubble-content\]\:is\(button\,a\)\:hover\]\:bg-muted\/50:where(.dark,.dark *)>[data-slot=bubble-content]:is(button,a):hover{background-color:color-mix(in oklab, var(--muted) 50%, transparent)}}.\[\&\>\[data-slot\=field-group\]\]\:gap-4>[data-slot=field-group]{gap:calc(var(--spacing) * 4)}.\[\&\>\[data-slot\=field-label\]\]\:flex-auto>[data-slot=field-label]{flex:auto}@container field-group (min-width:28rem){.\@md\/field-group\:\[\&\>\[data-slot\=field-label\]\]\:flex-auto>[data-slot=field-label]{flex:auto}}.has-\[select\[aria-hidden\=true\]\:last-child\]\:\[\&\>\[data-slot\=select-trigger\]\:last-of-type\]\:rounded-e-md:has(:is(select[aria-hidden=true]:last-child))>[data-slot=select-trigger]:last-of-type{border-start-end-radius:var(--radius-control);border-end-end-radius:var(--radius-control)}.\[\&\>\[data-slot\=select-trigger\]\:not\(\[class\*\=\'w-\'\]\)\]\:w-fit>[data-slot=select-trigger]:not([class*=w-]){width:fit-content}.data-\[alternate\=true\]\:\[\&\>\[data-slot\=timeline-item\]\:nth-child\(even\)\]\:flex-row-reverse[data-alternate=true]>[data-slot=timeline-item]:nth-child(2n){flex-direction:row-reverse}.\[\&\>\[role\=checkbox\]\]\:translate-y-\[2px\]>[role=checkbox]{--tw-translate-y:2px;translate:var(--tw-translate-x) var(--tw-translate-y)}.has-\[\>\[data-slot\=field-content\]\]\:\[\&\>\[role\=checkbox\]\,\[role\=radio\]\]\:mt-px:has(>[data-slot=field-content])>[role=checkbox],.has-\[\>\[data-slot\=field-content\]\]\:\[\&\>\[role\=checkbox\]\,\[role\=radio\]\]\:mt-px:has(>[data-slot=field-content]) [role=radio]{margin-top:1px}@container field-group (min-width:28rem){.\@md\/field-group\:has-\[\>\[data-slot\=field-content\]\]\:\[\&\>\[role\=checkbox\]\,\[role\=radio\]\]\:mt-px:has(>[data-slot=field-content])>[role=checkbox],.\@md\/field-group\:has-\[\>\[data-slot\=field-content\]\]\:\[\&\>\[role\=checkbox\]\,\[role\=radio\]\]\:mt-px:has(>[data-slot=field-content]) [role=radio]{margin-top:1px}}.\[\&\>a\]\:underline>a{text-decoration-line:underline}.\[\&\>a\]\:underline-offset-4>a{text-underline-offset:4px}.\[\&\>a\:hover\]\:text-primary>a:hover{color:var(--primary)}.\[\&\>button\]\:grid>button{display:grid}.\[\&\>button\]\:w-9>button{width:calc(var(--spacing) * 9)}.\[\&\>button\]\:place-items-center>button{place-items:center}.\[\&\>button\]\:rounded-full>button{border-radius:3.40282e38px}.\[\&\>button\]\:text-base>button{font-size:var(--text-base);line-height:var(--tw-leading,var(--text-base--line-height))}.\[\&\>button\]\:leading-none>button{--tw-leading:1;line-height:1}.\[\&\>button\]\:text-muted-foreground>button{color:var(--muted-foreground)}.\[\&\>button\]\:ring-3>button{--tw-ring-shadow:var(--tw-ring-inset,) 0 0 0 calc(3px + var(--tw-ring-offset-width)) var(--tw-ring-color,currentcolor);box-shadow:var(--tw-inset-shadow), var(--tw-inset-ring-shadow), var(--tw-ring-offset-shadow), var(--tw-ring-shadow), var(--tw-shadow)}.\[\&\>button\]\:ring-card>button{--tw-ring-color:var(--card)}.\[\&\>button\]\:transition-colors>button{transition-property:color,background-color,border-color,outline-color,text-decoration-color,fill,stroke,--tw-gradient-from,--tw-gradient-via,--tw-gradient-to;transition-timing-function:var(--tw-ease,var(--default-transition-timing-function));transition-duration:var(--tw-duration,var(--duration-ui))}@media (hover:hover){.\[\&\>button\]\:hover\:bg-foreground\/10>button:hover{background-color:var(--foreground)}@supports (color:color-mix(in lab, red, red)){.\[\&\>button\]\:hover\:bg-foreground\/10>button:hover{background-color:color-mix(in oklab, var(--foreground) 10%, transparent)}}}.\[\&\>button\:disabled\]\:cursor-not-allowed>button:disabled{cursor:not-allowed}.\[\&\>button\:disabled\]\:opacity-40>button:disabled{opacity:.4}.\[\&\>button\:hover\]\:bg-accent>button:hover{background-color:var(--accent)}.\[\&\>button\:hover\]\:text-accent-foreground>button:hover{color:var(--accent-foreground)}.data-\[orientation\=vertical\]\:\[\&\>img-comparison-slider\]\:h-\[400px\][data-orientation=vertical]>img-comparison-slider{height:400px}.\[\&\>input\]\:w-12>input{width:calc(var(--spacing) * 12)}.\[\&\>input\]\:flex-1>input{flex:1}.\[\&\>input\]\:\[appearance\:textfield\]>input{appearance:textfield}.\[\&\>input\]\:border-x>input{border-inline-style:var(--tw-border-style);border-inline-width:1px}.\[\&\>input\]\:border-input>input{border-color:var(--input)}.\[\&\>input\]\:bg-transparent>input{background-color:#0000}.\[\&\>input\]\:text-center>input{text-align:center}.\[\&\>input\]\:text-control>input{font-size:var(--control-text)}.\[\&\>input\]\:outline-none>input{--tw-outline-style:none;outline-style:none}.has-\[\>\[data-align\=block-end\]\]\:\[\&\>input\]\:pt-3:has(>[data-align=block-end])>input{padding-top:calc(var(--spacing) * 3)}.has-\[\>\[data-align\=block-start\]\]\:\[\&\>input\]\:pb-3:has(>[data-align=block-start])>input{padding-bottom:calc(var(--spacing) * 3)}.has-\[\>\[data-align\=inline-end\]\]\:\[\&\>input\]\:pr-2:has(>[data-align=inline-end])>input{padding-right:calc(var(--spacing) * 2)}.has-\[\>\[data-align\=inline-start\]\]\:\[\&\>input\]\:pl-2:has(>[data-align=inline-start])>input{padding-left:calc(var(--spacing) * 2)}.\[\&\>input\:\:-webkit-inner-spin-button\]\:appearance-none>input::-webkit-inner-spin-button{appearance:none}.\[\&\>input\:\:-webkit-outer-spin-button\]\:appearance-none>input::-webkit-outer-spin-button{appearance:none}.\[\&\>kbd\]\:rounded-\[calc\(var\(--radius\)-5px\)\]>kbd{border-radius:calc(var(--radius) - 5px)}.\[\&\>span\:last-child\]\:truncate>span:last-child{text-overflow:ellipsis;white-space:nowrap;overflow:hidden}.\[\&\>svg\]\:pointer-events-none>svg{pointer-events:none}.\[\&\>svg\]\:size-3>svg{width:calc(var(--spacing) * 3);height:calc(var(--spacing) * 3)}.\[\&\>svg\]\:size-3\.5>svg{width:calc(var(--spacing) * 3.5);height:calc(var(--spacing) * 3.5)}.\[\&\>svg\]\:size-4>svg{width:calc(var(--spacing) * 4);height:calc(var(--spacing) * 4)}.\[\&\>svg\]\:h-3>svg{height:calc(var(--spacing) * 3)}.\[\&\>svg\]\:w-3>svg{width:calc(var(--spacing) * 3)}.\[\&\>svg\]\:shrink-0>svg{flex-shrink:0}.\[\&\>svg\]\:translate-y-0\.5>svg{--tw-translate-y:calc(var(--spacing) * .5);translate:var(--tw-translate-x) var(--tw-translate-y)}.\[\&\>svg\]\:text-current>svg{color:currentColor}.\[\&\>svg\]\:text-muted-foreground>svg{color:var(--muted-foreground)}.\[\&\>svg\]\:text-sidebar-accent-foreground>svg{color:var(--sidebar-accent-foreground)}.group-has-data-\[size\=lg\]\/avatar-group\:\[\&\>svg\]\:size-5:is(:where(.group\/avatar-group):has([data-size=lg]) *)>svg{width:calc(var(--spacing) * 5);height:calc(var(--spacing) * 5)}.group-has-data-\[size\=sm\]\/avatar-group\:\[\&\>svg\]\:size-3:is(:where(.group\/avatar-group):has([data-size=sm]) *)>svg{width:calc(var(--spacing) * 3);height:calc(var(--spacing) * 3)}.group-data-\[size\=default\]\/avatar\:\[\&\>svg\]\:size-2:is(:where(.group\/avatar)[data-size=default] *)>svg,.group-data-\[size\=lg\]\/avatar\:\[\&\>svg\]\:size-2:is(:where(.group\/avatar)[data-size=lg] *)>svg{width:calc(var(--spacing) * 2);height:calc(var(--spacing) * 2)}.group-data-\[size\=sm\]\/avatar\:\[\&\>svg\]\:hidden:is(:where(.group\/avatar)[data-size=sm] *)>svg{display:none}.\[\&\>svg\:not\(\[class\*\=\'size-\'\]\)\]\:size-3\.5>svg:not([class*=size-]){width:calc(var(--spacing) * 3.5);height:calc(var(--spacing) * 3.5)}.\[\&\>svg\:not\(\[class\*\=\'size-\'\]\)\]\:size-4>svg:not([class*=size-]){width:calc(var(--spacing) * 4);height:calc(var(--spacing) * 4)}.\[\&\>tr\]\:last\:border-b-0>tr:last-child{border-bottom-style:var(--tw-border-style);border-bottom-width:0}.\[\&\[aria-orientation\=horizontal\]\>div\]\:rotate-90[aria-orientation=horizontal]>div{rotate:90deg}.\[\&\[data-state\=open\]\>svg\]\:rotate-180[data-state=open]>svg{rotate:180deg}[data-side=left][data-collapsible=offcanvas] .\[\[data-side\=left\]\[data-collapsible\=offcanvas\]_\&\]\:-right-2{right:calc(var(--spacing) * -2)}[data-side=left][data-state=collapsed] .\[\[data-side\=left\]\[data-state\=collapsed\]_\&\]\:cursor-e-resize{cursor:e-resize}[data-side=right][data-collapsible=offcanvas] .\[\[data-side\=right\]\[data-collapsible\=offcanvas\]_\&\]\:-left-2{left:calc(var(--spacing) * -2)}[data-side=right][data-state=collapsed] .\[\[data-side\=right\]\[data-state\=collapsed\]_\&\]\:cursor-w-resize{cursor:w-resize}[data-slot=tooltip-content] .\[\[data-slot\=tooltip-content\]_\&\]\:bg-background\/20{background-color:var(--background)}@supports (color:color-mix(in lab, red, red)){[data-slot=tooltip-content] .\[\[data-slot\=tooltip-content\]_\&\]\:bg-background\/20{background-color:color-mix(in oklab, var(--background) 20%, transparent)}}[data-slot=tooltip-content] .\[\[data-slot\=tooltip-content\]_\&\]\:text-background{color:var(--background)}[data-slot=tooltip-content] .dark\:\[\[data-slot\=tooltip-content\]_\&\]\:bg-background\/10:where(.dark,.dark *){background-color:var(--background)}@supports (color:color-mix(in lab, red, red)){[data-slot=tooltip-content] .dark\:\[\[data-slot\=tooltip-content\]_\&\]\:bg-background\/10:where(.dark,.dark *){background-color:color-mix(in oklab, var(--background) 10%, transparent)}}[data-variant=legend]+.\[\[data-variant\=legend\]\+\&\]\:-mt-1\.5{margin-top:calc(var(--spacing) * -1.5)}@media (hover:hover){a.\[a\&\]\:hover\:bg-accent:hover{background-color:var(--accent)}a.\[a\&\]\:hover\:bg-destructive\/90:hover{background-color:var(--destructive)}@supports (color:color-mix(in lab, red, red)){a.\[a\&\]\:hover\:bg-destructive\/90:hover{background-color:color-mix(in oklab, var(--destructive) 90%, transparent)}}a.\[a\&\]\:hover\:bg-primary\/90:hover{background-color:var(--primary)}@supports (color:color-mix(in lab, red, red)){a.\[a\&\]\:hover\:bg-primary\/90:hover{background-color:color-mix(in oklab, var(--primary) 90%, transparent)}}a.\[a\&\]\:hover\:bg-secondary\/90:hover{background-color:var(--secondary)}@supports (color:color-mix(in lab, red, red)){a.\[a\&\]\:hover\:bg-secondary\/90:hover{background-color:color-mix(in oklab, var(--secondary) 90%, transparent)}}a.\[a\&\]\:hover\:text-accent-foreground:hover{color:var(--accent-foreground)}a.\[a\&\]\:hover\:underline:hover{text-decoration-line:underline}}}@keyframes sh-spin{to{rotate:360deg}}@keyframes sh-fade-in{0%{opacity:0}}@keyframes sh-dialog-in{0%{opacity:0;transform:scale(.96)}}@keyframes sh-accordion-down{0%{opacity:0;transform:translateY(-4px)}}@keyframes sh-slide-from-right{0%{transform:translate(100%)}}@keyframes sh-slide-from-left{0%{transform:translate(-100%)}}@keyframes sh-slide-from-top{0%{transform:translateY(-100%)}}@keyframes sh-slide-from-bottom{0%{transform:translateY(100%)}}.air-datepicker{--adp-background-color:var(--popover);--adp-text-color:var(--popover-foreground);--adp-color:var(--popover-foreground);--adp-color-secondary:var(--muted-foreground);--adp-border-color:var(--border);--adp-border-color-inner:var(--border);--adp-cell-background-color-selected:var(--primary);--adp-cell-background-color-selected-hover:var(--primary);--adp-cell-background-color-hover:var(--accent);--adp-day-name-color:var(--muted-foreground);--adp-nav-color-secondary:var(--muted-foreground);--adp-accent-color:var(--primary);--adp-font-family:inherit;--adp-z-index:2100}.air-datepicker-nav--title{font-weight:500}.air-datepicker.-active-{z-index:2100}[data-slot=button-group]>:not(:first-child):is([data-slot=dropdown-menu],[data-slot=select-root],[data-slot=popover])>:is(button,select,input,[data-slot$=-trigger]){border-inline-start-width:0;border-start-start-radius:0;border-end-start-radius:0}[data-slot=button-group]>:not(:last-child):is([data-slot=dropdown-menu],[data-slot=select-root],[data-slot=popover])>:is(button,select,input,[data-slot$=-trigger]){border-start-end-radius:0;border-end-end-radius:0}[data-slot=button-group][data-orientation=vertical]>:not(:first-child):is([data-slot=dropdown-menu],[data-slot=select-root],[data-slot=popover])>:is(button,select,input,[data-slot$=-trigger]){border-block-start-width:0;border-inline-start-width:1px;border-start-start-radius:0;border-start-end-radius:0}[data-slot=button-group][data-orientation=vertical]>:not(:last-child):is([data-slot=dropdown-menu],[data-slot=select-root],[data-slot=popover])>:is(button,select,input,[data-slot$=-trigger]){border-end-end-radius:0;border-end-start-radius:0}[data-slot=combobox-item]:not([data-selected]) [data-slot=combobox-item-indicator]{display:none}[popover][data-slot$=-content]{transition-property:opacity,transform,scale,translate,display,overlay}.toastify[data-slot=sonner-toast]{border-radius:var(--radius);border:1px solid var(--border);background:var(--popover);color:var(--popover-foreground);align-items:center;gap:.625rem;padding:1rem;font-family:inherit;font-size:.875rem;line-height:1.25rem;display:flex;box-shadow:0 4px 12px #0000001a}.toastify[data-slot=sonner-toast] svg{flex:none;width:1rem;height:1rem}.toastify[data-slot=sonner-toast][data-type=success] svg{color:var(--primary)}.toastify[data-slot=sonner-toast][data-type=error] svg,.toastify[data-slot=sonner-toast][data-type=warning] svg{color:var(--destructive)}.toastify[data-slot=sonner-toast][data-type=info] svg{color:var(--muted-foreground)}.toastify[data-slot=sonner-toast][data-type=loading] svg{animation:1s linear infinite sh-spin}.toastify[data-slot=sonner-toast] [data-slot=sonner-action]{border-radius:calc(var(--radius) - 2px);background:var(--primary);height:1.5rem;color:var(--primary-foreground);cursor:pointer;flex:none;margin-inline-start:auto;padding-inline:.5rem;font-family:inherit;font-size:.75rem;font-weight:500;transition:opacity .15s}.toastify[data-slot=sonner-toast] [data-slot=sonner-action]:hover{opacity:.9}.toastify[data-slot=sonner-toast]:has([data-slot=sonner-action]) .toast-close{margin-inline-start:0}.toastify[data-slot=sonner-toast] .toast-close{opacity:.5;color:inherit;margin-inline-start:auto;padding-inline-start:.5rem;font-size:1rem;line-height:1;transition:opacity .15s}.toastify[data-slot=sonner-toast] .toast-close:hover{opacity:1}.ts-wrapper{box-shadow:none;background:0 0;border:0;border-radius:0;padding:0}.ts-wrapper .ts-control{min-height:var(--height-control,2.25rem);border:1px solid var(--input);border-radius:var(--radius);font-size:inherit;background:0 0;gap:.25rem;padding:.25rem .5rem;transition:color .15s,box-shadow .15s,border-color .15s;box-shadow:0 1px 2px #0000000d}.ts-wrapper.focus .ts-control{border-color:var(--ring);box-shadow:0 0 0 3px var(--ring)}@supports (color:color-mix(in lab, red, red)){.ts-wrapper.focus .ts-control{box-shadow:0 0 0 3px color-mix(in oklch, var(--ring) 50%, transparent)}}.ts-wrapper.disabled .ts-control{opacity:.5;cursor:not-allowed}.ts-control>input{font-size:inherit;color:inherit}.ts-control>input::placeholder{color:var(--muted-foreground)}.ts-wrapper.multi .ts-control>.item{background:var(--secondary);color:var(--secondary-foreground);border-radius:3.40282e38px;align-items:center;gap:.25rem;padding:.125rem .5rem;font-size:.75rem;font-weight:500;line-height:1rem;display:inline-flex}.ts-wrapper.multi .ts-control>.item.active{background:var(--accent);color:var(--accent-foreground)}.ts-wrapper.plugin-remove_button .item .remove{color:inherit;opacity:.6;border:0;order:1;padding:0 0 0 .125rem}.ts-wrapper.plugin-remove_button .item .remove:hover{opacity:1;background:0 0}.ts-dropdown{border:1px solid var(--border);border-radius:var(--radius);background:var(--popover);color:var(--popover-foreground);margin-top:.25rem;padding:.25rem;font-size:.875rem;box-shadow:0 4px 12px #0000001a}.ts-dropdown .option{border-radius:calc(var(--radius) - 2px);padding:.375rem .5rem}.ts-dropdown .active{background:var(--accent);color:var(--accent-foreground)}.ts-dropdown .no-results{color:var(--muted-foreground);padding:.375rem .5rem}:root{--radius:.625rem;--background:oklch(100% 0 0);--foreground:oklch(14.5% 0 0);--card:oklch(100% 0 0);--card-foreground:oklch(14.5% 0 0);--popover:oklch(100% 0 0);--popover-foreground:oklch(14.5% 0 0);--primary:oklch(20.5% 0 0);--primary-foreground:oklch(98.5% 0 0);--secondary:oklch(97% 0 0);--secondary-foreground:oklch(20.5% 0 0);--muted:oklch(97% 0 0);--muted-foreground:oklch(55.6% 0 0);--accent:oklch(97% 0 0);--accent-foreground:oklch(20.5% 0 0);--destructive:oklch(57.7% .245 27.325);--destructive-foreground:oklch(98.5% 0 0);--border:oklch(92.2% 0 0);--input:oklch(92.2% 0 0);--ring:oklch(70.8% 0 0);--surface-border:transparent;--chart-1:oklch(64.6% .222 41.116);--chart-2:oklch(60% .118 184.704);--chart-3:oklch(39.8% .07 227.392);--chart-4:oklch(82.8% .189 84.429);--chart-5:oklch(76.9% .188 70.08);--sidebar:oklch(98.5% 0 0);--sidebar-foreground:oklch(14.5% 0 0);--sidebar-primary:oklch(20.5% 0 0);--sidebar-primary-foreground:oklch(98.5% 0 0);--sidebar-accent:oklch(97% 0 0);--sidebar-accent-foreground:oklch(20.5% 0 0);--sidebar-border:oklch(92.2% 0 0);--sidebar-ring:oklch(70.8% 0 0);--control-h:2.25rem;--control-text:.875rem;--font-numeric:inherit;--elevation-1:0 0 #0000;--elevation-2:0 0 #0000;--elevation-3:0 4px 6px -1px #0000001a, 0 2px 4px -2px #0000001a;--elevation-4:0 10px 15px -3px #0000001a, 0 4px 6px -4px #0000001a;--radius-control:calc(var(--radius) - 2px);--ease-ui:cubic-bezier(.4, 0, .2, 1);--duration-ui:.15s;--sh-clear-icon:url("data:image/svg+xml;charset=utf-8,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24' fill='none' stroke='%236b7385' stroke-width='2.4' stroke-linecap='round'%3E%3Cpath d='M18 6 6 18M6 6l12 12'/%3E%3C/svg%3E");--sh-check:url("data:image/svg+xml;charset=utf-8,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24' fill='none' stroke='black' stroke-width='3' stroke-linecap='round' stroke-linejoin='round'%3E%3Cpath d='m5 13 4 4L19 7'/%3E%3C/svg%3E");--sh-minus:url("data:image/svg+xml;charset=utf-8,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24' fill='none' stroke='black' stroke-width='3' stroke-linecap='round'%3E%3Cpath d='M6 12h12'/%3E%3C/svg%3E");--sh-chevron-down:url("data:image/svg+xml;charset=utf-8,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24' fill='none' stroke='black' stroke-width='2' stroke-linecap='round' stroke-linejoin='round'%3E%3Cpath d='m6 9 6 6 6-6'/%3E%3C/svg%3E")}.dark{--background:oklch(14.5% 0 0);--foreground:oklch(98.5% 0 0);--card:oklch(20.5% 0 0);--card-foreground:oklch(98.5% 0 0);--popover:oklch(26.9% 0 0);--popover-foreground:oklch(98.5% 0 0);--primary:oklch(92.2% 0 0);--primary-foreground:oklch(20.5% 0 0);--secondary:oklch(26.9% 0 0);--secondary-foreground:oklch(98.5% 0 0);--muted:oklch(26.9% 0 0);--muted-foreground:oklch(70.8% 0 0);--accent:oklch(37.1% 0 0);--accent-foreground:oklch(98.5% 0 0);--destructive:oklch(70.4% .191 22.216);--destructive-foreground:oklch(98.5% 0 0);--border:oklch(100% 0 0/.1);--input:oklch(100% 0 0/.15);--ring:oklch(55.6% 0 0);--sidebar:oklch(20.5% 0 0);--sidebar-foreground:oklch(98.5% 0 0);--sidebar-primary:oklch(48.8% .243 264.376);--sidebar-primary-foreground:oklch(98.5% 0 0);--sidebar-accent:oklch(26.9% 0 0);--sidebar-accent-foreground:oklch(98.5% 0 0);--sidebar-border:oklch(100% 0 0/.1);--sidebar-ring:oklch(55.6% 0 0)}@property --scroll-fade-b{syntax:"<length-percentage>";inherits:false;initial-value:0}@property --scroll-fade-s{syntax:"<length-percentage>";inherits:false;initial-value:0}@property --scroll-fade-e{syntax:"<length-percentage>";inherits:false;initial-value:0}@property --shimmer-angle{syntax:"<angle>";inherits:true;initial-value:20deg}html,body{height:100%;margin:0;padding:0}#app{height:100%}body{font-family:var(--font-sans);-webkit-font-smoothing:antialiased;text-rendering:optimizelegibility}::selection{background-color:var(--color-accent);color:var(--color-accent-foreground)}html{caret-color:var(--color-primary)}[data-slot=button]:disabled{opacity:1;color:var(--color-foreground);background-color:var(--color-muted)}input[type=password]::-ms-reveal{display:none}input[type=password]::-ms-clear{display:none}input[type=number]{appearance:textfield}input[type=number]::-webkit-inner-spin-button{appearance:none;margin:0}input[type=number]::-webkit-outer-spin-button{appearance:none;margin:0}*{scrollbar-width:thin;scrollbar-color:var(--scrollbar) transparent}::-webkit-scrollbar{width:10px;height:10px}::-webkit-scrollbar-track{background:0 0}::-webkit-scrollbar-thumb{background-color:var(--scrollbar);background-clip:content-box;border:3px solid #0000;border-radius:999px}::-webkit-scrollbar-thumb:hover{background-color:var(--scrollbar-hover)}::-webkit-scrollbar-corner{background:0 0}:focus-visible:not([data-slot]){outline:2px solid var(--color-ring);outline-offset:2px;border-radius:var(--radius)}h1:focus,h1:focus-visible{outline:none}.tabular-nums,[class*=tabular-nums]{font-variant-numeric:tabular-nums;font-feature-settings:"tnum" 1, "lnum" 1}@keyframes line-in{0%{opacity:0;transform:translateY(-4px)}to{opacity:1;transform:none}}.animate-line-in{animation:.22s cubic-bezier(.16,1,.3,1) both line-in}@media (prefers-reduced-motion:reduce){.animate-line-in{animation:none}*,:before,:after{transition-duration:.01ms!important;animation-duration:.01ms!important}}#blazor-error-ui{color-scheme:light only;background:var(--color-warning-light);color:var(--color-warning-text);box-shadow:var(--shadow-e3);box-sizing:border-box;z-index:1000;width:100%;padding:.6rem 1.25rem .7rem;display:none;position:fixed;bottom:0;left:0}#blazor-error-ui .dismiss{cursor:pointer;position:absolute;top:.5rem;right:.75rem}.status-bar-safe-area{display:none}@supports (-webkit-touch-callout:none){.status-bar-safe-area{height:env(safe-area-inset-top);background-color:var(--color-card);z-index:1;width:100%;display:flex;position:sticky;top:0}}@media (prefers-reduced-motion:reduce){*,:before,:after{scroll-behavior:auto!important;transition-duration:.01ms!important;animation-duration:.01ms!important}}@property --tw-border-spacing-x{syntax:"<length>";inherits:false;initial-value:0}@property --tw-border-spacing-y{syntax:"<length>";inherits:false;initial-value:0}@property --tw-translate-x{syntax:"*";inherits:false;initial-value:0}@property --tw-translate-y{syntax:"*";inherits:false;initial-value:0}@property --tw-translate-z{syntax:"*";inherits:false;initial-value:0}@property --tw-rotate-x{syntax:"*";inherits:false}@property --tw-rotate-y{syntax:"*";inherits:false}@property --tw-rotate-z{syntax:"*";inherits:false}@property --tw-skew-x{syntax:"*";inherits:false}@property --tw-skew-y{syntax:"*";inherits:false}@property --tw-scroll-snap-strictness{syntax:"*";inherits:false;initial-value:proximity}@property --tw-space-y-reverse{syntax:"*";inherits:false;initial-value:0}@property --tw-space-x-reverse{syntax:"*";inherits:false;initial-value:0}@property --tw-divide-y-reverse{syntax:"*";inherits:false;initial-value:0}@property --tw-border-style{syntax:"*";inherits:false;initial-value:solid}@property --tw-leading{syntax:"*";inherits:false}@property --tw-font-weight{syntax:"*";inherits:false}@property --tw-tracking{syntax:"*";inherits:false}@property --tw-ordinal{syntax:"*";inherits:false}@property --tw-slashed-zero{syntax:"*";inherits:false}@property --tw-numeric-figure{syntax:"*";inherits:false}@property --tw-numeric-spacing{syntax:"*";inherits:false}@property --tw-numeric-fraction{syntax:"*";inherits:false}@property --tw-shadow{syntax:"*";inherits:false;initial-value:0 0 #0000}@property --tw-shadow-color{syntax:"*";inherits:false}@property --tw-shadow-alpha{syntax:"<percentage>";inherits:false;initial-value:100%}@property --tw-inset-shadow{syntax:"*";inherits:false;initial-value:0 0 #0000}@property --tw-inset-shadow-color{syntax:"*";inherits:false}@property --tw-inset-shadow-alpha{syntax:"<percentage>";inherits:false;initial-value:100%}@property --tw-ring-color{syntax:"*";inherits:false}@property --tw-ring-shadow{syntax:"*";inherits:false;initial-value:0 0 #0000}@property --tw-inset-ring-color{syntax:"*";inherits:false}@property --tw-inset-ring-shadow{syntax:"*";inherits:false;initial-value:0 0 #0000}@property --tw-ring-inset{syntax:"*";inherits:false}@property --tw-ring-offset-width{syntax:"<length>";inherits:false;initial-value:0}@property --tw-ring-offset-color{syntax:"*";inherits:false;initial-value:#fff}@property --tw-ring-offset-shadow{syntax:"*";inherits:false;initial-value:0 0 #0000}@property --tw-outline-style{syntax:"*";inherits:false;initial-value:solid}@property --tw-blur{syntax:"*";inherits:false}@property --tw-brightness{syntax:"*";inherits:false}@property --tw-contrast{syntax:"*";inherits:false}@property --tw-grayscale{syntax:"*";inherits:false}@property --tw-hue-rotate{syntax:"*";inherits:false}@property --tw-invert{syntax:"*";inherits:false}@property --tw-opacity{syntax:"*";inherits:false}@property --tw-saturate{syntax:"*";inherits:false}@property --tw-sepia{syntax:"*";inherits:false}@property --tw-drop-shadow{syntax:"*";inherits:false}@property --tw-drop-shadow-color{syntax:"*";inherits:false}@property --tw-drop-shadow-alpha{syntax:"<percentage>";inherits:false;initial-value:100%}@property --tw-drop-shadow-size{syntax:"*";inherits:false}@property --tw-backdrop-blur{syntax:"*";inherits:false}@property --tw-backdrop-brightness{syntax:"*";inherits:false}@property --tw-backdrop-contrast{syntax:"*";inherits:false}@property --tw-backdrop-grayscale{syntax:"*";inherits:false}@property --tw-backdrop-hue-rotate{syntax:"*";inherits:false}@property --tw-backdrop-invert{syntax:"*";inherits:false}@property --tw-backdrop-opacity{syntax:"*";inherits:false}@property --tw-backdrop-saturate{syntax:"*";inherits:false}@property --tw-backdrop-sepia{syntax:"*";inherits:false}@property --tw-duration{syntax:"*";inherits:false}@property --tw-ease{syntax:"*";inherits:false}@property --tw-scale-x{syntax:"*";inherits:false;initial-value:1}@property --tw-scale-y{syntax:"*";inherits:false;initial-value:1}@property --tw-scale-z{syntax:"*";inherits:false;initial-value:1}@property --tw-content{syntax:"*";inherits:false;initial-value:""}@keyframes spin{to{transform:rotate(360deg)}}@keyframes pulse{50%{opacity:.5}}@keyframes scroll-fade-reveal-b{0%{--scroll-fade-b:var(--_scroll-fade-size-b)}to{--scroll-fade-b:0px}}@keyframes scroll-fade-reveal-s{0%{--scroll-fade-s:0px}to{--scroll-fade-s:var(--_scroll-fade-size-s)}}@keyframes scroll-fade-reveal-e{0%{--scroll-fade-e:var(--_scroll-fade-size-e)}to{--scroll-fade-e:0px}}@keyframes tw-shimmer{0%{background-position:100% 0}to{background-position:0 0}}
```

## Untracked file: src/Pos.Commercial.Worker/Pos.Commercial.Worker.csproj
```
<Project Sdk="Microsoft.NET.Sdk.Worker">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.Extensions.Hosting" />
    <ProjectReference Include="..\Pos.Commercial\Pos.Commercial.csproj" />
    <ProjectReference Include="..\Pos.Commercial.Infrastructure\Pos.Commercial.Infrastructure.csproj" />
  </ItemGroup>
</Project>

```

## Untracked file: src/Pos.Commercial.Worker/Program.cs
```
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddHostedService<Worker>();
await builder.Build().RunAsync();

public sealed class Worker(ILogger<Worker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Commercial worker started; no jobs are enabled in Story 1.1.");
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }
}

```

## Untracked file: src/Pos.Commercial.Worker/packages.lock.json
```
{
  "version": 2,
  "dependencies": {
    "net10.0": {
      "Microsoft.Extensions.Hosting": {
        "type": "Direct",
        "requested": "[10.0.12, )",
        "resolved": "10.0.12",
        "contentHash": "dzPj59oALFLu9TA4YUrfxqXEcbJVen/D2kOoitgM1lXBeSvPwPR8rOrrV0NKilCV3K0l4o+TLJJ3a1wmTu40Uw==",
        "dependencies": {
          "Microsoft.Extensions.Configuration": "10.0.12",
          "Microsoft.Extensions.Configuration.Abstractions": "10.0.12",
          "Microsoft.Extensions.Configuration.Binder": "10.0.12",
          "Microsoft.Extensions.Configuration.CommandLine": "10.0.12",
          "Microsoft.Extensions.Configuration.EnvironmentVariables": "10.0.12",
          "Microsoft.Extensions.Configuration.FileExtensions": "10.0.12",
          "Microsoft.Extensions.Configuration.Json": "10.0.12",
          "Microsoft.Extensions.Configuration.UserSecrets": "10.0.12",
          "Microsoft.Extensions.DependencyInjection": "10.0.12",
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12",
          "Microsoft.Extensions.Diagnostics": "10.0.12",
          "Microsoft.Extensions.FileProviders.Abstractions": "10.0.12",
          "Microsoft.Extensions.FileProviders.Physical": "10.0.12",
          "Microsoft.Extensions.Hosting.Abstractions": "10.0.12",
          "Microsoft.Extensions.Logging": "10.0.12",
          "Microsoft.Extensions.Logging.Abstractions": "10.0.12",
          "Microsoft.Extensions.Logging.Configuration": "10.0.12",
          "Microsoft.Extensions.Logging.Console": "10.0.12",
          "Microsoft.Extensions.Logging.Debug": "10.0.12",
          "Microsoft.Extensions.Logging.EventLog": "10.0.12",
          "Microsoft.Extensions.Logging.EventSource": "10.0.12",
          "Microsoft.Extensions.Options": "10.0.12"
        }
      },
      "Microsoft.EntityFrameworkCore.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "kDrux7T6C3V/YYYe2LXr7x6AEsVyq5Y2YoTE9er1SwbDtap3z1g8RgxNh5eKQVyB4T+DKvBBJ4Ezd/VZzJQJZg=="
      },
      "Microsoft.EntityFrameworkCore.Analyzers": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "Kd4o2oO1A6dfKxjz5LS16QyLtpCFTUiFWwmBABETAXRsSImBdRdWeKjSgbbRhAMiV3a3/nWr95ZtzClT4uaADQ=="
      },
      "Microsoft.Extensions.Caching.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "sI3A6MUAyZwccLnwq0cXuRmC3WBtXieimBWafXSfhRJ4jnM2uGVXrqImDDVyW27u4vVaTOGlJxNJd8d1FGvCNQ==",
        "dependencies": {
          "Microsoft.Extensions.Primitives": "10.0.12"
        }
      },
      "Microsoft.Extensions.Caching.Memory": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "fhC3DHcBcFF4bXvHIxFtXJYNut7q7ZItqNFcgWfrIgmpVImlcEKNHhE7ztpNSPJYMHYYStS5QGND2I5mC26yeA==",
        "dependencies": {
          "Microsoft.Extensions.Caching.Abstractions": "10.0.12",
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12",
          "Microsoft.Extensions.Logging.Abstractions": "10.0.12",
          "Microsoft.Extensions.Options": "10.0.12",
          "Microsoft.Extensions.Primitives": "10.0.12"
        }
      },
      "Microsoft.Extensions.Configuration": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "e3IPP32CRNL031VZJAUTlCTG0YN7WFh4mN3fsSHTDQCJB+3+f0jGycv4fXk3rrftaY3B85XrQaj7sRthrOsavg==",
        "dependencies": {
          "Microsoft.Extensions.Configuration.Abstractions": "10.0.12",
          "Microsoft.Extensions.Primitives": "10.0.12"
        }
      },
      "Microsoft.Extensions.Configuration.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "8xaGcvS/qZ1otoxPQCEJkNva389CVL/plNcvIETZhQTETYdRkYDPEYhUMoAGONo4FU45ufdfE0j29AfWVVj0wA==",
        "dependencies": {
          "Microsoft.Extensions.Primitives": "10.0.12"
        }
      },
      "Microsoft.Extensions.Configuration.Binder": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "dAgIf1TOr8KLs+aBRIbXUZBjHoSH4rDG8+XkX/Q6AZwkQdMA0+yPDKTHsieeXdZDfpOpZVHzOnuAb5Z2nX3KsA==",
        "dependencies": {
          "Microsoft.Extensions.Configuration": "10.0.12",
          "Microsoft.Extensions.Configuration.Abstractions": "10.0.12"
        }
      },
      "Microsoft.Extensions.Configuration.CommandLine": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "hWWJzJpmg161rYJ2H6vxqCuFfh6zL2Tp9emOrfu1M4gsmW5BOlW8GldthyFwm2L+beW+0axmkMKRw3HyO1qceQ==",
        "dependencies": {
          "Microsoft.Extensions.Configuration": "10.0.12",
          "Microsoft.Extensions.Configuration.Abstractions": "10.0.12"
        }
      },
      "Microsoft.Extensions.Configuration.EnvironmentVariables": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "OIFhLxKAdvSrZuecX177ZkN4AcAB6OLlbS8y0MQYL68512aMOZI8cJLb8OeuYe2X+gu5uMqbbCxhzAmSp+Q2ow==",
        "dependencies": {
          "Microsoft.Extensions.Configuration": "10.0.12",
          "Microsoft.Extensions.Configuration.Abstractions": "10.0.12"
        }
      },
      "Microsoft.Extensions.Configuration.FileExtensions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "PNPS7yYH9U2M0dExn0tMkQFVtE53xTlCs/dgTfsWTTFyCF6qwGT3VrTgm2nnnkSRlSmvM9/J+n9xCpyzd9xTpQ==",
        "dependencies": {
          "Microsoft.Extensions.Configuration": "10.0.12",
          "Microsoft.Extensions.Configuration.Abstractions": "10.0.12",
          "Microsoft.Extensions.FileProviders.Abstractions": "10.0.12",
          "Microsoft.Extensions.FileProviders.Physical": "10.0.12",
          "Microsoft.Extensions.Primitives": "10.0.12"
        }
      },
      "Microsoft.Extensions.Configuration.Json": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "H4u2ZeIhjmRQvbHj7S7U4MK1kXb0khx3UtOWcir32VHczdFyIVF0lvHew/VVHmCF7Uk0QseAUaO7HyFKOCSiKA==",
        "dependencies": {
          "Microsoft.Extensions.Configuration": "10.0.12",
          "Microsoft.Extensions.Configuration.Abstractions": "10.0.12",
          "Microsoft.Extensions.Configuration.FileExtensions": "10.0.12",
          "Microsoft.Extensions.FileProviders.Abstractions": "10.0.12"
        }
      },
      "Microsoft.Extensions.Configuration.UserSecrets": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "2OtyTIt0/tkChr3inq9Y0c34xogxXW//68gvPzIWgKwyVR4x82RSGVSZfV+ZgG13zrKBzqjaI23wpUCfKpY2yQ==",
        "dependencies": {
          "Microsoft.Extensions.Configuration.Abstractions": "10.0.12",
          "Microsoft.Extensions.Configuration.Json": "10.0.12",
          "Microsoft.Extensions.FileProviders.Abstractions": "10.0.12",
          "Microsoft.Extensions.FileProviders.Physical": "10.0.12"
        }
      },
      "Microsoft.Extensions.DependencyInjection": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "lXyK2O5GoYvfxW8eCFcD16JFbcoSTM1sJkAM0UHS1jZyl9NYMW64Tqm6OQFT0IDBjZi+xHt95/Zg+nxZhGFhZg==",
        "dependencies": {
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12"
        }
      },
      "Microsoft.Extensions.DependencyInjection.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "9/qymSh7hVDMGTGwrLz8MRp5zRyXy9adGDOs4HwRdnLil3oZGYuWeZjbmHgCQ9BL1qBroVfgUK3U/nb61617Cw=="
      },
      "Microsoft.Extensions.Diagnostics": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "amx0O/R4dReqKlC3T740+CHpX8D8tAIV0f5kAPfFi4XK9jYo9BSepGt9/rWfvvCoSMaZ1+XvnqPp/Vv2fmTdAg==",
        "dependencies": {
          "Microsoft.Extensions.Configuration": "10.0.12",
          "Microsoft.Extensions.Diagnostics.Abstractions": "10.0.12",
          "Microsoft.Extensions.Options.ConfigurationExtensions": "10.0.12"
        }
      },
      "Microsoft.Extensions.Diagnostics.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "fMp91qlRlMOuHfMyp7LuAnOS+MOeWTF1obJmyFcs4nZCXu6pr+QB1AbFJcl2qpBltBrqF/Y7+Rn9IuNcSuctig==",
        "dependencies": {
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12",
          "Microsoft.Extensions.Options": "10.0.12"
        }
      },
      "Microsoft.Extensions.FileProviders.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "iQseV6HixWzEYQH4i++84ToIroXnM5jC1TJF4EqBz3lWNG1HBTMYDLkRb6Wm3wk5V6WqSfl7NukO/LYsloGyfg==",
        "dependencies": {
          "Microsoft.Extensions.Primitives": "10.0.12"
        }
      },
      "Microsoft.Extensions.FileProviders.Physical": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "3cY+wo2+Qe65BVwShhr2fFqZv5Ns73h3kX4mpW3WvSgfT3AWCk0hKArKW4TF7Dg3mvbJdA6RhWPW7FR+PS5/1w==",
        "dependencies": {
          "Microsoft.Extensions.FileProviders.Abstractions": "10.0.12",
          "Microsoft.Extensions.FileSystemGlobbing": "10.0.12",
          "Microsoft.Extensions.Primitives": "10.0.12"
        }
      },
      "Microsoft.Extensions.FileSystemGlobbing": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "45cV+UeI0chPAIXrx9Wv7K4PJXuuIR2pnOur5MOAo6kOFclBHSLLDrvGAxMfWRMtUvpv/kQZkxlgaUN56jwzSQ=="
      },
      "Microsoft.Extensions.Hosting.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "ZlIxIJtWmrph0Ikj0svSaTkZ+d+ZYpTAhazpf1b3aoFRmlNnNWwkcvqnqT9yKHjKvfBRthvUrkq11OxfItOhpg==",
        "dependencies": {
          "Microsoft.Extensions.Configuration.Abstractions": "10.0.12",
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12",
          "Microsoft.Extensions.Diagnostics.Abstractions": "10.0.12",
          "Microsoft.Extensions.FileProviders.Abstractions": "10.0.12",
          "Microsoft.Extensions.Logging.Abstractions": "10.0.12"
        }
      },
      "Microsoft.Extensions.Logging": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "6I46fTPfgYkrjRYfRXbho9WOvOelTnNjWuZws/hzGHDASH1LEJeA4VKK9k3wJvido8o7jJSB5WkMTonX7HM1bA==",
        "dependencies": {
          "Microsoft.Extensions.DependencyInjection": "10.0.12",
          "Microsoft.Extensions.Logging.Abstractions": "10.0.12",
          "Microsoft.Extensions.Options": "10.0.12"
        }
      },
      "Microsoft.Extensions.Logging.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "+24lC4plfbEDNfLAdTV/SWKS7dW+16X4HdydO3R++134kSNTzcbYA4KpR1Hdh6uWisB8Za3AzwyOn+K+NxWIug==",
        "dependencies": {
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12"
        }
      },
      "Microsoft.Extensions.Logging.Configuration": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "CLHWfKQZWFE6fSzRXfjd4UlGveckkfPtwx/p5yF/o3hEkMSzGsl7MSxNAkI19hjw0rprBqrQC09Dwy6Lh6kweA==",
        "dependencies": {
          "Microsoft.Extensions.Configuration": "10.0.12",
          "Microsoft.Extensions.Configuration.Abstractions": "10.0.12",
          "Microsoft.Extensions.Configuration.Binder": "10.0.12",
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12",
          "Microsoft.Extensions.Logging": "10.0.12",
          "Microsoft.Extensions.Logging.Abstractions": "10.0.12",
          "Microsoft.Extensions.Options": "10.0.12",
          "Microsoft.Extensions.Options.ConfigurationExtensions": "10.0.12"
        }
      },
      "Microsoft.Extensions.Logging.Console": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "nHvaR8gO0CdEfG324KdUsP3Hqgdf1licZb+UlNh5pFYw7+o8QYTmiMgFmwayE/LPSpaqND/Qn3xHa1cI9b8x0w==",
        "dependencies": {
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12",
          "Microsoft.Extensions.Logging": "10.0.12",
          "Microsoft.Extensions.Logging.Abstractions": "10.0.12",
          "Microsoft.Extensions.Logging.Configuration": "10.0.12",
          "Microsoft.Extensions.Options": "10.0.12"
        }
      },
      "Microsoft.Extensions.Logging.Debug": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "dEvvABq9Qgfu/SgTncXDjCshcJmgO97bLOnMAuqBDSonlk4+VXlKJMHPak+S78TlOxJ47+gY7vPgVukJsr69gg==",
        "dependencies": {
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12",
          "Microsoft.Extensions.Logging": "10.0.12",
          "Microsoft.Extensions.Logging.Abstractions": "10.0.12"
        }
      },
      "Microsoft.Extensions.Logging.EventLog": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "Qn0FWPMiQzM4GQEEXxrJbh3vp3I9wrAgpMcsVH36+6FTRGXaqtwHDgf/2030FUJ4OuNSpOeIRh+9kCZGDDsfGg==",
        "dependencies": {
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12",
          "Microsoft.Extensions.Logging": "10.0.12",
          "Microsoft.Extensions.Logging.Abstractions": "10.0.12",
          "Microsoft.Extensions.Options": "10.0.12",
          "System.Diagnostics.EventLog": "10.0.12"
        }
      },
      "Microsoft.Extensions.Logging.EventSource": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "nKpYoiUdBu8fdLwDxj/fjjGn//7/VwRLzujtMq99/pExrswMXOz+80hbB98QxrD8qPt9oWlFpEVrN9OBKOP7RQ==",
        "dependencies": {
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12",
          "Microsoft.Extensions.Logging": "10.0.12",
          "Microsoft.Extensions.Logging.Abstractions": "10.0.12",
          "Microsoft.Extensions.Options": "10.0.12",
          "Microsoft.Extensions.Primitives": "10.0.12"
        }
      },
      "Microsoft.Extensions.Options": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "TDYD33TSRpXKZWlmTXNlj5kCihxatmv2Ec1u6C+bMYLphCS7PoSLE9Pjd/nunDoE7yETk+LLKjVJX78HYtWjpA==",
        "dependencies": {
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12",
          "Microsoft.Extensions.Primitives": "10.0.12"
        }
      },
      "Microsoft.Extensions.Options.ConfigurationExtensions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "rqpu4qj5WE9x1IHGXSIgHBKi7IUlQaHyp4aXCYIanG2OghlUMFZpZTgExaXwcvmLAJHsxKQWMPpc7D2WIbCVtA==",
        "dependencies": {
          "Microsoft.Extensions.Configuration.Abstractions": "10.0.12",
          "Microsoft.Extensions.Configuration.Binder": "10.0.12",
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12",
          "Microsoft.Extensions.Options": "10.0.12",
          "Microsoft.Extensions.Primitives": "10.0.12"
        }
      },
      "Microsoft.Extensions.Primitives": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "dYfCLR52UA+3DL7C4I/pvSaRPkNqxrUAQmbFL2u0zvYKKzqgrFCJl08Df+F1aYc8leu9JvpC9bsURUdpExcBXQ=="
      },
      "Npgsql": {
        "type": "Transitive",
        "resolved": "10.0.3",
        "contentHash": "7nb5YzXuvWWJxB0J8DiyL3we+X4FOctZrt0fIBnucOIaIevFEEwGQVZKtiu9olXdlNAK1eNgqSral6r/jlhI4w==",
        "dependencies": {
          "Microsoft.Extensions.Logging.Abstractions": "10.0.0"
        }
      },
      "System.Diagnostics.EventLog": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "sOZM+VyRj1pg/ItlHsvrSbjws6oGqZveTzTNBGZ9ziwRDyKsOF3ub6vhvOdxotCIqtlnyHAIwP5sLNvgiZC+pQ=="
      },
      "pos.commercial": {
        "type": "Project",
        "dependencies": {
          "Pos.Commercial.Contracts": "[1.0.0, )"
        }
      },
      "pos.commercial.contracts": {
        "type": "Project"
      },
      "pos.commercial.infrastructure": {
        "type": "Project",
        "dependencies": {
          "Microsoft.EntityFrameworkCore": "[10.0.12, )",
          "Npgsql.EntityFrameworkCore.PostgreSQL": "[10.0.3, )",
          "Pos.Commercial": "[1.0.0, )",
          "Pos.Commercial.Contracts": "[1.0.0, )"
        }
      },
      "Microsoft.EntityFrameworkCore": {
        "type": "CentralTransitive",
        "requested": "[10.0.12, )",
        "resolved": "10.0.12",
        "contentHash": "e7OrVN8U5yr4kuwdTHWBHGVQIVsGfMkAr0Ej1/BnrS989Q0XBVANpIzNZ2bc1GvMZ0/XwMt5InTnmKskxGy99Q==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore.Abstractions": "10.0.12",
          "Microsoft.EntityFrameworkCore.Analyzers": "10.0.12",
          "Microsoft.Extensions.Caching.Memory": "10.0.12",
          "Microsoft.Extensions.Logging": "10.0.12"
        }
      },
      "Microsoft.EntityFrameworkCore.Relational": {
        "type": "CentralTransitive",
        "requested": "[10.0.12, )",
        "resolved": "10.0.12",
        "contentHash": "OiHmr8XzX96dbgMsYGe8qoqg4KxibdZG2r0QUVJBGktFInOp8IrABe8jvcbo5hrqeWfbwpK7fCEBiEPbY/ik4A==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore": "10.0.12",
          "Microsoft.Extensions.Caching.Memory": "10.0.12",
          "Microsoft.Extensions.Configuration.Abstractions": "10.0.12",
          "Microsoft.Extensions.Logging": "10.0.12"
        }
      },
      "Npgsql.EntityFrameworkCore.PostgreSQL": {
        "type": "CentralTransitive",
        "requested": "[10.0.3, )",
        "resolved": "10.0.3",
        "contentHash": "IPGrrZnRkuW7OlHDhUESZz4G5DLkW7Nej/O3Cx+0iTsgyU5XJxBgpsvTHLloo3WWuAKKbDHXBvWPVkX1deRh1Q==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore": "[10.0.4, 11.0.0)",
          "Microsoft.EntityFrameworkCore.Relational": "[10.0.4, 11.0.0)",
          "Npgsql": "10.0.3"
        }
      }
    }
  }
}
```

## Untracked file: src/Pos.Commercial/Modules/IdentityAccess/IdentityAccess.cs
```
using Pos.Commercial.Contracts;

namespace Pos.Commercial.Modules.IdentityAccess;

public sealed record RegisterVerifiedIdentityCommand(
    string Issuer,
    string Subject,
    string Email,
    bool EmailVerified,
    CorrelationId CorrelationId);

public sealed record RegisterVerifiedIdentityResult(AccountId AccountId, bool Created);

public interface IIdentityAccessStore
{
    Task<RegisterVerifiedIdentityResult> LinkVerifiedIdentityAsync(
        string issuer,
        string subject,
        string normalizedEmail,
        string displayEmail,
        CorrelationId correlationId,
        CancellationToken cancellationToken = default);
}

public sealed class RegisterVerifiedIdentityHandler(IIdentityAccessStore store)
{
    public async Task<RegisterVerifiedIdentityResult> HandleAsync(
        RegisterVerifiedIdentityCommand command,
        CancellationToken cancellationToken = default)
    {
        if (!command.EmailVerified)
            throw new EmailVerificationRequiredException();

        var issuer = NormalizeRequired(command.Issuer, 512, "issuer");
        var subject = NormalizeRequired(command.Subject, 512, "subject");
        var email = NormalizeEmail(command.Email);

        return await store.LinkVerifiedIdentityAsync(
            issuer,
            subject,
            email,
            command.Email.Trim(),
            command.CorrelationId,
            cancellationToken);
    }

    private static string NormalizeRequired(string value, int maxLength, string name)
    {
        var normalized = value?.Trim() ?? string.Empty;
        if (normalized.Length is 0 || normalized.Length > maxLength)
            throw new InvalidExternalIdentityException(name);
        return normalized;
    }

    private static string NormalizeEmail(string value)
    {
        var normalized = value?.Trim().ToUpperInvariant() ?? string.Empty;
        if (normalized.Length is < 3 or > 320 || !normalized.Contains('@'))
            throw new InvalidExternalIdentityException("email");
        return normalized;
    }
}

public sealed class EmailVerificationRequiredException : Exception;

public sealed class InvalidExternalIdentityException(string field)
    : Exception($"Invalid external identity field: {field}.");

public enum IdentityFailureCategory { VerificationRequired, InvalidResponse, ProviderUnavailable }

public static class IdentityFailureClassifier
{
    public static IdentityFailureCategory Classify(Exception? failure) => failure switch
    {
        EmailVerificationRequiredException => IdentityFailureCategory.VerificationRequired,
        InvalidExternalIdentityException => IdentityFailureCategory.InvalidResponse,
        _ => IdentityFailureCategory.ProviderUnavailable
    };
}

```

## Untracked file: src/Pos.Commercial/Modules/Platform/SafeReturnIntent.cs
```
namespace Pos.Commercial.Modules.Platform;

public static class SafeReturnIntent
{
    public const int MaxLength = 1024;
    public const string DefaultPath = "/portal";

    private static readonly string[] AllowedPrefixes =
    [
        "/fit", "/offers", "/trial", "/activation", "/support", "/portal"
    ];

    public static bool TryNormalize(string? candidate, out string destination)
    {
        destination = DefaultPath;
        if (string.IsNullOrWhiteSpace(candidate)) return true;

        var value = candidate.Trim();
        if (value.Length > MaxLength || !value.StartsWith('/') ||
            value.StartsWith("//", StringComparison.Ordinal) ||
            value.StartsWith("/\\", StringComparison.Ordinal) ||
            value.Contains('\r') || value.Contains('\n') ||
            Uri.TryCreate(value, UriKind.Absolute, out _))
            return false;

        var path = value.Split('?', '#')[0];
        if (!AllowedPrefixes.Any(prefix =>
                path.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase)))
            return false;

        destination = value;
        return true;
    }
}

```

## Untracked file: src/Pos.Commercial/Pos.Commercial.csproj
```
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\Pos.Commercial.Contracts\Pos.Commercial.Contracts.csproj" />
  </ItemGroup>
</Project>

```

## Untracked file: src/Pos.Commercial/packages.lock.json
```
{
  "version": 2,
  "dependencies": {
    "net10.0": {
      "pos.commercial.contracts": {
        "type": "Project"
      }
    }
  }
}
```

## Untracked file: tests/Pos.Commercial.E2E.Tests/Pos.Commercial.E2E.Tests.csproj
```
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <IsTestProject>true</IsTestProject>
    <IsPackable>false</IsPackable>
  </PropertyGroup>
  <ItemGroup>
    <Using Include="Xunit" />
  </ItemGroup>
  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
    <PackageReference Include="Deque.AxeCore.Playwright" />
    <PackageReference Include="Microsoft.IdentityModel.JsonWebTokens" />
    <PackageReference Include="Microsoft.NET.Test.Sdk" />
    <PackageReference Include="Microsoft.Playwright" />
    <PackageReference Include="Testcontainers.PostgreSql" />
    <PackageReference Include="xunit" />
    <PackageReference Include="xunit.runner.visualstudio" PrivateAssets="all" />
    <ProjectReference Include="..\..\src\Pos.Commercial.Infrastructure\Pos.Commercial.Infrastructure.csproj" />
  </ItemGroup>
</Project>

```

## Untracked file: tests/Pos.Commercial.E2E.Tests/RegistrationJourneyTests.cs
```
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Deque.AxeCore.Playwright;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Playwright;
using Pos.Commercial.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace Pos.Commercial.E2E.Tests;

public sealed class RegistrationJourneyTests
{
    [Fact]
    public async Task Registration_matrix_and_accessibility_contract_pass_in_a_real_browser()
    {
        await using var environment = await CommercialEnvironment.StartAsync();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge", Headless = true });

        await VerifiedRegistrationIsIdempotentAndReplaySafe(browser, environment);
        await UnverifiedAndProviderFailuresCreateNoSession(browser, environment);
        await UnsafeReturnIntentIsRejected(browser, environment);
        await ResponsiveAccessibleStates(browser, environment);

        var logs = environment.ProcessLog;
        Assert.DoesNotContain(environment.Issuer.LastCode ?? "code-secret", logs, StringComparison.Ordinal);
        Assert.DoesNotContain("owner@example.vn", logs, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("id_token", logs, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task VerifiedRegistrationIsIdempotentAndReplaySafe(IBrowser browser, CommercialEnvironment environment)
    {
        await using var context = await browser.NewContextAsync(new() { ViewportSize = new() { Width = 390, Height = 844 } });
        var page = await context.NewPageAsync();
        await page.GotoAsync(environment.AppUrl + "/account/register?returnUrl=%2Ffit%2Fresume");
        var action = page.GetByRole(AriaRole.Button, new() { Name = "Tiếp tục đăng ký an toàn" });
        await action.FocusAsync();
        Assert.True(await action.EvaluateAsync<bool>("element => element === document.activeElement"));
        await page.Keyboard.PressAsync("Enter");
        await page.WaitForURLAsync("**/fit/resume");
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Tiếp tục hành trình" })).ToBeVisibleAsync();

        var cookie = Assert.Single(await context.CookiesAsync(), x => x.Name == "__Host-bb-commercial");
        Assert.True(cookie.HttpOnly);
        Assert.True(cookie.Secure);
        Assert.Equal(SameSiteAttribute.Lax, cookie.SameSite);
        Assert.DoesNotContain("owner", cookie.Value, StringComparison.OrdinalIgnoreCase);

        await using (var db = environment.CreateDb())
        {
            Assert.Equal(1, await db.CustomerAccounts.CountAsync());
            Assert.Equal(1, await db.FederatedIdentityLinks.CountAsync());
            Assert.Equal(1, await db.ServerSessions.CountAsync());
        }

        var callback = Assert.IsType<string>(environment.Issuer.LastCallback);
        await page.GotoAsync(callback);
        await page.WaitForURLAsync("**/account/registration-failed**");
        await Assertions.Expect(page.GetByText("Không có phiên đăng nhập nào được tạo")).ToBeVisibleAsync();
        await using var afterReplay = environment.CreateDb();
        Assert.Equal(1, await afterReplay.CustomerAccounts.CountAsync());
        Assert.Equal(1, await afterReplay.FederatedIdentityLinks.CountAsync());
    }

    private static async Task UnverifiedAndProviderFailuresCreateNoSession(IBrowser browser, CommercialEnvironment environment)
    {
        foreach (var scenario in new[] { FakeOidcMode.Unverified, FakeOidcMode.ProviderFailure })
        {
            environment.Issuer.Mode = scenario;
            await using var context = await browser.NewContextAsync();
            var page = await context.NewPageAsync();
            await page.GotoAsync(environment.AppUrl + "/account/register?returnUrl=%2Ftrial");
            await page.GetByRole(AriaRole.Button, new() { Name = "Tiếp tục đăng ký an toàn" }).ClickAsync();
            await page.WaitForURLAsync("**/account/registration-failed**");
            await Assertions.Expect(page.GetByText("Không có phiên đăng nhập nào được tạo")).ToBeVisibleAsync();
            Assert.DoesNotContain((await context.CookiesAsync()), x => x.Name == "__Host-bb-commercial");
        }
        environment.Issuer.Mode = FakeOidcMode.Verified;
        await using var db = environment.CreateDb();
        Assert.Equal(1, await db.CustomerAccounts.CountAsync());
    }

    private static async Task UnsafeReturnIntentIsRejected(IBrowser browser, CommercialEnvironment environment)
    {
        await using var context = await browser.NewContextAsync();
        var page = await context.NewPageAsync();
        var response = await page.GotoAsync(environment.AppUrl + "/account/register?returnUrl=https%3A%2F%2Fevil.example");
        Assert.Equal(200, response?.Status);
        var post = await page.RunAndWaitForResponseAsync(
            () => page.GetByRole(AriaRole.Button, new() { Name = "Tiếp tục đăng ký an toàn" }).ClickAsync(),
            response => response.Url.EndsWith("/account/register", StringComparison.Ordinal));
        Assert.Equal(400, post.Status);
        await Assertions.Expect(page.GetByText("identity.registration.invalid")).ToBeVisibleAsync();
    }

    private static async Task ResponsiveAccessibleStates(IBrowser browser, CommercialEnvironment environment)
    {
        foreach (var width in new[] { 320, 390, 1024, 1440 })
        {
            await using var context = await browser.NewContextAsync(new()
            {
                ViewportSize = new() { Width = width, Height = 900 },
                ReducedMotion = ReducedMotion.Reduce
            });
            var page = await context.NewPageAsync();
            await page.GotoAsync(environment.AppUrl + "/account/register");
            await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Tạo tài khoản" })).ToBeVisibleAsync();
            Assert.False(await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > document.documentElement.clientWidth"));
            var axe = await page.RunAxe();
            Assert.DoesNotContain(axe.Violations, x => x.Impact is "critical" or "serious");
            if (width == 1024)
            {
                await page.EvaluateAsync("() => document.documentElement.style.zoom = '2'");
                Assert.False(await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > document.documentElement.clientWidth"));
            }
        }
    }
}

internal enum FakeOidcMode { Verified, Unverified, ProviderFailure }

internal sealed class FakeOidcIssuer : IAsyncDisposable
{
    private readonly RSA _rsa = RSA.Create(2048);
    private readonly ConcurrentDictionary<string, (string Nonce, string Challenge)> _codes = new();
    private WebApplication? _app;
    public string Url { get; }
    public FakeOidcMode Mode { get; set; }
    public string? LastCode { get; private set; }
    public string? LastCallback { get; private set; }

    public FakeOidcIssuer(int port) => Url = $"http://localhost:{port}";

    public async Task StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls(Url);
        _app = builder.Build();
        _app.MapGet("/.well-known/openid-configuration", () => Results.Json(new
        {
            issuer = Url, authorization_endpoint = Url + "/authorize", token_endpoint = Url + "/token",
            jwks_uri = Url + "/keys", response_types_supported = new[] { "code" },
            subject_types_supported = new[] { "public" }, id_token_signing_alg_values_supported = new[] { "RS256" },
            token_endpoint_auth_methods_supported = new[] { "client_secret_post", "client_secret_basic" }
        }));
        _app.MapGet("/keys", () =>
        {
            var parameters = _rsa.ExportParameters(false);
            return Results.Json(new { keys = new[] { new { kty = "RSA", use = "sig", kid = "e2e-key", alg = "RS256", n = Base64UrlEncoder.Encode(parameters.Modulus), e = Base64UrlEncoder.Encode(parameters.Exponent) } } });
        });
        _app.MapGet("/authorize", (HttpRequest request) =>
        {
            var redirect = request.Query["redirect_uri"].ToString();
            var state = request.Query["state"].ToString();
            if (Mode == FakeOidcMode.ProviderFailure)
            {
                LastCallback = $"{redirect}?error=server_error&state={Uri.EscapeDataString(state)}";
                return Results.Redirect(LastCallback);
            }
            var code = "code-secret-" + Guid.NewGuid().ToString("N");
            LastCode = code;
            _codes[code] = (request.Query["nonce"].ToString(), request.Query["code_challenge"].ToString());
            LastCallback = $"{redirect}?code={Uri.EscapeDataString(code)}&state={Uri.EscapeDataString(state)}";
            return Results.Redirect(LastCallback);
        });
        _app.MapPost("/token", async (HttpRequest request) =>
        {
            var form = await request.ReadFormAsync();
            var code = form["code"].ToString();
            if (!_codes.TryRemove(code, out var pending)) return Results.BadRequest(new { error = "invalid_grant" });
            var challenge = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(form["code_verifier"].ToString())));
            if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(challenge), Encoding.ASCII.GetBytes(pending.Challenge)))
                return Results.BadRequest(new { error = "invalid_grant" });
            var claims = new Dictionary<string, object>
            {
                ["sub"] = "customer-subject-1", ["email"] = "owner@example.vn",
                ["email_verified"] = Mode == FakeOidcMode.Verified, ["nonce"] = pending.Nonce
            };
            var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Issuer = Url, Audience = "commercial-e2e", Claims = claims,
                IssuedAt = DateTime.UtcNow, Expires = DateTime.UtcNow.AddMinutes(5),
                SigningCredentials = new(new RsaSecurityKey(_rsa) { KeyId = "e2e-key" }, SecurityAlgorithms.RsaSha256)
            });
            return Results.Json(new { access_token = "access-secret-e2e", token_type = "Bearer", expires_in = 300, id_token = token });
        });
        await _app.StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null) await _app.DisposeAsync();
        _rsa.Dispose();
    }
}

internal sealed class CommercialEnvironment : IAsyncDisposable
{
    private readonly PostgreSqlContainer _postgres;
    private readonly Process _process;
    private readonly StringBuilder _processLog;
    public string AppUrl { get; }
    public FakeOidcIssuer Issuer { get; }
    public string ProcessLog => _processLog.ToString();
    private readonly DbContextOptions<CommercialDbContext> _options;

    private CommercialEnvironment(PostgreSqlContainer postgres, Process process, StringBuilder processLog,
        string appUrl, FakeOidcIssuer issuer, DbContextOptions<CommercialDbContext> options) =>
        (_postgres, _process, _processLog, AppUrl, Issuer, _options) = (postgres, process, processLog, appUrl, issuer, options);

    public static async Task<CommercialEnvironment> StartAsync()
    {
        var root = FindRoot();
        var postgres = new PostgreSqlBuilder("postgres:18.0-alpine").Build();
        await postgres.StartAsync();
        var options = new DbContextOptionsBuilder<CommercialDbContext>()
            .UseNpgsql(postgres.GetConnectionString(), x => x.MigrationsAssembly(typeof(CommercialDbContext).Assembly.FullName)).Options;
        await using (var db = new CommercialDbContext(options)) await db.Database.MigrateAsync();

        var issuer = new FakeOidcIssuer(FreePort());
        await issuer.StartAsync();
        var appUrl = $"http://localhost:{FreePort()}";
        var assembly = Path.Combine(root, "src", "Pos.Commercial.Web", "bin", "Release", "net10.0", "Pos.Commercial.Web.dll");
        var start = new ProcessStartInfo("dotnet", $"\"{assembly}\" --urls {appUrl}")
        {
            WorkingDirectory = root, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Testing";
        start.Environment["POS_COMMERCIAL_DATABASE"] = postgres.GetConnectionString();
        start.Environment["Commercial__Oidc__Authority"] = issuer.Url;
        start.Environment["Commercial__Oidc__ClientId"] = "commercial-e2e";
        start.Environment["Commercial__Oidc__ClientSecret"] = "client-secret-e2e";
        start.Environment["Logging__LogLevel__Default"] = "Warning";
        var processLog = new StringBuilder();
        var process = Process.Start(start) ?? throw new InvalidOperationException("Commercial Web did not start.");
        process.OutputDataReceived += (_, args) => { if (args.Data is not null) processLog.AppendLine(args.Data); };
        process.ErrorDataReceived += (_, args) => { if (args.Data is not null) processLog.AppendLine(args.Data); };
        process.BeginOutputReadLine(); process.BeginErrorReadLine();
        using var client = new HttpClient();
        var deadline = DateTimeOffset.UtcNow.AddSeconds(45);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (process.HasExited) throw new InvalidOperationException("Commercial Web exited: " + processLog);
            try { if ((await client.GetAsync(appUrl + "/health/ready")).IsSuccessStatusCode) break; } catch (HttpRequestException) { }
            await Task.Delay(200);
        }
        if (DateTimeOffset.UtcNow >= deadline) throw new TimeoutException("Commercial Web readiness timed out: " + processLog);
        return new(postgres, process, processLog, appUrl, issuer, options);
    }

    public CommercialDbContext CreateDb() => new(_options);

    public async ValueTask DisposeAsync()
    {
        if (!_process.HasExited) { _process.Kill(true); await _process.WaitForExitAsync(); }
        _process.Dispose();
        await Issuer.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    private static int FreePort() { using var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(); return ((IPEndPoint)listener.LocalEndpoint).Port; }
    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Pos.slnx"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}

```

## Untracked file: tests/Pos.Commercial.E2E.Tests/packages.lock.json
```
{
  "version": 2,
  "dependencies": {
    "net10.0": {
      "Deque.AxeCore.Playwright": {
        "type": "Direct",
        "requested": "[4.13.0, )",
        "resolved": "4.13.0",
        "contentHash": "tqzqVEsQfVg4fmx9/AkbgYjVMYHHOGI7WkTznKuP8ayi0uaBcd+2skOfxnVdUBlEhpHdu9stzxOZ6uPVhIS2JA==",
        "dependencies": {
          "Deque.AxeCore.Commons": "4.13.0",
          "Microsoft.Playwright": "1.20.2",
          "System.IO.Abstractions": "17.0.24"
        }
      },
      "Microsoft.IdentityModel.JsonWebTokens": {
        "type": "Direct",
        "requested": "[8.19.2, )",
        "resolved": "8.19.2",
        "contentHash": "ui3fuBT4fs8kdKfBthI4NzLYIBIneEVS8UrL1JVBzAn80UiKmngBBi0BEByE7n/9c+EElcfFlCMFFTqpkBSLNA==",
        "dependencies": {
          "Microsoft.IdentityModel.Tokens": "8.19.2"
        }
      },
      "Microsoft.NET.Test.Sdk": {
        "type": "Direct",
        "requested": "[18.9.0, )",
        "resolved": "18.9.0",
        "contentHash": "xIzVXa/VpKXqDWzyC/5Hw8JbFY5u9k3Jc53CpcjBiOXvkQGio484LD9FNwOiGUSMDcYL3Rcw9sNgGi5WrswlPQ==",
        "dependencies": {
          "Microsoft.CodeCoverage": "18.9.0",
          "Microsoft.TestPlatform.TestHost": "18.9.0"
        }
      },
      "Microsoft.Playwright": {
        "type": "Direct",
        "requested": "[1.62.0, )",
        "resolved": "1.62.0",
        "contentHash": "cos6dmHPcMpS6bXw2WEgoXb8KXwMhs3c5L0P/cUf2rdUpjVA3g3u+KiSpVp2VCzsXymRpy2tFHqm+Wnz7s5VhQ==",
        "dependencies": {
          "Microsoft.Bcl.AsyncInterfaces": "6.0.0",
          "System.ComponentModel.Annotations": "5.0.0"
        }
      },
      "Testcontainers.PostgreSql": {
        "type": "Direct",
        "requested": "[4.15.0, )",
        "resolved": "4.15.0",
        "contentHash": "45ZvqAzrh9BoI15Z4id7WEfhk1pVKqVeAX76aef8fR5ScglD75fSQtYuXhKFx4kIcgRL5aLKt3pRiqCVIgsL9g==",
        "dependencies": {
          "Testcontainers": "4.15.0"
        }
      },
      "xunit": {
        "type": "Direct",
        "requested": "[2.9.3, )",
        "resolved": "2.9.3",
        "contentHash": "TlXQBinK35LpOPKHAqbLY4xlEen9TBafjs0V5KnA4wZsoQLQJiirCR4CbIXvOH8NzkW4YeJKP5P/Bnrodm0h9Q==",
        "dependencies": {
          "xunit.analyzers": "1.18.0",
          "xunit.assert": "2.9.3",
          "xunit.core": "[2.9.3]"
        }
      },
      "xunit.runner.visualstudio": {
        "type": "Direct",
        "requested": "[4.0.0, )",
        "resolved": "4.0.0",
        "contentHash": "kzLFyBYUnoidpGOXvpNOfIo8C92gVgVR6X8ncHwhcrDYugiOut5rrhDkr0L3cWHd7J2pKXf6LgaeXoBBDlx1ag=="
      },
      "BouncyCastle.Cryptography": {
        "type": "Transitive",
        "resolved": "2.7.0",
        "contentHash": "U+12df8UEWHgBi04YVf/Lgi2dy3SItlIYvHjjEVa/BngCQIzDCDRBk50DDByCfDvSbe5pRNFr3b7UrVK2kMcLw=="
      },
      "Deque.AxeCore.Commons": {
        "type": "Transitive",
        "resolved": "4.13.0",
        "contentHash": "roq2z6OmKY4KVXGj1lSigUbjE7DnIcYLqPOVcnWrusS6CI7oB6/He8Oo3ZO/TCOlnaTS1hkJOuKPwL+PyhyC6w==",
        "dependencies": {
          "NewtonSoft.Json": "13.0.1"
        }
      },
      "Docker.DotNet.Enhanced": {
        "type": "Transitive",
        "resolved": "4.3.3",
        "contentHash": "nGicLwvd42FhRk+khY5uS6cx49ErNdwYKnYBg0F4m4BDKLp/R77AVmmN9xAiqI3W/wN5ZCHkdUhgxf5ORkZuFQ==",
        "dependencies": {
          "Docker.DotNet.Enhanced.Handler.Abstractions": "4.3.3",
          "Docker.DotNet.Enhanced.LegacyHttp": "4.3.3",
          "Docker.DotNet.Enhanced.NPipe": "4.3.3",
          "Docker.DotNet.Enhanced.NativeHttp": "4.3.3",
          "Docker.DotNet.Enhanced.Unix": "4.3.3"
        }
      },
      "Docker.DotNet.Enhanced.Handler.Abstractions": {
        "type": "Transitive",
        "resolved": "4.3.3",
        "contentHash": "9Cp8hOgtynixcDoAs9lnEaQosluojSYmiW3fsLsLIVfZjlq/fznSIZNUhnmyT4Xo1Iyuok/y49WL/25O47u0Pw=="
      },
      "Docker.DotNet.Enhanced.LegacyHttp": {
        "type": "Transitive",
        "resolved": "4.3.3",
        "contentHash": "7j3M16emv9PAQN7VwFn23xLYNj8GJmwPOcogveHkaWnOCqiC+anRaNKQwqIBNApM1AuwZKivehTKTPmmrjUUnw==",
        "dependencies": {
          "Docker.DotNet.Enhanced.Handler.Abstractions": "4.3.3"
        }
      },
      "Docker.DotNet.Enhanced.NativeHttp": {
        "type": "Transitive",
        "resolved": "4.3.3",
        "contentHash": "iNzK+jRFeEMobSA7l/h4ARwCKOOefOWtVN5/RB0ft6/6H6IQXvVUuOgGyZAjYLBT7TsyClRYno2B904f3dtBuQ==",
        "dependencies": {
          "Docker.DotNet.Enhanced.Handler.Abstractions": "4.3.3"
        }
      },
      "Docker.DotNet.Enhanced.NPipe": {
        "type": "Transitive",
        "resolved": "4.3.3",
        "contentHash": "ZTLYufuEfY0e6qLOgeH9QgXx2KYuoABRVaY5A8rsggyLgYqbDj9rCRfVAhHPCUv83S7pVxDHy+Tvm/BnxjWVpg==",
        "dependencies": {
          "Docker.DotNet.Enhanced.Handler.Abstractions": "4.3.3"
        }
      },
      "Docker.DotNet.Enhanced.Unix": {
        "type": "Transitive",
        "resolved": "4.3.3",
        "contentHash": "ypo8qNbmvHw1t9VfpRTMogCw2vht6VjkXzlGYUUeP2H2bf83USURdla1maW1njn2oq2rfLUFOGMfmt+A37QU2w==",
        "dependencies": {
          "Docker.DotNet.Enhanced.Handler.Abstractions": "4.3.3"
        }
      },
      "Docker.DotNet.Enhanced.X509": {
        "type": "Transitive",
        "resolved": "4.3.3",
        "contentHash": "oBDibWezEv4hgj3RIQxI3DVcxkNV1MdrD0d/jhjUu+h3DL+qc0wlkQva15kkwMatXmC/hWp1VP0DMoFXe+BmEw==",
        "dependencies": {
          "Docker.DotNet.Enhanced.Handler.Abstractions": "4.3.3"
        }
      },
      "Microsoft.Bcl.AsyncInterfaces": {
        "type": "Transitive",
        "resolved": "6.0.0",
        "contentHash": "UcSjPsst+DfAdJGVDsu346FX0ci0ah+lw3WRtn18NUwEqRt70HaOQ7lI72vy3+1LxtqI3T5GWwV39rQSrCzAeg=="
      },
      "Microsoft.Bcl.Cryptography": {
        "type": "Transitive",
        "resolved": "10.0.2",
        "contentHash": "LG9Yll3B5aNpxv0+D47g6LiOiKBIlodhcHdQwcYzo8VeexFLGqx5ymetmA2aBRyo9cCcWsQWrFsdbsr8LvmWDw=="
      },
      "Microsoft.CodeCoverage": {
        "type": "Transitive",
        "resolved": "18.9.0",
        "contentHash": "MtegCIKGuG0r/LCdIjoR1HgzCGIUBhR3aNdbtQpts5vMXQuqBDZ2Jsd2uFKoHFM2XrQV6ZrDf3F5oLi3SLTp8w=="
      },
      "Microsoft.EntityFrameworkCore.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "kDrux7T6C3V/YYYe2LXr7x6AEsVyq5Y2YoTE9er1SwbDtap3z1g8RgxNh5eKQVyB4T+DKvBBJ4Ezd/VZzJQJZg=="
      },
      "Microsoft.EntityFrameworkCore.Analyzers": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "Kd4o2oO1A6dfKxjz5LS16QyLtpCFTUiFWwmBABETAXRsSImBdRdWeKjSgbbRhAMiV3a3/nWr95ZtzClT4uaADQ=="
      },
      "Microsoft.IdentityModel.Abstractions": {
        "type": "Transitive",
        "resolved": "8.19.2",
        "contentHash": "HJbo/lnSfNHUfphPRT910poQc4T2/9+8svFLvzuaYHGAOJ2Tu+oEDqpX0BVP3BJ4OuUM1kylEKyaiX2fCAK3Cw=="
      },
      "Microsoft.IdentityModel.Logging": {
        "type": "Transitive",
        "resolved": "8.19.2",
        "contentHash": "r5YLDIxGOnkVJHrqXv/iD1FM1CgGrQOdriXuvuWvTPmKbnGANhEysq9XKmN6IHjf2a+9bAGEpnoRBsAQlvJU5w==",
        "dependencies": {
          "Microsoft.IdentityModel.Abstractions": "8.19.2"
        }
      },
      "Microsoft.IdentityModel.Tokens": {
        "type": "Transitive",
        "resolved": "8.19.2",
        "contentHash": "GtPC1S02uH1gOO4fQ+zRysIicKmEXaYFP8PIkdJYXqMyruYhopre4ozVHp0XiDSA0+GJvOZH9prxCPvgBMg4Ww==",
        "dependencies": {
          "Microsoft.Bcl.Cryptography": "10.0.2",
          "Microsoft.IdentityModel.Logging": "8.19.2"
        }
      },
      "Microsoft.TestPlatform.ObjectModel": {
        "type": "Transitive",
        "resolved": "18.9.0",
        "contentHash": "Fz/qXC52VXXopzHj7v2reCKcCqSxkTDCkEDfkNAH0vni/7qK/KLMiEYtRmnUanxO2F2g2zZZ60qCpxF0AF7URA=="
      },
      "Microsoft.TestPlatform.TestHost": {
        "type": "Transitive",
        "resolved": "18.9.0",
        "contentHash": "Oq+Pma/J86aZL72t71bcESvDszDsTjUfl6PIsuDdPoKTHZfNMhKamCfLD5fKx51W/u0KozXtJo2/3fnt0sgPxg==",
        "dependencies": {
          "Microsoft.TestPlatform.ObjectModel": "18.9.0"
        }
      },
      "Newtonsoft.Json": {
        "type": "Transitive",
        "resolved": "13.0.1",
        "contentHash": "ppPFpBcvxdsfUonNcvITKqLl3bqxWbDCZIzDWHzjpdAHRFfZe0Dw9HmA0+za13IdyrgJwpkDTDA9fHaxOrt20A=="
      },
      "Npgsql": {
        "type": "Transitive",
        "resolved": "10.0.3",
        "contentHash": "7nb5YzXuvWWJxB0J8DiyL3we+X4FOctZrt0fIBnucOIaIevFEEwGQVZKtiu9olXdlNAK1eNgqSral6r/jlhI4w=="
      },
      "SharpZipLib": {
        "type": "Transitive",
        "resolved": "1.4.2",
        "contentHash": "yjj+3zgz8zgXpiiC3ZdF/iyTBbz2fFvMxZFEBPUcwZjIvXOf37Ylm+K58hqMfIBt5JgU/Z2uoUS67JmTLe973A=="
      },
      "SSH.NET": {
        "type": "Transitive",
        "resolved": "2026.0.0",
        "contentHash": "Yu9dirPq8l3oaat0+OQ7K0nUf5MmYltpia5UGqsApTG4zTPvBC1cxbNnC3NERij26dUST0A3Ef1QdHSn5ArbWQ==",
        "dependencies": {
          "BouncyCastle.Cryptography": "2.7.0"
        }
      },
      "System.ComponentModel.Annotations": {
        "type": "Transitive",
        "resolved": "5.0.0",
        "contentHash": "dMkqfy2el8A8/I76n2Hi1oBFEbG1SfxD2l5nhwXV3XjlnOmwxJlQbYpJH4W51odnU9sARCSAgv7S3CyAFMkpYg=="
      },
      "System.IO.Abstractions": {
        "type": "Transitive",
        "resolved": "17.0.24",
        "contentHash": "hA7bacntMiZv1Yf9xtjwl/GP3GT1mG84QxhAk7ijAUD0pJhJaVVwXScE13vMpXnNtlaRDW6SeyZdWg2j2qrh4w=="
      },
      "Testcontainers": {
        "type": "Transitive",
        "resolved": "4.15.0",
        "contentHash": "8tCZKMm++C/9dHIr8lsE1iDBIBmthbo2XlGFDr4gorT1vgZrJwU36fNkCGuX7h7V39rpQoTK/aG+FhJz3jhY3A==",
        "dependencies": {
          "Docker.DotNet.Enhanced": "4.3.3",
          "Docker.DotNet.Enhanced.X509": "4.3.3",
          "SSH.NET": "2026.0.0",
          "SharpZipLib": "1.4.2"
        }
      },
      "xunit.abstractions": {
        "type": "Transitive",
        "resolved": "2.0.3",
        "contentHash": "pot1I4YOxlWjIb5jmwvvQNbTrZ3lJQ+jUGkGjWE3hEFM0l5gOnBWS+H3qsex68s5cO52g+44vpGzhAt+42vwKg=="
      },
      "xunit.analyzers": {
        "type": "Transitive",
        "resolved": "1.18.0",
        "contentHash": "OtFMHN8yqIcYP9wcVIgJrq01AfTxijjAqVDy/WeQVSyrDC1RzBWeQPztL49DN2syXRah8TYnfvk035s7L95EZQ=="
      },
      "xunit.assert": {
        "type": "Transitive",
        "resolved": "2.9.3",
        "contentHash": "/Kq28fCE7MjOV42YLVRAJzRF0WmEqsmflm0cfpMjGtzQ2lR5mYVj1/i0Y8uDAOLczkL3/jArrwehfMD0YogMAA=="
      },
      "xunit.core": {
        "type": "Transitive",
        "resolved": "2.9.3",
        "contentHash": "BiAEvqGvyme19wE0wTKdADH+NloYqikiU0mcnmiNyXaF9HyHmE6sr/3DC5vnBkgsWaE6yPyWszKSPSApWdRVeQ==",
        "dependencies": {
          "xunit.extensibility.core": "[2.9.3]",
          "xunit.extensibility.execution": "[2.9.3]"
        }
      },
      "xunit.extensibility.core": {
        "type": "Transitive",
        "resolved": "2.9.3",
        "contentHash": "kf3si0YTn2a8J8eZNb+zFpwfoyvIrQ7ivNk5ZYA5yuYk1bEtMe4DxJ2CF/qsRgmEnDr7MnW1mxylBaHTZ4qErA==",
        "dependencies": {
          "xunit.abstractions": "2.0.3"
        }
      },
      "xunit.extensibility.execution": {
        "type": "Transitive",
        "resolved": "2.9.3",
        "contentHash": "yMb6vMESlSrE3Wfj7V6cjQ3S4TXdXpRqYeNEI3zsX31uTsGMJjEw6oD5F5u1cHnMptjhEECnmZSsPxB6ChZHDQ==",
        "dependencies": {
          "xunit.extensibility.core": "[2.9.3]"
        }
      },
      "pos.commercial": {
        "type": "Project",
        "dependencies": {
          "Pos.Commercial.Contracts": "[1.0.0, )"
        }
      },
      "pos.commercial.contracts": {
        "type": "Project"
      },
      "pos.commercial.infrastructure": {
        "type": "Project",
        "dependencies": {
          "Microsoft.EntityFrameworkCore": "[10.0.12, )",
          "Npgsql.EntityFrameworkCore.PostgreSQL": "[10.0.3, )",
          "Pos.Commercial": "[1.0.0, )",
          "Pos.Commercial.Contracts": "[1.0.0, )"
        }
      },
      "Microsoft.EntityFrameworkCore": {
        "type": "CentralTransitive",
        "requested": "[10.0.12, )",
        "resolved": "10.0.12",
        "contentHash": "e7OrVN8U5yr4kuwdTHWBHGVQIVsGfMkAr0Ej1/BnrS989Q0XBVANpIzNZ2bc1GvMZ0/XwMt5InTnmKskxGy99Q==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore.Abstractions": "10.0.12",
          "Microsoft.EntityFrameworkCore.Analyzers": "10.0.12"
        }
      },
      "Microsoft.EntityFrameworkCore.Relational": {
        "type": "CentralTransitive",
        "requested": "[10.0.12, )",
        "resolved": "10.0.12",
        "contentHash": "OiHmr8XzX96dbgMsYGe8qoqg4KxibdZG2r0QUVJBGktFInOp8IrABe8jvcbo5hrqeWfbwpK7fCEBiEPbY/ik4A==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore": "10.0.12"
        }
      },
      "Npgsql.EntityFrameworkCore.PostgreSQL": {
        "type": "CentralTransitive",
        "requested": "[10.0.3, )",
        "resolved": "10.0.3",
        "contentHash": "IPGrrZnRkuW7OlHDhUESZz4G5DLkW7Nej/O3Cx+0iTsgyU5XJxBgpsvTHLloo3WWuAKKbDHXBvWPVkX1deRh1Q==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore": "[10.0.4, 11.0.0)",
          "Microsoft.EntityFrameworkCore.Relational": "[10.0.4, 11.0.0)",
          "Npgsql": "10.0.3"
        }
      }
    }
  }
}
```

## Untracked file: tests/Pos.Commercial.IntegrationTests/Pos.Commercial.IntegrationTests.csproj
```
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <IsTestProject>true</IsTestProject>
    <IsPackable>false</IsPackable>
  </PropertyGroup>
  <ItemGroup>
    <Using Include="Xunit" />
  </ItemGroup>
  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
    <PackageReference Include="Microsoft.NET.Test.Sdk" />
    <PackageReference Include="Testcontainers.PostgreSql" />
    <PackageReference Include="xunit" />
    <PackageReference Include="xunit.runner.visualstudio" PrivateAssets="all" />
    <PackageReference Include="coverlet.collector" PrivateAssets="all" />
    <ProjectReference Include="..\..\src\Pos.Commercial\Pos.Commercial.csproj" />
    <ProjectReference Include="..\..\src\Pos.Commercial.Infrastructure\Pos.Commercial.Infrastructure.csproj" />
  </ItemGroup>
</Project>

```

## Untracked file: tests/Pos.Commercial.IntegrationTests/PostgresIdentityAccessTests.cs
```
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pos.Commercial.Contracts;
using Pos.Commercial.Infrastructure.IdentityAccess;
using Pos.Commercial.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace Pos.Commercial.IntegrationTests;

public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18.0-alpine").Build();
    public string ConnectionString => _container.GetConnectionString();
    public DbContextOptions<CommercialDbContext> Options { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        Options = new DbContextOptionsBuilder<CommercialDbContext>()
            .UseNpgsql(ConnectionString, x => x.MigrationsAssembly(typeof(CommercialDbContext).Assembly.FullName)).Options;
        await using var db = new CommercialDbContext(Options);
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
    public IDbContextFactory<CommercialDbContext> Factory() => new TestFactory(Options);
    private sealed class TestFactory(DbContextOptions<CommercialDbContext> options) : IDbContextFactory<CommercialDbContext>
    { public CommercialDbContext CreateDbContext() => new(options); }
}

public sealed class PostgresIdentityAccessTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Migration_creates_only_story_schemas_and_append_only_audit()
    {
        await using var db = new CommercialDbContext(fixture.Options);
        var schemas = await db.Database.SqlQueryRaw<string>("SELECT schema_name AS \"Value\" FROM information_schema.schemata WHERE schema_name IN ('identity_access','platform','organizations','commerce') ORDER BY schema_name").ToArrayAsync();
        Assert.Equal(["identity_access", "platform"], schemas);

        db.SecurityEvents.Add(new() { EventId = Guid.CreateVersion7(), EventType = "test", CorrelationId = "cid", OccurredAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        var row = await db.SecurityEvents.SingleAsync(x => x.EventType == "test");
        row.EventType = "changed";
        await Assert.ThrowsAnyAsync<Exception>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Repeated_verified_callback_creates_one_account_link_and_event()
    {
        var store = new PostgresIdentityAccessStore(fixture.Factory());
        var first = await store.LinkVerifiedIdentityAsync("https://issuer.example", "subject-a", "A@EXAMPLE.VN", "a@example.vn", new("first"));
        var retry = await store.LinkVerifiedIdentityAsync("https://issuer.example", "subject-a", "A@EXAMPLE.VN", "a@example.vn", new("retry"));
        await using var db = new CommercialDbContext(fixture.Options);
        Assert.True(first.Created);
        Assert.False(retry.Created);
        Assert.Equal(first.AccountId, retry.AccountId);
        Assert.Equal(1, await db.CustomerAccounts.CountAsync(x => x.Id == first.AccountId.Value));
        Assert.Equal(1, await db.FederatedIdentityLinks.CountAsync(x => x.AccountId == first.AccountId.Value));
        Assert.Equal(1, await db.SecurityEvents.CountAsync(x => x.AccountId == first.AccountId.Value));
    }

    [Fact]
    public async Task Opaque_session_persists_protected_ticket_and_can_be_reloaded()
    {
        var keyDirectory = Directory.CreateTempSubdirectory("commercial-dp-");
        try
        {
            var provider = DataProtectionProvider.Create(keyDirectory);
            var firstStore = new PostgresTicketStore(fixture.Factory(), provider);
            var identity = new ClaimsIdentity([new("bb_account_id", Guid.CreateVersion7().ToString())], "oidc");
            var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), new AuthenticationProperties
            { ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1) }, "commercial-session");

            var opaqueKey = await firstStore.StoreAsync(ticket);
            var restored = await new PostgresTicketStore(fixture.Factory(), provider).RetrieveAsync(opaqueKey);

            Assert.NotNull(restored);
            Assert.DoesNotContain("bb_account_id", opaqueKey);
            await using var db = new CommercialDbContext(fixture.Options);
            var row = await db.ServerSessions.SingleAsync(x => x.KeyHash != "");
            Assert.NotEqual(opaqueKey, row.KeyHash);
            Assert.DoesNotContain(identity.Claims.Single().Value, Convert.ToBase64String(row.ProtectedTicket));
        }
        finally { keyDirectory.Delete(true); }
    }
}

```

## Untracked file: tests/Pos.Commercial.IntegrationTests/packages.lock.json
```
{
  "version": 2,
  "dependencies": {
    "net10.0": {
      "coverlet.collector": {
        "type": "Direct",
        "requested": "[10.0.1, )",
        "resolved": "10.0.1",
        "contentHash": "27jXSV/0DbVqF5jDrAxuQFZ9oaz6gmG03p8ttxAFk+X0M4woFYj7MoWDLCna5EGLb0CE6OE7X6ZH3Wt5smTtaA=="
      },
      "Microsoft.NET.Test.Sdk": {
        "type": "Direct",
        "requested": "[18.9.0, )",
        "resolved": "18.9.0",
        "contentHash": "xIzVXa/VpKXqDWzyC/5Hw8JbFY5u9k3Jc53CpcjBiOXvkQGio484LD9FNwOiGUSMDcYL3Rcw9sNgGi5WrswlPQ==",
        "dependencies": {
          "Microsoft.CodeCoverage": "18.9.0",
          "Microsoft.TestPlatform.TestHost": "18.9.0"
        }
      },
      "Testcontainers.PostgreSql": {
        "type": "Direct",
        "requested": "[4.15.0, )",
        "resolved": "4.15.0",
        "contentHash": "45ZvqAzrh9BoI15Z4id7WEfhk1pVKqVeAX76aef8fR5ScglD75fSQtYuXhKFx4kIcgRL5aLKt3pRiqCVIgsL9g==",
        "dependencies": {
          "Testcontainers": "4.15.0"
        }
      },
      "xunit": {
        "type": "Direct",
        "requested": "[2.9.3, )",
        "resolved": "2.9.3",
        "contentHash": "TlXQBinK35LpOPKHAqbLY4xlEen9TBafjs0V5KnA4wZsoQLQJiirCR4CbIXvOH8NzkW4YeJKP5P/Bnrodm0h9Q==",
        "dependencies": {
          "xunit.analyzers": "1.18.0",
          "xunit.assert": "2.9.3",
          "xunit.core": "[2.9.3]"
        }
      },
      "xunit.runner.visualstudio": {
        "type": "Direct",
        "requested": "[4.0.0, )",
        "resolved": "4.0.0",
        "contentHash": "kzLFyBYUnoidpGOXvpNOfIo8C92gVgVR6X8ncHwhcrDYugiOut5rrhDkr0L3cWHd7J2pKXf6LgaeXoBBDlx1ag=="
      },
      "BouncyCastle.Cryptography": {
        "type": "Transitive",
        "resolved": "2.7.0",
        "contentHash": "U+12df8UEWHgBi04YVf/Lgi2dy3SItlIYvHjjEVa/BngCQIzDCDRBk50DDByCfDvSbe5pRNFr3b7UrVK2kMcLw=="
      },
      "Docker.DotNet.Enhanced": {
        "type": "Transitive",
        "resolved": "4.3.3",
        "contentHash": "nGicLwvd42FhRk+khY5uS6cx49ErNdwYKnYBg0F4m4BDKLp/R77AVmmN9xAiqI3W/wN5ZCHkdUhgxf5ORkZuFQ==",
        "dependencies": {
          "Docker.DotNet.Enhanced.Handler.Abstractions": "4.3.3",
          "Docker.DotNet.Enhanced.LegacyHttp": "4.3.3",
          "Docker.DotNet.Enhanced.NPipe": "4.3.3",
          "Docker.DotNet.Enhanced.NativeHttp": "4.3.3",
          "Docker.DotNet.Enhanced.Unix": "4.3.3"
        }
      },
      "Docker.DotNet.Enhanced.Handler.Abstractions": {
        "type": "Transitive",
        "resolved": "4.3.3",
        "contentHash": "9Cp8hOgtynixcDoAs9lnEaQosluojSYmiW3fsLsLIVfZjlq/fznSIZNUhnmyT4Xo1Iyuok/y49WL/25O47u0Pw=="
      },
      "Docker.DotNet.Enhanced.LegacyHttp": {
        "type": "Transitive",
        "resolved": "4.3.3",
        "contentHash": "7j3M16emv9PAQN7VwFn23xLYNj8GJmwPOcogveHkaWnOCqiC+anRaNKQwqIBNApM1AuwZKivehTKTPmmrjUUnw==",
        "dependencies": {
          "Docker.DotNet.Enhanced.Handler.Abstractions": "4.3.3"
        }
      },
      "Docker.DotNet.Enhanced.NativeHttp": {
        "type": "Transitive",
        "resolved": "4.3.3",
        "contentHash": "iNzK+jRFeEMobSA7l/h4ARwCKOOefOWtVN5/RB0ft6/6H6IQXvVUuOgGyZAjYLBT7TsyClRYno2B904f3dtBuQ==",
        "dependencies": {
          "Docker.DotNet.Enhanced.Handler.Abstractions": "4.3.3"
        }
      },
      "Docker.DotNet.Enhanced.NPipe": {
        "type": "Transitive",
        "resolved": "4.3.3",
        "contentHash": "ZTLYufuEfY0e6qLOgeH9QgXx2KYuoABRVaY5A8rsggyLgYqbDj9rCRfVAhHPCUv83S7pVxDHy+Tvm/BnxjWVpg==",
        "dependencies": {
          "Docker.DotNet.Enhanced.Handler.Abstractions": "4.3.3"
        }
      },
      "Docker.DotNet.Enhanced.Unix": {
        "type": "Transitive",
        "resolved": "4.3.3",
        "contentHash": "ypo8qNbmvHw1t9VfpRTMogCw2vht6VjkXzlGYUUeP2H2bf83USURdla1maW1njn2oq2rfLUFOGMfmt+A37QU2w==",
        "dependencies": {
          "Docker.DotNet.Enhanced.Handler.Abstractions": "4.3.3"
        }
      },
      "Docker.DotNet.Enhanced.X509": {
        "type": "Transitive",
        "resolved": "4.3.3",
        "contentHash": "oBDibWezEv4hgj3RIQxI3DVcxkNV1MdrD0d/jhjUu+h3DL+qc0wlkQva15kkwMatXmC/hWp1VP0DMoFXe+BmEw==",
        "dependencies": {
          "Docker.DotNet.Enhanced.Handler.Abstractions": "4.3.3"
        }
      },
      "Microsoft.CodeCoverage": {
        "type": "Transitive",
        "resolved": "18.9.0",
        "contentHash": "MtegCIKGuG0r/LCdIjoR1HgzCGIUBhR3aNdbtQpts5vMXQuqBDZ2Jsd2uFKoHFM2XrQV6ZrDf3F5oLi3SLTp8w=="
      },
      "Microsoft.EntityFrameworkCore.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "kDrux7T6C3V/YYYe2LXr7x6AEsVyq5Y2YoTE9er1SwbDtap3z1g8RgxNh5eKQVyB4T+DKvBBJ4Ezd/VZzJQJZg=="
      },
      "Microsoft.EntityFrameworkCore.Analyzers": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "Kd4o2oO1A6dfKxjz5LS16QyLtpCFTUiFWwmBABETAXRsSImBdRdWeKjSgbbRhAMiV3a3/nWr95ZtzClT4uaADQ=="
      },
      "Microsoft.TestPlatform.ObjectModel": {
        "type": "Transitive",
        "resolved": "18.9.0",
        "contentHash": "Fz/qXC52VXXopzHj7v2reCKcCqSxkTDCkEDfkNAH0vni/7qK/KLMiEYtRmnUanxO2F2g2zZZ60qCpxF0AF7URA=="
      },
      "Microsoft.TestPlatform.TestHost": {
        "type": "Transitive",
        "resolved": "18.9.0",
        "contentHash": "Oq+Pma/J86aZL72t71bcESvDszDsTjUfl6PIsuDdPoKTHZfNMhKamCfLD5fKx51W/u0KozXtJo2/3fnt0sgPxg==",
        "dependencies": {
          "Microsoft.TestPlatform.ObjectModel": "18.9.0"
        }
      },
      "Npgsql": {
        "type": "Transitive",
        "resolved": "10.0.3",
        "contentHash": "7nb5YzXuvWWJxB0J8DiyL3we+X4FOctZrt0fIBnucOIaIevFEEwGQVZKtiu9olXdlNAK1eNgqSral6r/jlhI4w=="
      },
      "SharpZipLib": {
        "type": "Transitive",
        "resolved": "1.4.2",
        "contentHash": "yjj+3zgz8zgXpiiC3ZdF/iyTBbz2fFvMxZFEBPUcwZjIvXOf37Ylm+K58hqMfIBt5JgU/Z2uoUS67JmTLe973A=="
      },
      "SSH.NET": {
        "type": "Transitive",
        "resolved": "2026.0.0",
        "contentHash": "Yu9dirPq8l3oaat0+OQ7K0nUf5MmYltpia5UGqsApTG4zTPvBC1cxbNnC3NERij26dUST0A3Ef1QdHSn5ArbWQ==",
        "dependencies": {
          "BouncyCastle.Cryptography": "2.7.0"
        }
      },
      "Testcontainers": {
        "type": "Transitive",
        "resolved": "4.15.0",
        "contentHash": "8tCZKMm++C/9dHIr8lsE1iDBIBmthbo2XlGFDr4gorT1vgZrJwU36fNkCGuX7h7V39rpQoTK/aG+FhJz3jhY3A==",
        "dependencies": {
          "Docker.DotNet.Enhanced": "4.3.3",
          "Docker.DotNet.Enhanced.X509": "4.3.3",
          "SSH.NET": "2026.0.0",
          "SharpZipLib": "1.4.2"
        }
      },
      "xunit.abstractions": {
        "type": "Transitive",
        "resolved": "2.0.3",
        "contentHash": "pot1I4YOxlWjIb5jmwvvQNbTrZ3lJQ+jUGkGjWE3hEFM0l5gOnBWS+H3qsex68s5cO52g+44vpGzhAt+42vwKg=="
      },
      "xunit.analyzers": {
        "type": "Transitive",
        "resolved": "1.18.0",
        "contentHash": "OtFMHN8yqIcYP9wcVIgJrq01AfTxijjAqVDy/WeQVSyrDC1RzBWeQPztL49DN2syXRah8TYnfvk035s7L95EZQ=="
      },
      "xunit.assert": {
        "type": "Transitive",
        "resolved": "2.9.3",
        "contentHash": "/Kq28fCE7MjOV42YLVRAJzRF0WmEqsmflm0cfpMjGtzQ2lR5mYVj1/i0Y8uDAOLczkL3/jArrwehfMD0YogMAA=="
      },
      "xunit.core": {
        "type": "Transitive",
        "resolved": "2.9.3",
        "contentHash": "BiAEvqGvyme19wE0wTKdADH+NloYqikiU0mcnmiNyXaF9HyHmE6sr/3DC5vnBkgsWaE6yPyWszKSPSApWdRVeQ==",
        "dependencies": {
          "xunit.extensibility.core": "[2.9.3]",
          "xunit.extensibility.execution": "[2.9.3]"
        }
      },
      "xunit.extensibility.core": {
        "type": "Transitive",
        "resolved": "2.9.3",
        "contentHash": "kf3si0YTn2a8J8eZNb+zFpwfoyvIrQ7ivNk5ZYA5yuYk1bEtMe4DxJ2CF/qsRgmEnDr7MnW1mxylBaHTZ4qErA==",
        "dependencies": {
          "xunit.abstractions": "2.0.3"
        }
      },
      "xunit.extensibility.execution": {
        "type": "Transitive",
        "resolved": "2.9.3",
        "contentHash": "yMb6vMESlSrE3Wfj7V6cjQ3S4TXdXpRqYeNEI3zsX31uTsGMJjEw6oD5F5u1cHnMptjhEECnmZSsPxB6ChZHDQ==",
        "dependencies": {
          "xunit.extensibility.core": "[2.9.3]"
        }
      },
      "pos.commercial": {
        "type": "Project",
        "dependencies": {
          "Pos.Commercial.Contracts": "[1.0.0, )"
        }
      },
      "pos.commercial.contracts": {
        "type": "Project"
      },
      "pos.commercial.infrastructure": {
        "type": "Project",
        "dependencies": {
          "Microsoft.EntityFrameworkCore": "[10.0.12, )",
          "Npgsql.EntityFrameworkCore.PostgreSQL": "[10.0.3, )",
          "Pos.Commercial": "[1.0.0, )",
          "Pos.Commercial.Contracts": "[1.0.0, )"
        }
      },
      "Microsoft.EntityFrameworkCore": {
        "type": "CentralTransitive",
        "requested": "[10.0.12, )",
        "resolved": "10.0.12",
        "contentHash": "e7OrVN8U5yr4kuwdTHWBHGVQIVsGfMkAr0Ej1/BnrS989Q0XBVANpIzNZ2bc1GvMZ0/XwMt5InTnmKskxGy99Q==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore.Abstractions": "10.0.12",
          "Microsoft.EntityFrameworkCore.Analyzers": "10.0.12"
        }
      },
      "Microsoft.EntityFrameworkCore.Relational": {
        "type": "CentralTransitive",
        "requested": "[10.0.12, )",
        "resolved": "10.0.12",
        "contentHash": "OiHmr8XzX96dbgMsYGe8qoqg4KxibdZG2r0QUVJBGktFInOp8IrABe8jvcbo5hrqeWfbwpK7fCEBiEPbY/ik4A==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore": "10.0.12"
        }
      },
      "Npgsql.EntityFrameworkCore.PostgreSQL": {
        "type": "CentralTransitive",
        "requested": "[10.0.3, )",
        "resolved": "10.0.3",
        "contentHash": "IPGrrZnRkuW7OlHDhUESZz4G5DLkW7Nej/O3Cx+0iTsgyU5XJxBgpsvTHLloo3WWuAKKbDHXBvWPVkX1deRh1Q==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore": "[10.0.4, 11.0.0)",
          "Microsoft.EntityFrameworkCore.Relational": "[10.0.4, 11.0.0)",
          "Npgsql": "10.0.3"
        }
      }
    }
  }
}
```

## Untracked file: tests/Pos.Commercial.Tests/ArchitectureTests.cs
```
using System.Reflection;
using System.Xml.Linq;
using Pos.Commercial.Contracts;

namespace Pos.Commercial.Tests;

public sealed class ArchitectureTests
{
    private static readonly string Root = FindRoot();

    [Fact]
    public void Contracts_are_dependency_free()
    {
        var references = typeof(AccountId).Assembly.GetReferencedAssemblies().Select(x => x.Name).ToArray();
        Assert.DoesNotContain(references, x => x is not null && (x.StartsWith("Microsoft.EntityFrameworkCore") || x.StartsWith("Npgsql") || x.StartsWith("Microsoft.AspNetCore")));
        var project = XDocument.Load(Path.Combine(Root, "src", "Pos.Commercial.Contracts", "Pos.Commercial.Contracts.csproj"));
        Assert.Empty(project.Descendants("PackageReference"));
        Assert.Empty(project.Descendants("ProjectReference"));
    }

    [Fact]
    public void Commercial_project_graph_matches_the_architecture_boundary()
    {
        AssertProjectReferences("src/Pos.Commercial/Pos.Commercial.csproj", "../Pos.Commercial.Contracts/Pos.Commercial.Contracts.csproj");
        AssertProjectReferences("src/Pos.Commercial.Infrastructure/Pos.Commercial.Infrastructure.csproj",
            "../Pos.Commercial/Pos.Commercial.csproj", "../Pos.Commercial.Contracts/Pos.Commercial.Contracts.csproj");
        var moduleRoot = Path.Combine(Root, "src", "Pos.Commercial", "Modules");
        Assert.Equal(["IdentityAccess", "Platform"], Directory.GetDirectories(moduleRoot).Select(path => Path.GetFileName(path)!).Order().ToArray());
    }

    [Fact]
    public void Commercial_projects_have_no_desktop_or_cloud_dependency()
    {
        var files = Directory.GetFiles(Path.Combine(Root, "src"), "Pos.Commercial*.csproj", SearchOption.AllDirectories);
        var text = string.Join('\n', files.Select(File.ReadAllText));
        Assert.DoesNotContain("Pos.Core", text);
        Assert.DoesNotContain("Pos.Data", text);
        Assert.DoesNotContain("Pos.Cloud", text);
        Assert.DoesNotContain("..\\..\\..\\Unpoly.Blazor.Shadcn", text);
    }

    private static void AssertProjectReferences(string relativePath, params string[] expected)
    {
        var document = XDocument.Load(Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        var actual = document.Descendants("ProjectReference").Select(x => ((string?)x.Attribute("Include"))!.Replace('\\', '/')).Order().ToArray();
        Assert.Equal(expected.Select(x => x.Replace('\\', '/')).Order().ToArray(), actual);
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Pos.slnx"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}

```

## Untracked file: tests/Pos.Commercial.Tests/IdentityAccessTests.cs
```
using Pos.Commercial.Contracts;
using Pos.Commercial.Modules.IdentityAccess;
using Pos.Commercial.Modules.Platform;

namespace Pos.Commercial.Tests;

public sealed class IdentityAccessTests
{
    [Fact]
    public async Task Verified_identity_links_idempotently()
    {
        var store = new MemoryStore();
        var handler = new RegisterVerifiedIdentityHandler(store);
        var command = new RegisterVerifiedIdentityCommand("https://issuer.example", "subject-1", "Owner@Example.vn", true, CorrelationId.New());

        var first = await handler.HandleAsync(command);
        var retry = await handler.HandleAsync(command);

        Assert.True(first.Created);
        Assert.False(retry.Created);
        Assert.Equal(first.AccountId, retry.AccountId);
        Assert.Single(store.Links);
    }

    [Fact]
    public async Task Unverified_email_has_no_store_effect()
    {
        var store = new MemoryStore();
        var handler = new RegisterVerifiedIdentityHandler(store);
        await Assert.ThrowsAsync<EmailVerificationRequiredException>(() => handler.HandleAsync(
            new("https://issuer.example", "subject", "person@example.vn", false, CorrelationId.New())));
        Assert.Empty(store.Links);
    }

    [Theory]
    [InlineData("/fit/abc?step=2", true, "/fit/abc?step=2")]
    [InlineData("/offers/42", true, "/offers/42")]
    [InlineData("https://evil.example", false, "/portal")]
    [InlineData("//evil.example", false, "/portal")]
    [InlineData("/admin", false, "/portal")]
    public void Return_intents_are_allowlisted(string candidate, bool expected, string destination)
    {
        Assert.Equal(expected, SafeReturnIntent.TryNormalize(candidate, out var actual));
        Assert.Equal(destination, actual);
    }

    [Fact]
    public void Failure_classification_never_contains_exception_or_identity_values()
    {
        var secretBearingFailure = new Exception("code=secret&email=person@example.vn");
        var category = IdentityFailureClassifier.Classify(secretBearingFailure);
        Assert.Equal("ProviderUnavailable", category.ToString());
        Assert.DoesNotContain("secret", category.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("person", category.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private sealed class MemoryStore : IIdentityAccessStore
    {
        public Dictionary<(string Issuer, string Subject), AccountId> Links { get; } = [];

        public Task<RegisterVerifiedIdentityResult> LinkVerifiedIdentityAsync(string issuer, string subject,
            string normalizedEmail, string displayEmail, CorrelationId correlationId, CancellationToken cancellationToken = default)
        {
            if (Links.TryGetValue((issuer, subject), out var existing))
                return Task.FromResult(new RegisterVerifiedIdentityResult(existing, false));
            var id = AccountId.New();
            Links[(issuer, subject)] = id;
            return Task.FromResult(new RegisterVerifiedIdentityResult(id, true));
        }
    }
}

```

## Untracked file: tests/Pos.Commercial.Tests/Pos.Commercial.Tests.csproj
```
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <IsTestProject>true</IsTestProject>
    <IsPackable>false</IsPackable>
  </PropertyGroup>
  <ItemGroup>
    <Using Include="Xunit" />
  </ItemGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" />
    <PackageReference Include="xunit" />
    <PackageReference Include="xunit.runner.visualstudio" PrivateAssets="all" />
    <PackageReference Include="coverlet.collector" PrivateAssets="all" />
    <ProjectReference Include="..\..\src\Pos.Commercial\Pos.Commercial.csproj" />
    <ProjectReference Include="..\..\src\Pos.Commercial.Infrastructure\Pos.Commercial.Infrastructure.csproj" />
  </ItemGroup>
</Project>

```

## Untracked file: tests/Pos.Commercial.Tests/packages.lock.json
```
{
  "version": 2,
  "dependencies": {
    "net10.0": {
      "coverlet.collector": {
        "type": "Direct",
        "requested": "[10.0.1, )",
        "resolved": "10.0.1",
        "contentHash": "27jXSV/0DbVqF5jDrAxuQFZ9oaz6gmG03p8ttxAFk+X0M4woFYj7MoWDLCna5EGLb0CE6OE7X6ZH3Wt5smTtaA=="
      },
      "Microsoft.NET.Test.Sdk": {
        "type": "Direct",
        "requested": "[18.9.0, )",
        "resolved": "18.9.0",
        "contentHash": "xIzVXa/VpKXqDWzyC/5Hw8JbFY5u9k3Jc53CpcjBiOXvkQGio484LD9FNwOiGUSMDcYL3Rcw9sNgGi5WrswlPQ==",
        "dependencies": {
          "Microsoft.CodeCoverage": "18.9.0",
          "Microsoft.TestPlatform.TestHost": "18.9.0"
        }
      },
      "xunit": {
        "type": "Direct",
        "requested": "[2.9.3, )",
        "resolved": "2.9.3",
        "contentHash": "TlXQBinK35LpOPKHAqbLY4xlEen9TBafjs0V5KnA4wZsoQLQJiirCR4CbIXvOH8NzkW4YeJKP5P/Bnrodm0h9Q==",
        "dependencies": {
          "xunit.analyzers": "1.18.0",
          "xunit.assert": "2.9.3",
          "xunit.core": "[2.9.3]"
        }
      },
      "xunit.runner.visualstudio": {
        "type": "Direct",
        "requested": "[4.0.0, )",
        "resolved": "4.0.0",
        "contentHash": "kzLFyBYUnoidpGOXvpNOfIo8C92gVgVR6X8ncHwhcrDYugiOut5rrhDkr0L3cWHd7J2pKXf6LgaeXoBBDlx1ag=="
      },
      "Microsoft.CodeCoverage": {
        "type": "Transitive",
        "resolved": "18.9.0",
        "contentHash": "MtegCIKGuG0r/LCdIjoR1HgzCGIUBhR3aNdbtQpts5vMXQuqBDZ2Jsd2uFKoHFM2XrQV6ZrDf3F5oLi3SLTp8w=="
      },
      "Microsoft.EntityFrameworkCore.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "kDrux7T6C3V/YYYe2LXr7x6AEsVyq5Y2YoTE9er1SwbDtap3z1g8RgxNh5eKQVyB4T+DKvBBJ4Ezd/VZzJQJZg=="
      },
      "Microsoft.EntityFrameworkCore.Analyzers": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "Kd4o2oO1A6dfKxjz5LS16QyLtpCFTUiFWwmBABETAXRsSImBdRdWeKjSgbbRhAMiV3a3/nWr95ZtzClT4uaADQ=="
      },
      "Microsoft.Extensions.Caching.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "sI3A6MUAyZwccLnwq0cXuRmC3WBtXieimBWafXSfhRJ4jnM2uGVXrqImDDVyW27u4vVaTOGlJxNJd8d1FGvCNQ==",
        "dependencies": {
          "Microsoft.Extensions.Primitives": "10.0.12"
        }
      },
      "Microsoft.Extensions.Caching.Memory": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "fhC3DHcBcFF4bXvHIxFtXJYNut7q7ZItqNFcgWfrIgmpVImlcEKNHhE7ztpNSPJYMHYYStS5QGND2I5mC26yeA==",
        "dependencies": {
          "Microsoft.Extensions.Caching.Abstractions": "10.0.12",
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12",
          "Microsoft.Extensions.Logging.Abstractions": "10.0.12",
          "Microsoft.Extensions.Options": "10.0.12",
          "Microsoft.Extensions.Primitives": "10.0.12"
        }
      },
      "Microsoft.Extensions.Configuration.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "8xaGcvS/qZ1otoxPQCEJkNva389CVL/plNcvIETZhQTETYdRkYDPEYhUMoAGONo4FU45ufdfE0j29AfWVVj0wA==",
        "dependencies": {
          "Microsoft.Extensions.Primitives": "10.0.12"
        }
      },
      "Microsoft.Extensions.DependencyInjection": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "lXyK2O5GoYvfxW8eCFcD16JFbcoSTM1sJkAM0UHS1jZyl9NYMW64Tqm6OQFT0IDBjZi+xHt95/Zg+nxZhGFhZg==",
        "dependencies": {
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12"
        }
      },
      "Microsoft.Extensions.DependencyInjection.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "9/qymSh7hVDMGTGwrLz8MRp5zRyXy9adGDOs4HwRdnLil3oZGYuWeZjbmHgCQ9BL1qBroVfgUK3U/nb61617Cw=="
      },
      "Microsoft.Extensions.Logging": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "6I46fTPfgYkrjRYfRXbho9WOvOelTnNjWuZws/hzGHDASH1LEJeA4VKK9k3wJvido8o7jJSB5WkMTonX7HM1bA==",
        "dependencies": {
          "Microsoft.Extensions.DependencyInjection": "10.0.12",
          "Microsoft.Extensions.Logging.Abstractions": "10.0.12",
          "Microsoft.Extensions.Options": "10.0.12"
        }
      },
      "Microsoft.Extensions.Logging.Abstractions": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "+24lC4plfbEDNfLAdTV/SWKS7dW+16X4HdydO3R++134kSNTzcbYA4KpR1Hdh6uWisB8Za3AzwyOn+K+NxWIug==",
        "dependencies": {
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12"
        }
      },
      "Microsoft.Extensions.Options": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "TDYD33TSRpXKZWlmTXNlj5kCihxatmv2Ec1u6C+bMYLphCS7PoSLE9Pjd/nunDoE7yETk+LLKjVJX78HYtWjpA==",
        "dependencies": {
          "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.12",
          "Microsoft.Extensions.Primitives": "10.0.12"
        }
      },
      "Microsoft.Extensions.Primitives": {
        "type": "Transitive",
        "resolved": "10.0.12",
        "contentHash": "dYfCLR52UA+3DL7C4I/pvSaRPkNqxrUAQmbFL2u0zvYKKzqgrFCJl08Df+F1aYc8leu9JvpC9bsURUdpExcBXQ=="
      },
      "Microsoft.TestPlatform.ObjectModel": {
        "type": "Transitive",
        "resolved": "18.9.0",
        "contentHash": "Fz/qXC52VXXopzHj7v2reCKcCqSxkTDCkEDfkNAH0vni/7qK/KLMiEYtRmnUanxO2F2g2zZZ60qCpxF0AF7URA=="
      },
      "Microsoft.TestPlatform.TestHost": {
        "type": "Transitive",
        "resolved": "18.9.0",
        "contentHash": "Oq+Pma/J86aZL72t71bcESvDszDsTjUfl6PIsuDdPoKTHZfNMhKamCfLD5fKx51W/u0KozXtJo2/3fnt0sgPxg==",
        "dependencies": {
          "Microsoft.TestPlatform.ObjectModel": "18.9.0"
        }
      },
      "Npgsql": {
        "type": "Transitive",
        "resolved": "10.0.3",
        "contentHash": "7nb5YzXuvWWJxB0J8DiyL3we+X4FOctZrt0fIBnucOIaIevFEEwGQVZKtiu9olXdlNAK1eNgqSral6r/jlhI4w==",
        "dependencies": {
          "Microsoft.Extensions.Logging.Abstractions": "10.0.0"
        }
      },
      "xunit.abstractions": {
        "type": "Transitive",
        "resolved": "2.0.3",
        "contentHash": "pot1I4YOxlWjIb5jmwvvQNbTrZ3lJQ+jUGkGjWE3hEFM0l5gOnBWS+H3qsex68s5cO52g+44vpGzhAt+42vwKg=="
      },
      "xunit.analyzers": {
        "type": "Transitive",
        "resolved": "1.18.0",
        "contentHash": "OtFMHN8yqIcYP9wcVIgJrq01AfTxijjAqVDy/WeQVSyrDC1RzBWeQPztL49DN2syXRah8TYnfvk035s7L95EZQ=="
      },
      "xunit.assert": {
        "type": "Transitive",
        "resolved": "2.9.3",
        "contentHash": "/Kq28fCE7MjOV42YLVRAJzRF0WmEqsmflm0cfpMjGtzQ2lR5mYVj1/i0Y8uDAOLczkL3/jArrwehfMD0YogMAA=="
      },
      "xunit.core": {
        "type": "Transitive",
        "resolved": "2.9.3",
        "contentHash": "BiAEvqGvyme19wE0wTKdADH+NloYqikiU0mcnmiNyXaF9HyHmE6sr/3DC5vnBkgsWaE6yPyWszKSPSApWdRVeQ==",
        "dependencies": {
          "xunit.extensibility.core": "[2.9.3]",
          "xunit.extensibility.execution": "[2.9.3]"
        }
      },
      "xunit.extensibility.core": {
        "type": "Transitive",
        "resolved": "2.9.3",
        "contentHash": "kf3si0YTn2a8J8eZNb+zFpwfoyvIrQ7ivNk5ZYA5yuYk1bEtMe4DxJ2CF/qsRgmEnDr7MnW1mxylBaHTZ4qErA==",
        "dependencies": {
          "xunit.abstractions": "2.0.3"
        }
      },
      "xunit.extensibility.execution": {
        "type": "Transitive",
        "resolved": "2.9.3",
        "contentHash": "yMb6vMESlSrE3Wfj7V6cjQ3S4TXdXpRqYeNEI3zsX31uTsGMJjEw6oD5F5u1cHnMptjhEECnmZSsPxB6ChZHDQ==",
        "dependencies": {
          "xunit.extensibility.core": "[2.9.3]"
        }
      },
      "pos.commercial": {
        "type": "Project",
        "dependencies": {
          "Pos.Commercial.Contracts": "[1.0.0, )"
        }
      },
      "pos.commercial.contracts": {
        "type": "Project"
      },
      "pos.commercial.infrastructure": {
        "type": "Project",
        "dependencies": {
          "Microsoft.EntityFrameworkCore": "[10.0.12, )",
          "Npgsql.EntityFrameworkCore.PostgreSQL": "[10.0.3, )",
          "Pos.Commercial": "[1.0.0, )",
          "Pos.Commercial.Contracts": "[1.0.0, )"
        }
      },
      "Microsoft.EntityFrameworkCore": {
        "type": "CentralTransitive",
        "requested": "[10.0.12, )",
        "resolved": "10.0.12",
        "contentHash": "e7OrVN8U5yr4kuwdTHWBHGVQIVsGfMkAr0Ej1/BnrS989Q0XBVANpIzNZ2bc1GvMZ0/XwMt5InTnmKskxGy99Q==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore.Abstractions": "10.0.12",
          "Microsoft.EntityFrameworkCore.Analyzers": "10.0.12",
          "Microsoft.Extensions.Caching.Memory": "10.0.12",
          "Microsoft.Extensions.Logging": "10.0.12"
        }
      },
      "Microsoft.EntityFrameworkCore.Relational": {
        "type": "CentralTransitive",
        "requested": "[10.0.12, )",
        "resolved": "10.0.12",
        "contentHash": "OiHmr8XzX96dbgMsYGe8qoqg4KxibdZG2r0QUVJBGktFInOp8IrABe8jvcbo5hrqeWfbwpK7fCEBiEPbY/ik4A==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore": "10.0.12",
          "Microsoft.Extensions.Caching.Memory": "10.0.12",
          "Microsoft.Extensions.Configuration.Abstractions": "10.0.12",
          "Microsoft.Extensions.Logging": "10.0.12"
        }
      },
      "Npgsql.EntityFrameworkCore.PostgreSQL": {
        "type": "CentralTransitive",
        "requested": "[10.0.3, )",
        "resolved": "10.0.3",
        "contentHash": "IPGrrZnRkuW7OlHDhUESZz4G5DLkW7Nej/O3Cx+0iTsgyU5XJxBgpsvTHLloo3WWuAKKbDHXBvWPVkX1deRh1Q==",
        "dependencies": {
          "Microsoft.EntityFrameworkCore": "[10.0.4, 11.0.0)",
          "Microsoft.EntityFrameworkCore.Relational": "[10.0.4, 11.0.0)",
          "Npgsql": "10.0.3"
        }
      }
    }
  }
}
```


Do not invoke any skill. Return only the review result.
