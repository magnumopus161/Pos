# US-00 — Start-up, setup, sign-in, session and open shift

**Capability:** US-00 start-up, authentication, session and shift opening · **Routes:** `/setup`, `/login`, `/logout`,
`/open-shift` · **Applies to:** current development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-13

> Manual UAT guide. It does not cover cloud identity, payroll or a detailed shift close; those have their own guides.

## How to use this checklist

1. Use a UAT database, never real customer data.
2. Prepare the accounts in [`../TEST-ACCOUNTS.md`](../TEST-ACCOUNTS.md); the local default password is `1`.
3. To see the open-shift screen an account must have **no open shift**. If an old shift is still open the app restores it and
   goes straight to the workspace, which is case US00-06, not US00-04.
4. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.

| App version/commit | Database/profile | Tester | Date/time |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Scope

App start, first setup (`/setup`), sign-in and sign-out, route gating, session persistence and opening a work shift
(`/open-shift`).

## Prerequisites

1. A UAT database with the accounts from [`../TEST-ACCOUNTS.md`](../TEST-ACCOUNTS.md); the local default password is `1`.
2. To see the open-shift screen, the account must have **no open shift**; an already open shift is restored instead (US00-06).
3. The `locked` account is inactive and the `minimal` account holds only `Sales.Access`.
4. Record app version, schema, commit and start time; never capture secrets or real contact details.

## Test data

| Purpose | Value |
|---|---|
| Valid credentials | `admin` / `1` |
| Wrong password | `admin` / `sai` |
| Inactive account | `locked` / `1` |
| Minimal account | `minimal` / `1` (only `Sales.Access`) |
| Valid opening cash | `0`, `1000000` |
| Invalid opening cash | empty, `-1`, `1000.5`, `1e6`, `abc1000`, `1000000000000` |

## Cases — happy path and authentication

| ID | Case | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US00-01 | App start | Close and reopen the app. | With users present it shows `/login`; a clean database shows `/setup`; the first administrator is guided to `/store-setup` after sign-in and shift opening. | PASS (Android clean install) | 2026-12-13: fresh `com.orkoi.pos` install opened the first-administrator setup screen on vivo V2134 / Android 12, versionCode `202612132`. Existing-user login route not checked. |
| US00-01A | Android native activity and Uno host startup | Install the current Local APK on a UAT Android device and open ORKOI POS. Confirm the setup/login screen appears, `MainActivity` remains resumed, and inspect new logcat entries. | A real app screen appears; no splash hang, `Theme.AppCompat` exception, or `FATAL EXCEPTION`. Continue US00-01 to verify the expected route. | PASS | 2026-12-13, vivo V2134 / Android 12 / device `10HBCA0DT4001KH`, versionCode `202612140`; installed over the prior test build and opened the existing-profile login screen after ~18.5 sec cold startup. No fatal/AppCompat error in process log. Public Release: [`v1.0.0-20261214`](https://github.com/magnumopus161/Pos/releases/tag/v1.0.0-20261214); APK SHA-256 matches `latest.json`. Device font scale is 1.54, making setup typography unusually large and truncating its title; separate visual/accessibility review remains open. |
| US00-02 | Valid sign-in | Enter `admin` / `1`, press **Đăng nhập**. | Signs in successfully; there is no "remember my username" option. | RETEST REQUIRED | Retest date 2026-09-29. |
| US00-03 | Sign-out | Press **Đăng xuất** in the sidebar, then try Back and a protected URL. | Back on `/login`; no protected route is reachable again. | RETEST REQUIRED | Retest date 2026-09-29. |
| US00-04 | Open-shift screen appears | Ensure the account has no open shift, then sign in. | Routed to `/open-shift` with the shift buttons and the opening-cash field. | RETEST REQUIRED | — |
| US00-05 | Open a shift | Pick a shift, enter `1000000`, press **Bắt đầu ca**. | Continues to the requested page or the sales screen; exactly one shift is opened. | RETEST REQUIRED | — |
| US00-06 | Restore the shift | Sign out and sign back in while that shift is still open. | No shift question; the open shift is restored and the workspace opens. | RETEST REQUIRED | — |
| US00-07 | Wrong password | Sign out, enter `admin` / `sai`. | Message **Tên đăng nhập hoặc mật khẩu không đúng**; the password field is cleared. | RETEST REQUIRED | Retest date 2026-09-29. |
| US00-07A | Missing username | Leave the username empty, type a password, submit. | Username field is marked invalid with **Vui lòng nhập tên đăng nhập.** directly below it; no sign-in attempt. | RETEST REQUIRED | Field-local validation. |
| US00-07B | Missing password | Type a username, leave the password empty, submit. | Password field is marked invalid with **Vui lòng nhập mật khẩu.** directly below it; no sign-in attempt. | RETEST REQUIRED | Field-local validation. |
| US00-08 | Inactive account | Enter `locked` / `1`. | Message **Tài khoản đã bị vô hiệu hóa. Vui lòng liên hệ quản trị viên.**; never reported as a wrong password. | RETEST REQUIRED | — |

## Cases — invalid/boundary: opening cash

Sign in, have no open shift, and sit on `/open-shift`; for each row pick a shift and enter the value.

| ID | Value | Must see | Status | Evidence / issue |
|---|---|---|---|---|
| US00-09 | `0` | Shift opens with `0` VND and the value survives a restart. | RETEST REQUIRED | A PASS on 2026-09-11 is historical. |
| US00-10 | `1000000` | Stored as `1.000.000` VND; typing/pasting, blur and the formatted display agree. | RETEST REQUIRED | Historical PASS. |
| US00-11 | empty | Field marked invalid with a required error directly below it; no shift created. | RETEST REQUIRED | Also check `aria-invalid`. |
| US00-12 | `-1` | The minus sign cannot be entered or pasted; the field accepts digits only. | RETEST REQUIRED | — |
| US00-13 | `1000.5` | The decimal separator is blocked; valid digits are shown with thousand separators. | RETEST REQUIRED | — |
| US00-14 | `1e6` | The letter `e` is blocked; only valid digits are kept. | RETEST REQUIRED | — |
| US00-15 | `abc1000` | Letters are blocked; the number shows as `1.000`. | RETEST REQUIRED | — |
| US00-16 | `1000000000000` | Displays `1.000.000.000.000`, reports the maximum-value error and creates no shift. | RETEST REQUIRED | — |

## Cases — required states

| ID | Group | How to test | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US00-17 | Disabled/unavailable | Disable every shift template, or test outside the configured hours. | A clear warning is shown and an administrator gets a route to `/settings` to enable a template. | RETEST REQUIRED | — |
| US00-18 | Permission denial | Sign in as `minimal` and open `/users` directly. | Redirected to `/access-denied`; no user administration is rendered for an account without `Users.Manage`/`Roles.Manage`. | RETEST REQUIRED | — |
| US00-19 | Restart/offline | Open a shift, restart the app and disconnect the network. | Local data is restored; sign-in and shift opening never depend on a cloud service. | RETEST REQUIRED | Retest date 2026-09-29. |
| US00-20 | Failure/retry/recovery | Double-click **Bắt đầu ca** and restart around the save. | Exactly one shift is created; a retry never duplicates it; the actor stays correct. | RETEST REQUIRED | — |

## Related impact

After a pass, check that the session and work-session rows name the right account, that route permissions behave, and that no
order or cash movement was created beyond the opening cash. A protected route that renders after sign-out is a `FAIL`, not a
layout issue.

## Cleanup

Close any shift the run created with transactions through the UI. With a backup schedule enabled, confirm a fresh package
exists; if that backup fails, do not close the shift again — check the shift report and fix the backup folder first.

To return an installed app to first run on a UAT machine, run `./scripts/reset-pos-local-profile.ps1`: it stops the POS
process, moves `%LOCALAPPDATA%\OrkoiPos\POS` into `ResetArchives\POS-<timestamp>` and creates a clean profile while
keeping any imported licence file.

## Automated test mapping

- US00-01…03, 07, 08: `FirstRunSetupTests`, `LocalLoginTests`, `SessionLogoutTests`, `AuthenticationTests`,
  `DeactivatedLoginTests` in `tests/Pos.Core.Tests` / `tests/Pos.Uno.Tests`.
- US00-04…06: `ShiftOpeningGateTests`, `AuthenticationTests`.
- US00-09…16: `ShiftOpeningGateTests.Open_shift_*` (20/20 for the class after the `oninput` fix).
- Real app: the start-up/auth/shift group in `tests/Pos.E2E.Tests/Uno/*` with `POS_RUN_UNO_E2E=1`; a skipped test is
  **NOT RUN**, and automation never turns a manual case into `PASS`.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No independent clean-machine dry-run. Cloud identity, payroll and the detailed close-shift reconciliation live in US-20/US-17.
