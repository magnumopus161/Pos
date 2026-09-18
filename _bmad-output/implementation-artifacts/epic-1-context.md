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
