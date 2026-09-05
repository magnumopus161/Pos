---
id: SPEC-role-based-login
companions: []
sources: []
---

> **Canonical contract.** This SPEC and the files in `companions:` are the complete, preservation-validated contract for what to build, test, and validate. Source documents listed in frontmatter are for traceability only.

# Local Login, Claim-Based Roles, Account Administration, and Work Shifts

## Why

The offline POS needs authorization that follows business responsibilities instead of two hard-coded account types. Administrators must be able to create, rename, update, and delete roles, assign permission claims to each role, and assign a role to each account. Route visibility and protected operations must evaluate effective claims, never a role display name. Login, required shift opening, cashier attribution, secure local credentials, and fail-closed enforcement remain required.

## Authorization model

- A **permission claim** is a typed, application-owned capability key such as `Sales.Access` or `Users.Manage`.
- A **role** is a locally managed record with an immutable ID, unique display name, optional description, active state, and a set of granted permission claims.
- Every account is assigned exactly one role. Only active roles may be assigned, and an account whose role later becomes inactive cannot log in.
- A role display name has no security meaning. Renaming a role cannot alter access.
- Effective claims are calculated from the assigned role plus optional per-account claim overrides:
  - `effective = (role grants ∪ account allows) − account denies`;
  - an explicit deny wins over both a role grant and an account allow;
  - the same claim cannot be stored as both an account allow and deny.
- Per-account overrides are retained for exceptional users and backward compatibility, but the normal administration workflow assigns permissions at role level.
- Unknown, malformed, retired, duplicated, or unsupported claim keys grant no access.
- On successful login, effective permission keys are materialized as a local `ClaimsPrincipal` using claim type `permission` and one claim value per granted capability. Role ID and account ID are separate identity claims; role names are display metadata only.
- Effective claims are snapshotted at login and shift opening. Role, role-claim, or account-override changes apply on the affected account's next login. Deactivated accounts or inactive roles are rejected on subsequent protected navigation and privileged service calls even when a stale snapshot exists.
- Role inheritance is out of scope. A role owns a flat set of permission claims, avoiding cycles and implicit privilege escalation.

## Seed roles and safe defaults

A fresh database creates two editable business roles after the first administrator transaction establishes the system:

| Seed role | Default claims |
|---|---|
| `Thu ngân` | `Sales.Access`, `Sales.Checkout` |
| `Quản trị viên` | Every known permission claim |

- Seed role names are initial labels, not hard-coded authorization conditions.
- Additional roles such as `Quản lý ca`, `Kế toán`, or `Quản lý thực đơn` can be created from the UI.
- Seed roles may be renamed and their claims may be edited subject to the safety invariants below.
- A role may be deleted only when no account references it and deletion does not violate a security invariant.
- The sidebar and all protected operations are generated from effective claims, not role IDs or names.

## Security invariants

- A **full administrator account** is an active account assigned to an active role whose effective claims include every known permission claim, including `Users.Manage` and `Roles.Manage`.
- The system must always retain at least one full administrator account.
- The signed-in administrator cannot deactivate themselves, assign themselves an inactive/insufficient role, deny their own administration claims, or otherwise remove their own `Users.Manage` or `Roles.Manage` capability.
- Creating, editing, deleting, activating, or deactivating roles; changing role claims; changing account roles/overrides; and deactivating accounts must enforce final-administrator and self-lockout checks in the same SQLite transaction as the attempted mutation.
- `Users.Manage` permits account administration. `Roles.Manage` permits role and role-claim administration. Neither capability is inferred from a role name.
- An administrator may not grant a claim they do not effectively hold. This prevents delegated administrators from escalating another role or account beyond their own authority.
- Role deletion is prohibited while assigned to any account, including inactive accounts. Accounts must be reassigned first.
- Inactive roles cannot be assigned and accounts attached to an inactive role cannot log in.

## Capabilities

- **CAP-1 — First-run administrator setup**
  - **intent:** When no user exists, the application presents a one-time setup flow for the first local administrator.
  - **success:** The transaction creates the seed roles, grants every known claim to the initial administrator role, creates the first account, assigns that role, and rechecks that no user exists before commit. A fresh database cannot enter the POS before this succeeds.

- **CAP-2 — Local login**
  - **intent:** An active user with an active assigned role signs in entirely offline against local SQLite data.
  - **success:** Valid credentials resolve the role, role claims, and account overrides into an effective-claim snapshot, then proceed to shift opening. Missing roles, inactive roles, malformed claims, and invalid credentials fail with the same generic Vietnamese error. Repeated failures are locally throttled without revealing whether the username exists.

- **CAP-3 — Required shift opening**
  - **intent:** After authentication and before entering the application, the user chooses exactly one shift (`Sáng`, `Chiều`, or `Tối`) and enters opening cash.
  - **success:** The user cannot reach protected routes until a shift and valid nonnegative integer VND opening amount are confirmed. The amount has a documented maximum fitting its storage type.

- **CAP-4 — Work-session record**
  - **intent:** Shift opening creates one work-session tied to the account, assigned-role snapshot, business date, shift, opening cash, and opening time.
  - **success:** The authenticated application session reuses one immutable work-session ID until logout or application close. The role ID/name and cashier display name are snapshotted for audit; authorization continues to use effective claims.

- **CAP-5 — Authenticated session and logout**
  - **intent:** Identity, role summary, effective claims, and shift remain available across Blazor navigation for the current process session.
  - **success:** Logout clears cart, identity, role/claim snapshot, and work-session context, then returns to `/login`. Persistent login across application restarts is prohibited.

- **CAP-6 — Authenticated route protection**
  - **intent:** Every route is authenticated by default except login and first-run setup, and protected routes require an opened shift where applicable.
  - **success:** Route metadata requires permission claims. After login and shift opening, a requested local path is restored only if its required claims are satisfied; otherwise navigation uses the first permitted destination.

- **CAP-7 — Claim-based authorization**
  - **intent:** UI visibility, routes, and core services evaluate effective permission claims through one fail-closed policy service.
  - **success:** No authorization decision compares role names such as `Thu ngân` or `Quản trị viên`. Routes and services evaluate the same `permission` claims from the local principal. Unknown or absent claims deny access. Compound policies explicitly declare whether all claims or any claim are required; the default is all.

- **CAP-8 — Restricted sales experience**
  - **intent:** An account assigned to the default `Thu ngân` role sees only the sales workflow.
  - **success:** The account can create a cart, checkout, and print a receipt but cannot view reports/history/opening-cash reports or manage catalog, settings, users, roles, or claims through UI, direct navigation, or service calls.

- **CAP-9 — Full administrator experience**
  - **intent:** An account with all known effective claims can use every operational and administrative function.
  - **success:** Full administrators can manage sales, reports, catalog, settings, accounts, roles, role claims, and account overrides, and can inspect shift-attributed sales.

- **CAP-10 — Authorization enforcement**
  - **intent:** Authorization is enforced in core/application services as well as Razor routes and controls.
  - **success:** Unauthorized reads and mutations return a common authorization failure, expose no protected data or object-existence detail, and commit no SQLite changes.

- **CAP-11 — Permission-aware sidebar**
  - **intent:** Navigation presents only destinations allowed by effective claims, while the account area displays user, assigned role, and shift.
  - **success:** Custom roles produce the exact corresponding navigation. Collapsed-sidebar tooltips and active-route behavior remain intact.

- **CAP-12 — Local account administration**
  - **intent:** A user with `Users.Manage` can list accounts, create accounts, assign an active role, configure account allow/deny overrides within their own authority, reset passwords, and deactivate/reactivate accounts.
  - **success:** Usernames are normalized and unique case-insensitively. The editor clearly separates role-derived claims from account allows and denies and previews the resulting effective claims. All security invariants are enforced transactionally.

- **CAP-13 — Role CRUD**
  - **intent:** A user with `Roles.Manage` can list, search, create, view, rename, describe, activate/deactivate, and delete roles.
  - **success:** Role names are trimmed, Unicode-normalized, required, and unique case-insensitively. IDs remain immutable across renames. Duplicate names, deleting assigned roles, assigning inactive roles, and mutations that remove the final full administrator are rejected with clear Vietnamese errors.

- **CAP-14 — Role claim assignment**
  - **intent:** A user with `Roles.Manage` can grant or revoke known permission claims on a role using grouped, searchable controls.
  - **success:** The UI groups claims by domain, shows a human-readable Vietnamese label and description, supports select/clear group actions, previews affected account count, and requires confirmation before saving a change that removes administrative or operational access from assigned users. The service validates every key and saves the complete role-claim set transactionally.

- **CAP-15 — Credential security**
  - **intent:** Passwords are never stored or logged in plaintext.
  - **success:** Credentials use a versioned, per-user salted hash from a maintained .NET implementation with constant-time verification. Password fields are masked and cleared after failure/completion. Creation/reset requires confirmation and minimum-strength validation; outdated hashes are upgraded after successful verification.

- **CAP-16 — Sale attribution**
  - **intent:** Every completed order records immutable cashier, role, and work-session attribution snapshots.
  - **success:** New orders remain attributable after user or role rename/deactivation. Legacy orders without attribution remain readable as `Không xác định / Dữ liệu cũ`.

- **CAP-17 — Shift information for reporting**
  - **intent:** Authorized users can filter or identify orders by business date, shift, and cashier and view declared opening cash when permitted.
  - **success:** `Reports.Orders` and `Reports.History` independently protect their report data; role membership alone never exposes report totals or opening cash.

## Permission-claim catalog

The initial closed catalog is:

- `Sales.Access` — open the sales screen and edit the current cart.
- `Sales.Checkout` — complete payment and print receipts.
- `Reports.Orders` — view order and revenue reports.
- `Reports.History` — view transaction history.
- `Catalog.Manage` — create, update, archive, and restore menu data.
- `Settings.Manage` — change store, tax, payment, and system settings.
- `Users.Manage` — create/deactivate accounts, assign roles, configure account overrides, and reset passwords.
- `Roles.Manage` — create, edit, activate/deactivate, delete roles, and assign role claims.

Claim definitions are versioned application metadata, not administrator-authored free text. Administrators flexibly assign known claims to roles but cannot create executable claim keys from the UI. Adding a new application capability requires a code/schema migration and defaults to ungranted for existing custom roles. Unknown claim rows remain inert and visible only as migration diagnostics.

Opening-cash visibility is covered by the report claim exposing it. A user without the relevant report claim cannot read that data through UI or services.

## Data contract

- Replace the closed role enum as the persisted authority with a `roles` table containing immutable ID, normalized unique name, display name, optional description, active flag, created timestamp, and updated timestamp.
- Add a normalized `role_claims` table keyed by role ID and claim key, with a unique `(role_id, claim_key)` constraint and foreign keys enabled.
- Store each account's `role_id` as a required foreign key. Do not authorize from a persisted role display label.
- Persist optional account overrides in `user_claim_overrides` keyed by user ID and claim key with effect `Allow` or `Deny`; enforce one effect per user/claim.
- Keep a versioned application claim catalog in code. Database claim keys are validated against it before becoming effective.
- Keep local `users` with immutable ID, normalized unique username, display name, password-hash payload/version, active flag, and timestamps.
- Keep `work_sessions` with immutable ID, user ID, user/role display snapshots, business date, shift, integer VND opening cash, and opened timestamp.
- Keep nullable cashier ID/name, role ID/name snapshot, and work-session ID on persisted orders for backward compatibility.
- User hard deletion remains prohibited when referenced by work sessions or orders; deactivation is the supported removal path.
- Role hard deletion is prohibited while referenced by any account or audit record that requires the role ID. Inactivation is preferred when historical identity must be retained.
- Shift values remain closed and typed: `Morning`, `Afternoon`, `Evening`, displayed as `Sáng`, `Chiều`, `Tối`.

## Migration

- Migration is transactional, idempotent, and fail closed.
- Create the two seed roles with stable IDs.
- Map persisted `Cashier` accounts to `Thu ngân` and `Administrator` accounts to `Quản trị viên`.
- Seed role claims from the former role defaults.
- Compare each legacy user's explicit permission set with their mapped role claims and store differences as account `Allow` or `Deny` overrides so no existing account gains or loses effective access.
- Add `Roles.Manage` to the migrated full-administrator path so at least one existing full administrator can manage roles. Do not grant it to cashiers or restricted custom accounts.
- Recheck the final-full-administrator invariant before committing migration.
- Legacy role text may remain temporarily for rollback/read compatibility but is no longer authoritative after successful migration.

## User-management UX

The `/users` administration area has two peer views or tabs:

1. **Tài khoản** — account list/editor, assigned-role combobox, role-derived claim summary, optional per-account allow/deny overrides, password reset, and active state.
2. **Vai trò & quyền** — searchable role list, account count, active state, create/edit dialog, grouped claim matrix, effective-access preview, deactivate/delete actions, and affected-user confirmation.

The UI must use `Unpoly.Blazor.Shadcn` components and the shared compact Sahara theme. Similar editors follow the product-dialog typography and spacing rules, use flat surfaces without shadows, and remain usable at narrow widths. Native HTML controls are prohibited when the component library provides an equivalent.

## Constraints

- Preserve the offline-first MAUI Blazor architecture; login and authorization require no server, internet, OAuth provider, or cloud identity service.
- Reuse the SQLite database and asynchronous store pattern.
- Keep authorization policy in `Pos.Core` services/interfaces rather than only in Razor markup.
- Evaluate claims server/service-side immediately before privileged reads and mutations.
- All authentication, role, claim, shift, and authorization copy is Vietnamese.
- Login, role editing, claim assignment, and shift opening are keyboard-operable and expose validation accessibly.
- Opening cash uses bounded integer VND storage; floating point is prohibited.
- Do not clear or mutate existing orders, products, settings, credentials, or work-session attribution during migration.

## Non-goals

- Cloud synchronization or centralized multi-store identity.
- Social login, email recovery, MFA, biometrics, or Windows Hello.
- Administrator-authored executable claim keys or policy expressions.
- Role inheritance, nested roles, organization hierarchies, or multiple-role assignment per account.
- Resource-instance rules such as “edit only orders from my branch.”
- Shift scheduling, attendance, payroll, or shift closing.
- Cash movements, end-of-shift counting, discrepancy reconciliation, or drawer hardware integration.
- Retrospectively assigning users, roles, or shifts to legacy orders.
- Persistent login across application restarts.

## Validation scenarios

1. A fresh database transaction creates seed roles and exactly one initial full administrator.
2. Valid login for an active account with an active role resolves its effective claims and proceeds to shift selection.
3. Missing/inactive roles, malformed claims, and invalid credentials fail closed with generic login feedback.
4. Shift opening validates the selected shift and bounded nonnegative integer VND amount and creates one work session.
5. The default cashier role exposes only sales and checkout.
6. A role administrator creates `Quản lý ca`, assigns selected known claims, and assigns that role to an account.
7. Renaming `Quản lý ca` preserves its ID, users, claims, and access.
8. Revoking `Reports.History` from a role removes history navigation and service access on affected users' next login.
9. Account allow/deny overrides produce the documented effective set, with deny taking precedence.
10. Unknown claim keys never grant access.
11. A user without `Roles.Manage` cannot list or mutate roles/role claims through UI, direct navigation, or services.
12. A delegated role administrator cannot grant any claim they do not hold.
13. An assigned role cannot be deleted; after accounts are reassigned, deletion succeeds if no invariant is violated.
14. Deactivating a role blocks login for assigned accounts and prevents assigning that role to new accounts.
15. The signed-in administrator cannot remove their own user/role administration claims.
16. Concurrent account, role, and claim mutations cannot remove the final full administrator.
17. Legacy accounts migrate to seed roles plus overrides without changing their effective access.
18. Role/claim changes affect the next login while deactivated accounts or inactive roles are rejected on subsequent protected operations.
19. A cashier sale stores cashier, role, and work-session snapshots.
20. Logout clears cart, identity, assigned-role/effective-claim snapshot, and shift context.
21. Passwords never appear in SQLite plaintext, logs, exceptions, or retained UI state.
22. Existing unattributed orders remain readable as legacy data.

## Success signal

Administrators can manage an arbitrary local set of business roles and flexibly assign known permission claims to each role. Accounts receive access from immutable role identity plus explicit account overrides; role names carry no authority. Navigation, routes, and core operations evaluate the same fail-closed effective claims. The POS still requires secure offline login and shift opening, preserves cashier/work-session attribution, migrates existing accounts without access changes, and transactionally prevents self-lockout or loss of the final full administrator.
