---
id: SPEC-role-based-login
companions: []
sources: []
---

> **Canonical contract.** This SPEC and the files in `companions:` are the complete, preservation-validated contract for what to build, test, and validate. Source documents listed in frontmatter are for traceability only.

# Local Login, Account Permissions, and Work Shifts

## Why

The POS currently opens directly into operational and administrative screens. Anyone with terminal access can sell products, view revenue, change the catalog, and alter system settings. The application needs local authentication, per-account authorization, and a required work-shift opening step so sales are attributable to both a user and a shift, while cashiers only see the sales workflow.

## Default access profiles

Roles provide safe defaults, while effective permissions are stored and enforced per account.

| Capability | Cashier default | Administrator default |
|---|:---:|:---:|
| Sign in, select shift, and sign out | ✓ | ✓ |
| Access sales screen and edit current cart | ✓ | ✓ |
| Complete payment and print receipt | ✓ | ✓ |
| View order/revenue reports | — | ✓ |
| View transaction history | — | ✓ |
| Create, edit, archive, or restore products | — | ✓ |
| Change store, VAT, payment, or system settings | — | ✓ |
| Manage users and account permissions | — | ✓ |

- `Cashier` defaults to sales and checkout permissions only.
- `Administrator` defaults to every permission and inherits cashier capabilities.
- An administrator may grant or revoke individual permissions on another account.
- The sidebar and routes are generated from the signed-in account's effective permissions, not from role name alone.
- Effective permissions are snapshotted at login and shift opening; account or permission changes take effect on that account's next login.
- Security invariants such as managing users and preserving the last administrator cannot be bypassed by a custom permission combination.
- A **full administrator** is an active `Administrator` account with `Users.Manage` and every default administrator permission.
- Any operation that could remove the final full administrator, including concurrent deactivation, demotion, or permission edits, must be rejected inside the same SQLite transaction that attempts the change.

## Capabilities

- **CAP-1 — First-run administrator setup**
  - **intent:** When no user exists, the application presents a one-time setup flow. The operator creates the initial administrator using a display name, unique username, and password.
  - **success:** A fresh database cannot enter the POS until an administrator is created. The first account has the `Administrator` role and full permissions, and setup is no longer reachable afterward. Initial administrator creation is transactional and rechecks that no user exists before commit, preventing concurrent first-run submissions from creating multiple initial administrators.

- **CAP-2 — Local login**
  - **intent:** An active user signs in with username and password entirely offline against local SQLite data.
  - **success:** Valid credentials proceed to shift opening. Invalid credentials show a generic Vietnamese error that does not reveal whether the username exists. Empty or malformed input is validated before submission. Repeated failed attempts are locally throttled with a short delay or lockout, reset on successful login, and continue to use the same generic error.

- **CAP-3 — Required shift opening**
  - **intent:** After authentication and before entering the application, the user must choose exactly one shift (`Sáng`, `Chiều`, or `Tối`) and enter the physical cash amount present in the drawer at the start of that shift.
  - **success:** The user cannot reach the sales or administration shell until a shift is selected and a valid opening cash amount is confirmed. Opening cash accepts zero or a positive integer VND amount, rejects negative/non-numeric/out-of-range values, defines a maximum supported drawer amount that fits the storage type, and uses integer VND formatting.

- **CAP-4 — Work-session record**
  - **intent:** Confirming shift opening creates a work-session record tied to the authenticated account, selected shift, local business date, opening cash, and opening timestamp.
  - **success:** Every authenticated application session references exactly one immutable work-session ID. Refresh/navigation does not create duplicate sessions: once shift confirmation succeeds, the current in-memory/protected session context reuses that work-session ID until logout or application close. A new login requires a new shift selection and opening-cash declaration. The business date is the local date captured at shift opening and is not recalculated if the session crosses midnight.

- **CAP-5 — Authenticated session and logout**
  - **intent:** Identity, effective permissions, and current work shift remain available across Blazor navigation for the current application session. The sidebar identifies the user, role, and shift and provides logout.
  - **success:** Navigation does not prompt again during the session. Logout clears the current cart, work-session context, authenticated identity, and permission snapshot, then returns to `/login`. Closing and reopening the application requires login and shift opening again; persistent login across restarts is prohibited.

- **CAP-6 — Authenticated route protection**
  - **intent:** Every route is authenticated by default except `/login` and first-run setup. Shift opening is also required before protected application routes become available.
  - **success:** A logged-out visit to a protected route redirects to `/login`. `/open-shift` requires an authenticated user but does not require an existing work session. An authenticated user without an opened work session is redirected to `/open-shift`. After completion, the original route is restored only when it is a known local route and the account has permission for it; otherwise the user lands on the first permitted route.

- **CAP-7 — Per-account authorization**
  - **intent:** Each account has an explicit effective permission set. Route visibility and core operations use that permission set, allowing accounts to differ even when they share a default role.
  - **success:** Changing an account's permissions changes its available navigation and operations on its next login. Active sessions retain the permission snapshot captured at login/shift opening, except deactivated accounts are rejected on subsequent protected navigation and privileged service calls. Missing, unknown, or malformed permissions grant no access.

- **CAP-8 — Cashier-restricted experience**
  - **intent:** A default cashier only sees the sales screen and actions directly required to complete a sale. Revenue reports, transaction history, menu management, user management, and system settings are neither visible nor accessible.
  - **success:** A cashier can create a cart, checkout, and print a receipt. The sidebar contains only the sales destination and account/logout section. Direct navigation to `/orders`, `/history`, `/menu-management`, `/settings`, or user administration is denied.

- **CAP-9 — Administrator experience**
  - **intent:** Administrators can perform sales and access reports, transaction history, catalog management, system settings, shift data, and user administration.
  - **success:** An administrator with default permissions can access every application route and see the cashier, shift, and opening cash associated with relevant operational records.

- **CAP-10 — Authorization enforcement**
  - **intent:** Authorization is enforced in application services/actions as well as route and UI visibility. Direct navigation or invoking a restricted operation cannot bypass account permissions.
  - **success:** Unauthorized attempts to read revenue or mutate catalog, settings, users, or permissions return a common authorization failure result, expose no protected data or existence details, and change no SQLite state.

- **CAP-11 — Permission-aware sidebar**
  - **intent:** Navigation only presents destinations allowed by effective permissions. The account area shows display name, localized role (`Thu ngân` or `Quản trị viên`), and current shift.
  - **success:** A default cashier sees only `Bán hàng`. Administrators see all default destinations. Custom accounts see exactly their permitted destinations. Collapsed-sidebar tooltips and active-route styling continue to work.

- **CAP-12 — Local account administration**
  - **intent:** Administrators can list accounts, create accounts, assign a default role, customize permissions, reset passwords, and deactivate/reactivate accounts.
  - **success:** Usernames are trimmed, Unicode-normalized, and unique case-insensitively. Deactivated accounts cannot log in. Permission editing clearly shows deviations from role defaults. A signed-in administrator cannot remove their own account-management capability, deactivate/demote themselves, or leave the system without an active full administrator. These checks run transactionally so concurrent edits cannot bypass them.

- **CAP-13 — Credential security**
  - **intent:** Passwords are never stored or logged in plaintext. Each credential is stored as a versioned, salted password hash produced by a maintained .NET password-hashing API.
  - **success:** SQLite contains no recoverable password. Authentication uses the hashing implementation's constant-time verification. Password fields are masked and cleared after failure or completion. Password creation and reset require confirmation, reject empty/common/trivially short passwords, and document the minimum length. Outdated hash payloads are rehashed with the current algorithm after successful verification.

- **CAP-14 — Sale attribution**
  - **intent:** Every completed order records the authenticated user's immutable ID, display-name snapshot, and current work-session ID.
  - **success:** New orders can be traced to cashier and shift even if the account is later renamed or deactivated. Existing orders without attribution remain readable as legacy records.

- **CAP-15 — Shift information for reporting**
  - **intent:** Authorized administrators can filter or identify orders by business date, shift, and cashier and can view the declared opening cash for a work session.
  - **success:** Revenue/history data can distinguish `Sáng`, `Chiều`, and `Tối` sessions and displays cashier attribution. Users without reporting permission cannot read totals, revenue, opening cash, or history through UI or service calls.

## Permission contract

The initial closed permission set is:

- `Sales.Access` — open sales screen and edit cart.
- `Sales.Checkout` — complete payment and print receipt.
- `Reports.Orders` — view order and revenue reports.
- `Reports.History` — view transaction history.
- `Catalog.Manage` — create, update, archive, and restore products.
- `Settings.Manage` — change store, tax, payment, and system settings.
- `Users.Manage` — create/deactivate users, assign roles, reset passwords, and edit permissions.

Opening-cash and shift-attribution visibility are covered by the reporting permissions that expose the relevant report: `Reports.Orders` for order/revenue reports and `Reports.History` for transaction history. Users without the relevant reporting permission cannot read opening cash through UI or services.

Unknown permission keys grant nothing. `Users.Manage` is reserved for active administrators and cannot be assigned to a cashier account independently.

## Data contract

- Add a local `users` table with at least: immutable ID, unique normalized username, display name, role, password-hash payload/version, active flag, created timestamp, and updated timestamp.
- Persist per-account permissions in a normalized user-permission table or an equivalently queryable typed representation; do not encode authorization as display labels.
- Add a `work_sessions` table with at least: immutable ID, user ID, role/display-name snapshot, business date captured at shift opening, shift enum, opening cash in integer VND minor units, opened timestamp, and an opening-only lifecycle invariant. End-of-shift close status/counting is out of scope.
- Add nullable cashier ID, cashier display-name snapshot, and work-session ID fields to persisted orders for backward compatibility.
- User deletion is prohibited while users are referenced by work sessions or orders; deactivation is the supported way to remove login access.
- Existing orders remain readable and display `Không xác định / Dữ liệu cũ` when attribution is absent.
- Role values are closed and typed: `Cashier` and `Administrator`.
- Shift values are closed and typed: `Morning`, `Afternoon`, and `Evening`, displayed as `Sáng`, `Chiều`, and `Tối`.

## Constraints

- Preserve the offline-first MAUI Blazor architecture; authentication and shift opening must not require a server, internet connection, OAuth provider, or cloud identity service.
- Reuse the existing SQLite database path and asynchronous storage pattern.
- Use `Unpoly.Blazor.Shadcn` components for login, shift selection, access denied, user management, forms, alerts, tables, sidebar, and empty states. Do not use native HTML when the library has an equivalent component.
- Keep authorization policy in `Pos.Core` interfaces/services so restricted reads and mutations are not protected only by Razor markup.
- All authentication, shift, permission, and authorization copy is Vietnamese.
- Login and shift opening must be keyboard-operable, expose validation accessibly, and submit with Enter.
- Opening cash is stored as an integer VND amount within a documented maximum bound; floating-point storage is prohibited.
- Do not clear or mutate existing orders, products, or settings during migration.

## Non-goals

- Cloud synchronization or centralized multi-store identity.
- Social login, email recovery, MFA, biometrics, or Windows Hello.
- Arbitrary user-defined roles; this scope has two role templates plus per-account permissions.
- Shift scheduling, attendance, payroll, employee time tracking, or shift closing workflows.
- Cash movements, end-of-shift cash counting, discrepancy reconciliation, or cash-drawer hardware integration.
- Retrospectively assigning users or shifts to legacy orders.
- Persisting login across application restarts.

## Validation scenarios

1. A fresh database only permits first-run administrator setup.
2. Valid login proceeds to required shift selection rather than directly to the POS.
3. Shift opening rejects a missing shift, negative cash, and malformed cash input.
4. Selecting `Sáng` with `1.000.000 ₫` creates one work session and enters the application.
5. A default cashier sidebar shows only sales and account/logout information.
6. A cashier completes a sale; the order records cashier and work-session IDs.
7. A cashier cannot view revenue, orders report, history, catalog management, settings, users, or opening-cash data through direct navigation or service calls.
8. An administrator can access all screens and inspect sales by cashier and shift.
9. An administrator customizes another account's permissions; they take effect on that account's next login.
10. Unknown permission values grant no access.
11. A deactivated account cannot log in.
12. The final full administrator cannot be deactivated, demoted, or stripped of `Users.Manage`.
13. Logout clears cart, identity, and shift context; the next login requires a new shift opening.
14. Existing legacy orders remain readable while new orders contain complete attribution.
15. Passwords never appear in SQLite plaintext, logs, exceptions, or retained UI state.
16. Repeated invalid login attempts are throttled without revealing whether the username exists.
17. Concurrent first-run setup and final-administrator edits cannot create duplicate initial administrators or remove the last full administrator.
18. Permission changes apply on the changed account's next login, while deactivation blocks subsequent protected navigation and privileged service calls.
19. Opening cash rejects values above the documented maximum and stores only integer VND.

## Success signal

The POS starts at setup or login and requires a declared `Sáng`, `Chiều`, or `Tối` work session with opening cash before use. A default cashier sees and can invoke only the sales workflow, while revenue, reports, configuration, catalog, and account administration remain inaccessible. Administrators can manage per-account permissions and inspect shift-attributed sales. Authorization is enforced in both navigation and core operations, every new sale is attributable to a user and work session, existing data remains intact, and the complete flow works offline.
