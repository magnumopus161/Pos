# US-31 — Users, roles and permissions

**Capability:** US-31 user and role administration · **Route:** **Tài khoản** (`/users`) · **Applies to:** current development
build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12

## How to use this checklist

1. Use a dedicated, backed-up UAT profile/database.
2. Run `US31-01` onwards in order.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.

## Scope

Create a role from the permission catalogue, create/edit/deactivate a user, apply a role, verify navigation and direct-route
denial, and confirm that an administrator claim migration never widens a custom role.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); a separate UAT profile.
- The built-in administrator account, the seeded cashier role, and the permission list from `src/Pos.Core/Authentication.cs`.
- A custom role built on the two seeded roles (the role editor rejects unknown base roles).

## Test data

| Item | Value |
|---|---|
| Role | `Thu ngân ca bán` (the seeded name `Thu ngân` already exists) |
| Permissions | `Sales.Access`, `Sales.Checkout`, `Shifts.Close` |
| User | `uat31` with that role |
| Negative user | `uat31-min` with `Sales.Access` only |

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US31-01 | Happy path | Create the role with three permissions, create `uat31`, sign in, open the sales screen and close a shift. | Only the granted routes appear, the cashier flow works, and the audit records who created the role and the user. | RETEST REQUIRED | — |
| US31-02 | Invalid/boundary | Try an empty name, a duplicate role name (including `Thu ngân`), a user with no role, an empty password, and signing in as a deactivated user. | Field-local errors; a deactivated user gets the inactive-account message, never a wrong-password message. | RETEST REQUIRED | — |
| US31-03 | Disabled/unavailable | Remove the last permission from a role and sign in again as that user. | Navigation shrinks after re-login, direct routes deny, and no error screen appears. | RETEST REQUIRED | — |
| US31-04 | Permission denial | Sign in as `uat31-min` and open `/users`, `/settings` and `/reports` directly. | Every route redirects to access denied and renders no data. | RETEST REQUIRED | — |
| US31-05 | Restart/offline | After creating the role and user, restart with no network and sign in as each account. | Roles, users and claims are restored with identical behaviour. | RETEST REQUIRED | — |
| US31-06 | Failure/retry/recovery | Save a role twice, change a role while the user is signed in, then re-login after a claim migration. | One role per attempt; a signed-in user picks up changes only after re-login; a migration adds known claims without broadening a custom role. | RETEST REQUIRED | — |
| US31-07 | Role matrix smoke | For the cashier, supervisor, kitchen, finance and ops bundles, check the visible navigation and the absence of forbidden back-office entries. | Navigation matches each bundle; no forbidden entry appears. | PASS (AUTOMATED) | `UnoRoleMatrixTests` covers six permission bundles; a manual pass on the real profile is still recommended. |

## Related impact

- Every store and service checks claims, so a wrong role shows up as a denied action somewhere in the app.
- A LAN Client uses the same catalogue: a missing permission is also denied on the Server.
- Never give an administrator role to a shared account and never read a password aloud.

## Cleanup

Deactivate the synthetic users, delete or archive the custom role, and confirm the seeded roles are unchanged.

## Automated test mapping

- Real app: `UnoRoleMatrixTests` (navigation per bundle) plus permission-denial cases in `UnoSalesCheckoutTests`, run with
  `POS_RUN_UNO_E2E=1`; a skipped test is **NOT RUN**.
- Core: permission catalogue, claim migration and authorization wrappers in `tests/Pos.Core.Tests`.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No independent clean-machine run. Only the six automated bundles have navigation coverage; every other real role still needs a manual
pass.
