---
stepsCompleted:
  - step-01-validate-prerequisites
  - step-02-design-epics
  - step-03-create-stories
  - step-04-final-validation
inputDocuments:
  - _bmad-output/specs/spec-role-based-login/SPEC.md
---

# Pos - Epic Breakdown

## Overview

This document provides the complete epic and story breakdown for Pos, decomposing the requirements from the available role-based login SPEC into implementable stories.

## Requirements Inventory

### Functional Requirements

FR1: When no user exists, the application must present a one-time first-run administrator setup flow before allowing POS access.
FR2: The initial administrator setup must create an active Administrator account with full default permissions using display name, unique username, and password.
FR3: Initial administrator creation must be transactional and prevent concurrent first-run submissions from creating multiple initial administrators.
FR4: Active users must sign in offline using username and password against local SQLite data.
FR5: Invalid login attempts must show a generic Vietnamese error that does not reveal whether the username exists.
FR6: Empty or malformed login input must be validated before submission.
FR7: Repeated failed login attempts must be locally throttled with a short delay or lockout and reset after successful login.
FR8: After authentication, the user must choose exactly one shift: Sáng, Chiều, or Tối.
FR9: After authentication, the user must enter the physical opening cash amount in the drawer before entering the POS shell.
FR10: Shift opening must reject missing shift, negative cash, non-numeric cash, out-of-range cash, and malformed cash values.
FR11: Opening cash must accept zero or positive integer VND values and format them as integer VND.
FR12: Confirming shift opening must create one immutable work-session record tied to authenticated account, shift, local business date, opening cash, and opening timestamp.
FR13: Refresh/navigation must reuse the current work-session ID and must not create duplicate work sessions.
FR14: The business date for a work session must be captured at shift opening and not recalculated if the session crosses midnight.
FR15: A new login must require a new shift selection and opening-cash declaration.
FR16: Identity, effective permission snapshot, and current work shift must remain available across Blazor navigation during the current application session.
FR17: Logout must clear cart, work-session context, authenticated identity, and permission snapshot, then return to `/login`.
FR18: Closing and reopening the application must require login and shift opening again.
FR19: Every route must require authentication by default except `/login`, first-run setup, and the authenticated pre-work-session `/open-shift` flow.
FR20: Logged-out visits to protected routes must redirect to `/login`.
FR21: Authenticated users without an opened work session must redirect to `/open-shift`.
FR22: After shift opening, original route restoration must occur only for known local routes the account can access; otherwise the user lands on the first permitted route.
FR23: Each account must have an explicit effective permission set independent of role defaults.
FR24: Route visibility and core operations must use the signed-in account's effective permissions, not role name alone.
FR25: Permission changes must affect an account's available navigation and operations on that account's next login.
FR26: Active sessions must retain the permission snapshot captured at login/shift opening, except deactivated accounts are rejected on subsequent protected navigation and privileged service calls.
FR27: Missing, unknown, or malformed permissions must grant no access.
FR28: A default cashier must only see and access sales and checkout workflows.
FR29: A cashier must be denied direct navigation and service access to orders, history, menu management, settings, user administration, reports, revenue, and opening-cash data.
FR30: A default administrator must access every application route and administrative workflow.
FR31: Authorization must be enforced in application services/actions as well as route and UI visibility.
FR32: Unauthorized service/action attempts must return a common authorization failure result, expose no protected data or existence details, and mutate no SQLite state.
FR33: The sidebar must only show destinations allowed by the account's effective permissions.
FR34: The sidebar account area must show display name, localized role, current shift, and logout.
FR35: Collapsed-sidebar tooltips and active-route styling must continue to work with permission-filtered navigation.
FR36: Administrators must be able to list accounts, create accounts, assign default role, customize permissions, reset passwords, deactivate accounts, and reactivate accounts.
FR37: Usernames must be trimmed, Unicode-normalized, and unique case-insensitively.
FR38: Deactivated accounts must not be able to log in.
FR39: Deactivated accounts with active sessions must be blocked on subsequent protected navigation and privileged service calls.
FR40: Permission editing must clearly show deviations from role defaults.
FR41: A signed-in administrator must not remove their own account-management capability, deactivate themselves, demote themselves, or leave the system without an active full administrator.
FR42: Full-administrator preservation checks must run transactionally so concurrent edits cannot bypass them.
FR43: Passwords must be stored as versioned, salted password hashes using a maintained .NET password-hashing API.
FR44: Authentication must verify password hashes using the hashing implementation's constant-time verification.
FR45: Password creation and reset must require confirmation, reject empty/common/trivially short passwords, and document the minimum length.
FR46: Outdated password hash payloads must be rehashed with the current algorithm after successful verification.
FR47: Password fields must be masked and cleared after failure or completion.
FR48: Every completed order must record authenticated user immutable ID, display-name snapshot, and current work-session ID.
FR49: Existing orders without attribution must remain readable and display legacy/unknown attribution copy.
FR50: Authorized administrators must be able to filter or identify orders by business date, shift, and cashier.
FR51: Authorized administrators must be able to view declared opening cash for a work session through permitted reports.
FR52: Users without reporting permission must not read totals, revenue, opening cash, or history through UI or services.
FR53: Opening-cash and shift-attribution visibility must be governed by `Reports.Orders` and `Reports.History` according to the report being accessed.
FR54: User deletion must be prohibited while users are referenced by work sessions or orders; deactivation is the supported access-removal path.

### NonFunctional Requirements

NFR1: Authentication, authorization, account administration, and shift opening must work entirely offline without server, internet, OAuth, or cloud identity dependencies.
NFR2: The solution must preserve the offline-first MAUI Blazor architecture.
NFR3: The solution must reuse the existing SQLite database path and asynchronous storage pattern.
NFR4: Authorization policy must live in `Pos.Core` interfaces/services, not only in Razor markup.
NFR5: Authentication, shift, permission, and authorization UI copy must be Vietnamese.
NFR6: Login and shift opening must be keyboard-operable and submit with Enter.
NFR7: Login and shift opening validation must be exposed accessibly.
NFR8: Opening cash must be stored as an integer VND amount within a documented maximum bound; floating-point storage is prohibited.
NFR9: Existing orders, products, and settings must not be cleared or mutated during migration.
NFR10: SQLite must never contain recoverable/plaintext passwords.
NFR11: Passwords must never appear in logs, exceptions, or retained UI state.
NFR12: Unknown permission keys must fail closed by granting nothing.
NFR13: Persistent login across application restarts is prohibited.
NFR14: Role values must be closed and typed: `Cashier` and `Administrator`.
NFR15: Shift values must be closed and typed: `Morning`, `Afternoon`, and `Evening`, displayed as `Sáng`, `Chiều`, and `Tối`.
NFR16: Use `Unpoly.Blazor.Shadcn` components for login, shift selection, access denied, user management, forms, alerts, tables, sidebar, and empty states when the library has an equivalent component.

### Additional Requirements

- Add a local `users` table with immutable ID, normalized username, display name, role, password-hash payload/version, active flag, created timestamp, and updated timestamp.
- Persist per-account permissions in a normalized user-permission table or equivalently queryable typed representation; authorization must not be encoded as display labels.
- Add a `work_sessions` table with immutable ID, user ID, role/display-name snapshot, business date captured at shift opening, shift enum, opening cash in integer VND minor units, opened timestamp, and an opening-only lifecycle invariant.
- Add nullable cashier ID, cashier display-name snapshot, and work-session ID fields to persisted orders for backward compatibility.
- Preserve existing legacy orders and show `Không xác định / Dữ liệu cũ` when attribution is absent.
- Implement the closed permission set: `Sales.Access`, `Sales.Checkout`, `Reports.Orders`, `Reports.History`, `Catalog.Manage`, `Settings.Manage`, `Users.Manage`.
- Reserve `Users.Manage` for active administrators; it cannot be assigned independently to a cashier account.
- Define a maximum supported opening-cash amount that fits the chosen integer storage type.
- Treat work sessions as opening-only; shift closing, cash counting, discrepancy reconciliation, and cash drawer hardware are out of scope.

### UX Design Requirements

UX-DR1: Build first-run setup, login, shift selection, access denied, user management, forms, alerts, tables, sidebar, and empty states with `Unpoly.Blazor.Shadcn` components when equivalent components exist.
UX-DR2: Login UI must show Vietnamese validation and generic failure copy without revealing whether the username exists.
UX-DR3: Shift-opening UI must require one of `Sáng`, `Chiều`, or `Tối` and an opening-cash input with integer VND formatting.
UX-DR4: Login and shift-opening forms must be keyboard-operable and submit with Enter.
UX-DR5: Login and shift-opening validation must be accessible to assistive technology.
UX-DR6: Password fields must be masked and cleared after failure or completion.
UX-DR7: Cashier sidebar must show only `Bán hàng` plus account/logout information.
UX-DR8: Administrator sidebar must show all default destinations.
UX-DR9: Custom-account sidebar must show exactly permitted destinations.
UX-DR10: Sidebar account area must show display name, localized role (`Thu ngân` or `Quản trị viên`), and current shift.
UX-DR11: Permission editing UI must clearly show deviations from role defaults.
UX-DR12: Collapsed-sidebar tooltips and active-route styling must continue to work after permission filtering.
UX-DR13: Legacy orders without attribution must display `Không xác định / Dữ liệu cũ`.

### FR Coverage Map

FR1: Epic 1 - First-run setup gate.
FR2: Epic 1 - Initial administrator account creation.
FR3: Epic 1 - Transactional first-run administrator protection.
FR4: Epic 1 - Offline local login.
FR5: Epic 1 - Generic Vietnamese login failure.
FR6: Epic 1 - Login input validation.
FR7: Epic 1 - Failed-attempt throttling.
FR8: Epic 2 - Shift selection.
FR9: Epic 2 - Opening-cash declaration.
FR10: Epic 2 - Shift-opening validation.
FR11: Epic 2 - Integer VND cash formatting.
FR12: Epic 2 - Work-session record creation.
FR13: Epic 2 - Idempotent work-session reuse.
FR14: Epic 2 - Business date capture.
FR15: Epic 2 - New login requires new shift opening.
FR16: Epic 1 - Auth/session context across navigation.
FR17: Epic 1 - Logout clears session/cart/context.
FR18: Epic 1 - No persistent login across restarts.
FR19: Epic 3 - Authenticated route default.
FR20: Epic 3 - Logged-out protected-route redirect.
FR21: Epic 2 - Authenticated users without shifts redirect to open shift.
FR22: Epic 3 - Safe original-route restoration.
FR23: Epic 3 - Explicit per-account permission set.
FR24: Epic 3 - Effective permissions drive routes/operations.
FR25: Epic 3 - Permission changes apply next login.
FR26: Epic 3 - Permission snapshot and deactivation revalidation.
FR27: Epic 3 - Unknown/malformed permissions grant no access.
FR28: Epic 3 - Cashier-only sales/checkout experience.
FR29: Epic 3 - Cashier denial for restricted areas/services.
FR30: Epic 3 - Administrator default access.
FR31: Epic 3 - Service/action authorization enforcement.
FR32: Epic 3 - Common authorization failure result.
FR33: Epic 3 - Permission-aware sidebar destinations.
FR34: Epic 3 - Sidebar account area.
FR35: Epic 3 - Sidebar tooltip/active styling preservation.
FR36: Epic 4 - Account administration workflows.
FR37: Epic 1 - Username normalization/uniqueness.
FR38: Epic 1 - Deactivated accounts cannot log in.
FR39: Epic 4 - Active-session deactivation behavior.
FR40: Epic 4 - Permission deviation display.
FR41: Epic 4 - Self-lockout and final-admin prevention.
FR42: Epic 4 - Transactional full-admin preservation.
FR43: Epic 1 - Versioned salted password hashes.
FR44: Epic 1 - Constant-time password verification.
FR45: Epic 1 - Password rules and confirmation.
FR46: Epic 1 - Password hash upgrade.
FR47: Epic 1 - Mask and clear password fields.
FR48: Epic 2 - Completed order attribution.
FR49: Epic 2 - Legacy order attribution display.
FR50: Epic 4 - Admin order filters by date/shift/cashier.
FR51: Epic 4 - Admin opening-cash visibility.
FR52: Epic 3 - Reporting permission denial.
FR53: Epic 3 - Opening-cash/reporting permission mapping.
FR54: Epic 2 - Prohibit deletion for referenced users.

## Epic List

### Epic 1: Secure Local Access and First-Run Setup

Users can initialize the POS securely, sign in offline, and maintain a current authenticated session without persistent login across restarts.

**FRs covered:** FR1, FR2, FR3, FR4, FR5, FR6, FR7, FR16, FR17, FR18, FR37, FR38, FR43, FR44, FR45, FR46, FR47

### Epic 2: Required Shift Opening and Work-Session Attribution

Authenticated users must open a shift with valid opening cash before entering the application, and every new sale is attributable to the user and work session.

**FRs covered:** FR8, FR9, FR10, FR11, FR12, FR13, FR14, FR15, FR21, FR48, FR49, FR54

### Epic 3: Permission-Based Navigation and Protected Operations

Users only see and invoke workflows their effective permissions allow; unauthorized direct navigation and service calls fail safely.

**FRs covered:** FR19, FR20, FR22, FR23, FR24, FR25, FR26, FR27, FR28, FR29, FR30, FR31, FR32, FR33, FR34, FR35, FR52, FR53

### Epic 4: Administrator Account and Permission Management

Administrators can manage user accounts and permissions safely without locking the system out of a recoverable full-administrator state.

**FRs covered:** FR36, FR39, FR40, FR41, FR42, FR50, FR51

## Epic 1: Secure Local Access and First-Run Setup

Users can initialize the POS securely, sign in offline, and maintain a current authenticated session without persistent login across restarts.

### Story 1.1: First-Run Administrator Setup

As a store operator,
I want the POS to require initial administrator setup when no users exist,
So that the system starts in a secure recoverable state.

**Acceptance Criteria:**

**Given** the local SQLite database has no users
**When** the application starts
**Then** the operator is routed to first-run administrator setup
**And** sales/admin screens are inaccessible until setup succeeds.

**Given** the setup form is displayed
**When** the operator enters display name, username, password, and password confirmation
**Then** the system validates required fields, username normalization, password confirmation, and password strength
**And** validation copy is Vietnamese and accessible.

**Given** two setup submissions happen concurrently
**When** both attempt to create the initial administrator
**Then** only one transaction succeeds after rechecking that no user exists
**And** the losing submission receives a safe Vietnamese error.

**Given** setup succeeds
**When** the user record is persisted
**Then** the first account is active, has role `Administrator`, has every default administrator permission, and stores only a versioned salted password hash.

### Story 1.2: Local Login with Secure Credential Verification

As an active user,
I want to sign in with a local username and password,
So that I can use the POS offline without cloud identity.

**Acceptance Criteria:**

**Given** an active user exists
**When** the user enters valid username and password
**Then** authentication verifies the password using the maintained .NET password-hashing API
**And** verification uses the implementation's constant-time verification behavior.

**Given** a password hash payload uses an outdated version
**When** login succeeds
**Then** the password is rehashed with the current algorithm
**And** the upgraded hash payload is saved without exposing plaintext.

**Given** the username or password is invalid
**When** login fails
**Then** the UI shows a generic Vietnamese error that does not reveal whether the username exists
**And** password fields are cleared.

**Given** a user enters empty or malformed input
**When** submitting the login form
**Then** validation occurs before authentication
**And** validation messages are Vietnamese and accessible.

### Story 1.3: Failed Login Throttling

As a store owner,
I want repeated failed login attempts to be throttled locally,
So that terminal access does not allow rapid password guessing.

**Acceptance Criteria:**

**Given** a username or terminal has repeated failed login attempts
**When** the failure threshold is reached
**Then** subsequent attempts are delayed or temporarily locked out locally
**And** the UI still shows only a generic Vietnamese error.

**Given** a throttled account or terminal later authenticates successfully
**When** login succeeds
**Then** the failed-attempt state is reset.

**Given** throttling state is recorded
**When** failures are stored or logged
**Then** plaintext passwords are never stored in SQLite, logs, exceptions, or retained UI state.

### Story 1.4: Authenticated Application Session and Logout

As a signed-in user,
I want my identity and permission snapshot to remain available during navigation,
So that I am not prompted to sign in again during the current app session.

**Acceptance Criteria:**

**Given** a user has successfully authenticated
**When** the app navigates between Blazor routes
**Then** the user identity and effective permission snapshot remain available during the current session.

**Given** the user logs out
**When** logout completes
**Then** the current cart, authenticated identity, work-session context, and permission snapshot are cleared
**And** the app returns to `/login`.

**Given** the application is closed and reopened
**When** the app starts again
**Then** the user must log in again
**And** persistent login across restarts is not used.

### Story 1.5: Deactivated Account Login Rejection

As an administrator,
I want deactivated accounts to be unable to sign in,
So that removed staff cannot regain access.

**Acceptance Criteria:**

**Given** a user account is inactive
**When** the user attempts to log in with valid credentials
**Then** login is rejected
**And** the UI shows the same generic Vietnamese failure message used for invalid credentials.

**Given** username lookup runs during login
**When** usernames are compared
**Then** usernames are trimmed, Unicode-normalized, and compared case-insensitively.

**Given** a deactivated account attempts repeated login
**When** attempts fail
**Then** failure handling does not reveal that the account exists or is deactivated.

## Epic 2: Required Shift Opening and Work-Session Attribution

Authenticated users must open a shift with valid opening cash before entering the application, and every new sale is attributable to the user and work session.

### Story 2.1: Required Shift Opening Gate

As a signed-in user,
I want to be routed to shift opening before entering the POS,
So that every work period starts with an explicit shift.

**Acceptance Criteria:**

**Given** a user is authenticated but has no opened work session
**When** the user navigates to any protected application route
**Then** the user is redirected to `/open-shift`
**And** `/open-shift` does not redirect back to itself.

**Given** the user is on `/open-shift`
**When** the page renders
**Then** the UI requires exactly one shift selection: `Sáng`, `Chiều`, or `Tối`
**And** the form uses Shadcn components when equivalents exist.

**Given** the user submits without selecting a shift
**When** validation runs
**Then** Vietnamese accessible validation is shown
**And** no work session is created.

### Story 2.2: Opening Cash Input and Validation

As a signed-in user,
I want to enter the drawer's opening cash in VND,
So that the work session records the shift's starting cash.

**Acceptance Criteria:**

**Given** the shift-opening form is displayed
**When** the user enters opening cash
**Then** the input accepts zero or a positive integer VND amount
**And** the displayed value uses integer VND formatting.

**Given** the user enters negative, non-numeric, malformed, decimal, or out-of-range cash
**When** the form is submitted
**Then** Vietnamese accessible validation is shown
**And** no work session is created.

**Given** the opening cash value is valid
**When** it is persisted
**Then** it is stored as an integer VND amount within the documented maximum bound
**And** floating-point storage is not used.

### Story 2.3: Work-Session Record Creation and Reuse

As a signed-in user,
I want shift confirmation to create one reusable work-session record,
So that refreshes and navigation do not duplicate my shift opening.

**Acceptance Criteria:**

**Given** an authenticated user selects a valid shift and opening cash
**When** the user confirms shift opening
**Then** one immutable work-session record is created with user ID, role/display-name snapshot, business date, shift enum, opening cash, and opened timestamp.

**Given** the user refreshes or navigates after shift opening
**When** the app restores session context
**Then** the same work-session ID is reused
**And** no duplicate work-session record is created.

**Given** the session crosses midnight
**When** later operations use the work session
**Then** the business date remains the local date captured at shift opening.

**Given** the user logs out and signs in again
**When** authentication succeeds
**Then** the user must select a new shift and declare opening cash again.

### Story 2.4: Sale Attribution to Cashier and Work Session

As a store owner,
I want each completed sale to record cashier and work-session attribution,
So that new orders can be traced to who sold them and during which shift.

**Acceptance Criteria:**

**Given** a signed-in user has an opened work session
**When** the user completes checkout
**Then** the order records cashier immutable ID, cashier display-name snapshot, and current work-session ID.

**Given** the cashier account is later renamed or deactivated
**When** the order is viewed
**Then** the order still shows the original cashier display-name snapshot
**And** attribution remains linked to the immutable user/work-session IDs.

**Given** checkout is attempted without authenticated identity or work-session context
**When** the order completion service runs
**Then** checkout is rejected safely
**And** no unattributed new order is persisted.

### Story 2.5: Legacy Order Compatibility and Referenced User Protection

As an administrator,
I want legacy orders to remain readable and referenced users protected from deletion,
So that historical data stays intact after migration.

**Acceptance Criteria:**

**Given** an existing order has no cashier or work-session attribution
**When** the order is displayed
**Then** it remains readable
**And** attribution displays `Không xác định / Dữ liệu cũ`.

**Given** a user is referenced by an order or work session
**When** deletion is attempted
**Then** deletion is prohibited
**And** deactivation remains the supported way to remove login access.

**Given** the migration runs on an existing database
**When** attribution fields are added
**Then** existing orders, products, and settings are not cleared or mutated.

## Epic 3: Permission-Based Navigation and Protected Operations

Users only see and invoke workflows their effective permissions allow; unauthorized direct navigation and service calls fail safely.

### Story 3.1: Authenticated Route Protection and Safe Redirects

As a POS user,
I want protected routes to enforce login and shift state,
So that unauthorized users cannot access application screens by URL.

**Acceptance Criteria:**

**Given** a logged-out visitor opens a protected route
**When** route protection runs
**Then** the visitor is redirected to `/login`.

**Given** an authenticated user has no opened work session
**When** the user opens a protected application route
**Then** the user is redirected to `/open-shift`.

**Given** the user completes shift opening with an original target route
**When** route restoration runs
**Then** the original route is restored only if it is a known local route and permitted for the account
**And** otherwise the user lands on the first permitted route.

### Story 3.2: Core Permission Model and Effective Permission Snapshot

As an administrator,
I want accounts to have explicit effective permissions,
So that access can differ per account even when roles share defaults.

**Acceptance Criteria:**

**Given** a `Cashier` account is created with default permissions
**When** effective permissions are computed
**Then** the account receives `Sales.Access` and `Sales.Checkout` only.

**Given** an `Administrator` account is created with default permissions
**When** effective permissions are computed
**Then** the account receives every closed permission key.

**Given** an account has custom stored permissions
**When** the account signs in and opens a shift
**Then** the session uses a snapshot of that account's effective permissions.

**Given** permissions are missing, unknown, or malformed
**When** effective permissions are computed
**Then** those permissions grant no access.

### Story 3.3: Permission-Aware Sidebar and Account Display

As a signed-in user,
I want the sidebar to show only destinations I can access,
So that I do not see unavailable workflows.

**Acceptance Criteria:**

**Given** a default cashier is signed in with an opened shift
**When** the sidebar renders
**Then** only `Bán hàng` plus account/logout information are shown.

**Given** a default administrator is signed in with an opened shift
**When** the sidebar renders
**Then** all default destinations are shown.

**Given** a custom account is signed in
**When** the sidebar renders
**Then** exactly the permitted destinations are shown.

**Given** the sidebar account area renders
**When** user details are shown
**Then** it displays display name, localized role (`Thu ngân` or `Quản trị viên`), current shift, and logout.

**Given** the sidebar is collapsed or the current route changes
**When** navigation UI renders
**Then** collapsed tooltips and active-route styling continue to work.

### Story 3.4: Service-Level Authorization Enforcement

As a store owner,
I want protected operations to enforce permissions in core services,
So that direct navigation or UI bypass cannot expose data or mutate state.

**Acceptance Criteria:**

**Given** a user lacks permission for a protected read operation
**When** the service method is invoked directly
**Then** it returns the common authorization failure result
**And** exposes no protected data or existence details.

**Given** a user lacks permission for a protected mutation
**When** the service method is invoked directly
**Then** it returns the common authorization failure result
**And** no SQLite state is changed.

**Given** authorization is implemented
**When** route and UI checks exist
**Then** equivalent enforcement also exists in `Pos.Core` interfaces/services
**And** restricted reads/mutations are not protected only by Razor markup.

### Story 3.5: Cashier Restrictions and Access Denied Experience

As a cashier,
I want to be limited to sales and checkout workflows,
So that I can complete sales without accessing restricted administration data.

**Acceptance Criteria:**

**Given** a default cashier has an opened shift
**When** they use the application normally
**Then** they can access sales, edit the cart, complete payment, and print receipts.

**Given** a cashier attempts direct navigation to `/orders`, `/history`, `/menu-management`, `/settings`, or user administration
**When** route authorization runs
**Then** access is denied
**And** no restricted data is displayed.

**Given** a cashier invokes reporting, catalog, settings, user, permission, revenue, opening-cash, or history service calls
**When** service authorization runs
**Then** the operation returns a common authorization failure result
**And** no protected data is exposed or SQLite state changed.

**Given** access is denied in the UI
**When** the access-denied state renders
**Then** Vietnamese copy and Shadcn components are used where equivalents exist.

### Story 3.6: Reporting Permission Boundaries for Shift and Opening Cash

As an administrator,
I want shift and opening-cash data governed by report permissions,
So that sensitive cash information is only visible in authorized report contexts.

**Acceptance Criteria:**

**Given** a user has `Reports.Orders`
**When** they view order/revenue reports
**Then** they can see permitted shift attribution and opening-cash data relevant to those reports.

**Given** a user has `Reports.History`
**When** they view transaction history
**Then** they can see permitted shift attribution relevant to history.

**Given** a user lacks the relevant reporting permission
**When** they access totals, revenue, opening cash, shift attribution, or history through UI or services
**Then** the request is denied
**And** no protected cash/reporting data is exposed.

## Epic 4: Administrator Account and Permission Management

Administrators can manage user accounts and permissions safely without locking the system out of a recoverable full-administrator state.

### Story 4.1: User Account Administration Screen

As an administrator,
I want to list, create, deactivate, and reactivate user accounts,
So that staff access can be managed locally.

**Acceptance Criteria:**

**Given** an administrator has `Users.Manage`
**When** they open user administration
**Then** they can view local accounts with display name, username, role, active state, and permission summary.

**Given** an administrator creates an account
**When** they provide display name, username, role, password, and password confirmation
**Then** the account is created with normalized unique username, active state, role defaults, and a versioned salted password hash.

**Given** an administrator deactivates or reactivates an account
**When** the action succeeds
**Then** the account active state changes locally
**And** deactivated accounts cannot log in.

**Given** the account administration UI renders
**When** forms, alerts, tables, and empty states are needed
**Then** Shadcn components are used where equivalents exist
**And** all user-facing copy is Vietnamese.

### Story 4.2: Password Reset for Local Accounts

As an administrator,
I want to reset a local user's password,
So that staff can regain access without cloud recovery.

**Acceptance Criteria:**

**Given** an administrator has `Users.Manage`
**When** they reset another account's password
**Then** the new password requires confirmation and meets the documented password rules.

**Given** the reset succeeds
**When** the credential is saved
**Then** only a versioned salted password hash is persisted
**And** plaintext password is not logged, stored, or retained in UI state.

**Given** validation fails
**When** the reset form is submitted
**Then** Vietnamese accessible validation is shown
**And** the password fields are cleared after failure or completion.

### Story 4.3: Role Assignment and Permission Customization

As an administrator,
I want to assign roles and customize account permissions,
So that staff access matches their responsibilities.

**Acceptance Criteria:**

**Given** an administrator edits an account
**When** they choose `Cashier` or `Administrator`
**Then** the UI shows the role's default permissions.

**Given** the administrator customizes permissions
**When** a permission differs from the selected role default
**Then** the UI clearly marks that deviation.

**Given** a cashier account is edited
**When** `Users.Manage` would be assigned independently
**Then** the system rejects the permission combination
**And** explains the restriction in Vietnamese.

**Given** permission changes are saved
**When** the edited account next logs in and opens a shift
**Then** the new effective permission snapshot is used.

### Story 4.4: Full-Administrator Preservation and Self-Lockout Prevention

As an administrator,
I want account-management safeguards,
So that the POS always retains at least one recoverable full administrator.

**Acceptance Criteria:**

**Given** a signed-in administrator edits their own account
**When** they attempt to remove `Users.Manage`, demote themselves, or deactivate themselves
**Then** the action is rejected
**And** no SQLite state is changed.

**Given** an administrator edits any account
**When** the change would leave no active full administrator
**Then** the action is rejected
**And** no SQLite state is changed.

**Given** concurrent edits attempt to remove the final full administrator
**When** the changes are committed
**Then** transactional validation allows only changes that preserve at least one active full administrator.

**Given** a preservation rule rejects a change
**When** the UI reports the failure
**Then** Vietnamese copy explains that at least one full administrator must remain.

### Story 4.5: Deactivation Enforcement for Active Sessions

As an administrator,
I want deactivated accounts to lose privileged access even if they were already signed in,
So that removing staff access takes effect safely.

**Acceptance Criteria:**

**Given** an account is deactivated while it has an active application session
**When** that session attempts protected navigation
**Then** the account active flag is revalidated
**And** the session is blocked and returned to login or access denied.

**Given** a deactivated active session invokes a privileged service call
**When** service authorization runs
**Then** the active flag is revalidated
**And** the common authorization failure result is returned without data exposure or mutation.

**Given** a non-deactivated account has permission changes during an active session
**When** it continues using the app
**Then** its existing permission snapshot remains in effect until next login.

### Story 4.6: Administrator Shift and Cashier Reporting Filters

As an administrator,
I want to inspect sales by cashier, business date, shift, and opening cash,
So that I can reconcile operations by work session.

**Acceptance Criteria:**

**Given** an administrator has the relevant reporting permission
**When** they view order/revenue reports
**Then** they can identify or filter orders by business date, shift, and cashier.

**Given** an administrator views a work-session-linked report
**When** opening cash is displayed
**Then** the declared opening cash is shown only in permitted report contexts.

**Given** a user lacks the relevant reporting permission
**When** they attempt to read cashier/shift/opening-cash report data
**Then** access is denied through both UI and service calls.



