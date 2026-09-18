---
title: 'Story 1.1: Register and Verify a Customer Account'
type: 'feature'
created: '2026-09-10'
status: 'done'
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
- 2026-09-10: Review patch added explicit PostgreSQL row-level-security enable/force policies for Story 1.1 IdentityAccess/Platform tables and integration evidence that verifies the RLS flags.
- 2026-09-10: Ran local BMAD review triage, recorded results in `_bmad-output/implementation-artifacts/1-1-review-results.md`, fixed all patch-class findings, and marked the story done.

## Design Notes

Treat OIDC as an adapter boundary. Production must fail closed without real provider configuration; a deterministic in-process issuer is permitted only for tests/development. Persist opaque authentication tickets and encrypted provider material separately from Customer Account identity so later revocation can invalidate server state without changing account history.

## Verification

**Commands:**
- `dotnet restore Pos.slnx --locked-mode && dotnet build Pos.slnx -c Release --no-restore` -- deterministic clean build.
- `dotnet test tests/Pos.Commercial.Tests/Pos.Commercial.Tests.csproj -c Release --no-build` -- domain and architecture tests pass with zero skipped.
- `dotnet test tests/Pos.Commercial.IntegrationTests/Pos.Commercial.IntegrationTests.csproj -c Release --no-build` -- real PostgreSQL migration/RLS/session tests pass with zero skipped.
- `dotnet test tests/Pos.Commercial.E2E.Tests/Pos.Commercial.E2E.Tests.csproj -c Release --no-build` -- real Playwright OIDC journey and accessibility tests pass at all required widths with zero skipped.

## Suggested Review Order

**Registration entry point**

- Starts the safe OIDC registration slice and validates operator intent.
  [`Program.cs:145`](../../src/Pos.Commercial.Web/Program.cs#L145)

- Resolves verified provider identities before issuing any local session.
  [`Program.cs:88`](../../src/Pos.Commercial.Web/Program.cs#L88)

- Preserves the interrupted journey without exposing external redirects.
  [`Register.razor:1`](../../src/Pos.Commercial.Web/Components/Pages/Register.razor#L1)

**Identity and persistence boundary**

- Normalizes provider claims and rejects unverified identities before storage.
  [`IdentityAccess.cs:25`](../../src/Pos.Commercial/Modules/IdentityAccess/IdentityAccess.cs#L25)

- Links provider subjects idempotently inside a serializable transaction.
  [`PostgresIdentityAccessStore.cs:12`](../../src/Pos.Commercial.Infrastructure/IdentityAccess/PostgresIdentityAccessStore.cs#L12)

- Seeds only Story 1.1 schemas, RLS, and append-only audit.
  [`202609100001_InitialIdentityPlatform.cs:14`](../../src/Pos.Commercial.Infrastructure/Persistence/Migrations/202609100001_InitialIdentityPlatform.cs#L14)

- Stores browser cookies as opaque protected server-side tickets.
  [`PostgresTicketStore.cs:11`](../../src/Pos.Commercial.Infrastructure/IdentityAccess/PostgresTicketStore.cs#L11)

**Journey and verification**

- Provides the allowed resumed journey target covered by E2E.
  [`JourneyPlaceholder.razor:2`](../../src/Pos.Commercial.Web/Components/Pages/JourneyPlaceholder.razor#L2)

- Exercises real-browser registration, replay safety, accessibility, and logging.
  [`RegistrationJourneyTests.cs:25`](../../tests/Pos.Commercial.E2E.Tests/RegistrationJourneyTests.cs#L25)

- Verifies PostgreSQL schemas, RLS flags, append-only audit, and sessions.
  [`PostgresIdentityAccessTests.cs:37`](../../tests/Pos.Commercial.IntegrationTests/PostgresIdentityAccessTests.cs#L37)

- Covers safe return-intent allowlisting and oversized rejection.
  [`IdentityAccessTests.cs:41`](../../tests/Pos.Commercial.Tests/IdentityAccessTests.cs#L41)

**Operational handoff**

- Documents required Commercial database and OIDC configuration keys.
  [`CONFIGURATION.md:9`](../../docs/deployment/CONFIGURATION.md#L9)

- Captures deployment, backup, rollback, and security operation constraints.
  [`COMMERCIAL-PLATFORM.md:16`](../../docs/deployment/COMMERCIAL-PLATFORM.md#L16)
