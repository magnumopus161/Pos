---
title: 'Story 1.5: Deactivated Account Login Rejection'
status: 'done'
baseline_commit: '88c41eb'
story_key: '1-5-deactivated-account-login-rejection'
---

# Story 1.5: Deactivated Account Login Rejection

## Context

Source story: `_bmad-output/planning-artifacts/epics.md` Story 1.5.

## Scope

Ensure inactive local accounts cannot sign in, receive the same generic Vietnamese error as invalid credentials, preserve normalized case-insensitive username lookup, and do not reveal account/deactivation state during repeated failures.

## Tasks

- [x] Verify inactive users are rejected even when the password is valid.
- [x] Verify inactive-user rejection uses the same generic Vietnamese failure message as unknown/bad-password login.
- [x] Verify username lookup is trimmed, Unicode-normalized, and case-insensitive.
- [x] Verify repeated deactivated-account login attempts enter the same throttle path as other failed attempts.
- [x] Add app-level coverage that deactivated-account login shows no deactivation-specific UI copy and clears the password field.

## Verification

- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore --filter "FullyQualifiedName~DeactivatedLoginTests|FullyQualifiedName~AuthenticationTests|FullyQualifiedName~FailedLoginThrottleTests"` -- passed: 19/19 selected core tests.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore --filter "FullyQualifiedName~LocalLoginTests"` -- passed: 3/3 selected app tests.
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore` -- passed: 72/72 core tests.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore` -- passed: 21/21 app tests after retry; first full combined run hit a transient Windows App SDK `input.json` file-lock during app build, then passed on immediate rerun.

## Suggested Review Order

**Core login behavior**

- Login normalizes the username before lookup/throttle checks.
  [`Authentication.cs:173`](../../src/Pos.Core/Authentication.cs#L173)

- Inactive accounts are rejected through the same branch as unknown users and bad passwords.
  [`Authentication.cs:190`](../../src/Pos.Core/Authentication.cs#L190)

- Inactive account failures record throttle state without exposing account status.
  [`Authentication.cs:192`](../../src/Pos.Core/Authentication.cs#L192)

**Regression coverage**

- Valid password for an inactive account still gets the generic failure and records a failed attempt.
  [`DeactivatedLoginTests.cs:8`](../../tests/Pos.Core.Tests/DeactivatedLoginTests.cs#L8)

- Fullwidth/trimmed/mixed-case username input normalizes to the stored username key.
  [`DeactivatedLoginTests.cs:23`](../../tests/Pos.Core.Tests/DeactivatedLoginTests.cs#L23)

- Repeated deactivated-account attempts lock out like other failed attempts without extra lookup disclosure.
  [`DeactivatedLoginTests.cs:36`](../../tests/Pos.Core.Tests/DeactivatedLoginTests.cs#L36)

- Login UI uses only the generic error for deactivated accounts and clears the password field.
  [`LocalLoginTests.cs:43`](../../tests/Pos.App.Tests/LocalLoginTests.cs#L43)
