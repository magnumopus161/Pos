---
title: 'Story 1.3: Failed Login Throttling'
status: 'done'
baseline_commit: 'a4dea88'
story_key: '1-3-failed-login-throttling'
---

# Story 1.3: Failed Login Throttling

## Context

Source story: `_bmad-output/planning-artifacts/epics.md` Story 1.3.

## Scope

Throttle repeated failed local login attempts so rapid password guessing is blocked without revealing whether a username exists and without storing plaintext passwords.

## Tasks

- [x] Add a local throttle contract and in-memory implementation for repeated failed login attempts.
- [x] Check throttle state before credential lookup so locked usernames receive only the generic Vietnamese login failure.
- [x] Record failed attempts for unknown, inactive, and bad-password accounts without storing passwords.
- [x] Reset failed-attempt state after successful authentication.
- [x] Add focused regression tests for lockout, generic errors, lookup suppression while locked, reset after success, and lockout expiry.

## Verification

- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --filter "FullyQualifiedName~FailedLoginThrottleTests|FullyQualifiedName~AuthenticationTests"` -- passed: 16/16 selected tests.
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj` -- passed: 69/69 core tests.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore` -- passed: 17/17 app tests.

## Suggested Review Order

**Throttle model**

- Review the throttle state shape exposed to authentication.
  [`Authentication.cs:61`](../../src/Pos.Core/Authentication.cs#L61)

- Review the throttle contract: state read, failure record, and reset.
  [`Authentication.cs:63`](../../src/Pos.Core/Authentication.cs#L63)

- Review the default local in-memory lockout implementation and lock expiry.
  [`Authentication.cs:70`](../../src/Pos.Core/Authentication.cs#L70)

**Login integration**

- Login validates input, then normalizes the username for throttling.
  [`Authentication.cs:180`](../../src/Pos.Core/Authentication.cs#L180)

- Locked usernames return only the generic Vietnamese login error before lookup.
  [`Authentication.cs:186`](../../src/Pos.Core/Authentication.cs#L186)

- Failed unknown/inactive/bad-password attempts increment throttle state.
  [`Authentication.cs:192`](../../src/Pos.Core/Authentication.cs#L192)

- Successful authentication resets failed-attempt state before session activation.
  [`Authentication.cs:196`](../../src/Pos.Core/Authentication.cs#L196)

**Regression coverage**

- Repeated failures lock the normalized username, preserve generic errors, and suppress extra lookup while locked.
  [`FailedLoginThrottleTests.cs:8`](../../tests/Pos.Core.Tests/FailedLoginThrottleTests.cs#L8)

- Successful login clears previous failed-attempt state.
  [`FailedLoginThrottleTests.cs:26`](../../tests/Pos.Core.Tests/FailedLoginThrottleTests.cs#L26)

- Lockout expires using the injected clock without password persistence.
  [`FailedLoginThrottleTests.cs:44`](../../tests/Pos.Core.Tests/FailedLoginThrottleTests.cs#L44)
