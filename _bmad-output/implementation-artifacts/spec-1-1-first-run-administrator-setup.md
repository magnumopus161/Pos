---
title: 'Story 1.1: First-Run Administrator Setup'
type: 'feature'
created: '2026-09-05'
status: 'done'
review_loop_iteration: 0
baseline_commit: '1af97c7c85b415dfbd2b2a7fc6f35ce90dc53a2a'
context:
  - _bmad-output/planning-artifacts/epics.md
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** On a fresh local POS database, the app must not enter sales or administration screens until a recoverable administrator account exists. The current setup flow exists, but Story 1.1 requires hardening around first-user gating, password confirmation/strength, accessible Vietnamese validation, full default administrator permissions, and transactional protection against concurrent setup submissions.

**Approach:** Keep the existing offline MAUI Blazor + SQLite flow and improve the first-run setup path end to end: route gate, setup UI validation, account creation contract, and store-level atomic creation guard. Store only a versioned salted password hash and seed the first account as an active full administrator.

## Boundaries & Constraints

**Always:** Work offline against the existing SQLite database path and async storage pattern. Use `Unpoly.Blazor.Shadcn` UI components where equivalents exist. All setup validation and errors shown to users must be Vietnamese and accessible. Usernames must be trimmed, normalized, and unique case-insensitively. Passwords must never be stored, logged, or retained in plaintext after completion/failure.

**Ask First:** If a migration/table redesign would require clearing existing users, orders, products, settings, or changing the app database path, halt and ask. If the existing Shadcn component library lacks an equivalent component for a needed control, use the closest existing project pattern and note it.

**Never:** Do not add cloud identity, OAuth, server auth, persistent login, MFA, email recovery, or arbitrary roles. Do not implement login throttling, shift opening, or user-management screens in this story except where needed to keep setup routing coherent.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|--------------|---------------------------|----------------|
| Fresh database gate | `users` table is absent or empty and any route is requested | App routes to `/setup`; protected app screens are inaccessible | No data mutation until valid setup submit |
| Setup form success | Display name, unique username, valid password, matching confirmation | One active `Administrator` account is persisted with all default permissions and hash-only password storage | Password fields are cleared after submit |
| Duplicate/concurrent setup | Another user is created between initial check and setup save | Setup does not create a second initial admin | Safe Vietnamese error such as setup already completed |
| Invalid setup input | Blank display name, short username, weak password, or mismatched confirmation | Account is not created; accessible Vietnamese validation is shown | Password fields are cleared after failure |
| Completed setup revisit | At least one user exists and `/setup` is opened | Setup is no longer reachable; user is routed to login or current auth flow | No account mutation |

</frozen-after-approval>

## Code Map

- `src/Pos.Core/Authentication.cs` -- Defines `UserRole`, `PosPermission`, `UserAccount`, `IUserStore`, `IPasswordHasher`, `AccessPolicy`, and `AuthSession.SetupAdministratorAsync`; current setup validates basic fields and creates admin defaults but only does count-before-save, uses `ToUpperInvariant` normalization, and has no atomic first-admin store API.
- `src/Pos.Data/SqliteAuthenticationStore.cs` -- SQLite rows/stores for `users` and `work_sessions`, plus `Pbkdf2PasswordHasher`; `SqliteUserStore.SaveAsync` uses `InsertOrReplaceAsync` and unique `NormalizedUsername`, but no transaction-scoped create-first-user method exists.
- `src/Pos.App/Components/Pages/Setup.razor` -- Existing `/setup` Shadcn form with display name, username, password, confirmation, Vietnamese copy, and password clearing after submit; needs stronger accessible validation and must call hardened setup contract.
- `src/Pos.App/Components/AppRouteView.razor` -- Route gate already redirects to `/setup` when `Auth.NeedsSetupAsync()` is true and prevents setup revisit once users exist; verify it remains coherent.
- `src/Pos.App/MauiProgram.cs` -- Registers `IUserStore`, `IWorkSessionStore`, `IPasswordHasher`, `AuthSession`, and authorization wrappers using one SQLite database path.
- `tests/Pos.Core.Tests/AuthenticationTests.cs` -- Existing unit tests cover PBKDF2 hash opacity, first account admin defaults, login basics, shift basics, cashier defaults; extend with Story 1.1 edge cases.
- `tests/Pos.App.Tests/RedesignedSurfacesTests.cs` -- Existing app/UI tests currently modified by unrelated work; avoid overwriting unless a setup UI assertion is clearly required.

## Tasks & Acceptance

**Execution:**
- [x] `src/Pos.Core/Authentication.cs` -- Add/adjust setup-account contract so first administrator creation is atomic, validates display name/username/password strength, normalizes usernames consistently, creates active full administrator defaults, and returns safe Vietnamese errors.
- [x] `src/Pos.Data/SqliteAuthenticationStore.cs` -- Implement the SQLite-backed atomic first-administrator creation path using the existing connection/table and a transaction/recheck; preserve existing database path and async access pattern.
- [x] `src/Pos.App/Components/Pages/Setup.razor` -- Harden setup form validation/accessibility, keep Shadcn components, require matching confirmation, clear password fields after success/failure, and show Vietnamese errors.
- [x] `src/Pos.App/Components/AppRouteView.razor` -- Verify first-run and completed-setup routing still gates `/setup` correctly; adjust only if needed for Story 1.1 behavior.
- [x] `tests/Pos.Core.Tests/AuthenticationTests.cs` -- Add unit coverage for invalid setup input, duplicate/concurrent setup prevention, username normalization, full administrator defaults, and no plaintext password storage.
- [x] `tests/Pos.App.Tests` -- Add or adjust setup UI/routing tests only if existing test infrastructure supports it without touching unrelated dirty redesign work.

**Acceptance Criteria:**
- Given the local SQLite database has no users, when the app starts or any protected route is requested, then the operator is routed to first-run administrator setup and sales/admin screens are inaccessible until setup succeeds.
- Given the setup form is displayed, when the operator enters display name, username, password, and password confirmation, then required fields, username normalization, password confirmation, and password strength are validated with Vietnamese accessible validation copy.
- Given two setup submissions happen concurrently, when both attempt to create the initial administrator, then only one transaction succeeds after rechecking that no user exists and the losing submission receives a safe Vietnamese error.
- Given setup succeeds, when the user record is persisted, then the first account is active, has role `Administrator`, has every default administrator permission, and stores only a versioned salted password hash.

## Design Notes

The cleanest boundary is to move first-admin atomicity into the user store instead of trying to make `AuthSession` count and save separately. A store method such as `TryCreateFirstAsync(UserAccount user)` lets the in-memory test store simulate concurrency while the SQLite store performs the real transaction and zero-user recheck.

## Verification

**Commands:**
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj` -- passed: 57/57 tests.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj` -- passed: 13/13 tests.

## Suggested Review Order

**Setup creation contract**

- First-run entry point validates, hashes, and delegates atomic creation.
  [`Authentication.cs:101`](../../src/Pos.Core/Authentication.cs#L101)

- Store contract exposes compare-and-create semantics for first administrator.
  [`Authentication.cs:45`](../../src/Pos.Core/Authentication.cs#L45)

- SQLite transaction rechecks emptiness before inserting the first user.
  [`SqliteAuthenticationStore.cs:68`](../../src/Pos.Data/SqliteAuthenticationStore.cs#L68)

**Credential normalization and safety**

- Username cleaning applies consistent trim and Unicode normalization.
  [`Authentication.cs:81`](../../src/Pos.Core/Authentication.cs#L81)

- Shared credential validation enforces setup input and password strength.
  [`Authentication.cs:190`](../../src/Pos.Core/Authentication.cs#L190)

- Common-password screening rejects predictable administrator credentials.
  [`Authentication.cs:199`](../../src/Pos.Core/Authentication.cs#L199)

**Setup UI behavior**

- Setup form communicates stronger password requirements before submission.
  [`Setup.razor:29`](../../src/Pos.App/Components/Pages/Setup.razor#L29)

- Vietnamese errors are exposed through assertive alert semantics.
  [`Setup.razor:37`](../../src/Pos.App/Components/Pages/Setup.razor#L37)

- Password fields are cleared after confirmation mismatch or setup attempt.
  [`Setup.razor:54`](../../src/Pos.App/Components/Pages/Setup.razor#L54)

**Regression coverage**

- Core tests cover invalid/common credentials and no persisted users.
  [`AuthenticationTests.cs:35`](../../tests/Pos.Core.Tests/AuthenticationTests.cs#L35)

- Core tests cover normalization and duplicate first-admin prevention.
  [`AuthenticationTests.cs:48`](../../tests/Pos.Core.Tests/AuthenticationTests.cs#L48)

- Core tests cover concurrent first-run setup creating only one admin.
  [`AuthenticationTests.cs:62`](../../tests/Pos.Core.Tests/AuthenticationTests.cs#L62)

- App tests cover fresh database redirecting protected pages to setup.
  [`FirstRunSetupTests.cs:13`](../../tests/Pos.App.Tests/FirstRunSetupTests.cs#L13)

- App tests cover completed setup redirecting setup page to login.
  [`FirstRunSetupTests.cs:27`](../../tests/Pos.App.Tests/FirstRunSetupTests.cs#L27)

- App tests cover accessible confirmation errors and password clearing.
  [`FirstRunSetupTests.cs:41`](../../tests/Pos.App.Tests/FirstRunSetupTests.cs#L41)
