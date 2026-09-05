---
title: 'Story 1.2: Local Login with Secure Credential Verification'
status: 'done'
baseline_commit: 'fe5df69'
story_key: '1-2-local-login-with-secure-credential-verification'
---

# Story 1.2: Local Login with Secure Credential Verification

## Context

Source story: `_bmad-output/planning-artifacts/epics.md` Story 1.2.

## Scope

Implement offline local username/password login with pre-submit validation, generic invalid-credential errors, current password-hash verification, and transparent outdated-hash upgrade after successful login.

## Tasks

- [x] Extend `IPasswordHasher` with a rehash-needed signal while preserving constant-time verification for valid hash payloads.
- [x] Update `AuthSession.LoginAsync` to validate empty/malformed input before lookup and to save upgraded hashes after successful verification.
- [x] Update SQLite/user fakes for the changed hasher contract.
- [x] Harden login UI error accessibility while keeping password fields masked and cleared after failures/completion.
- [x] Add core tests for login validation, generic invalid failures, active login, and outdated hash upgrade.
- [x] Add app tests for accessible Vietnamese login validation/error display and password clearing.

## Verification

- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --filter FullyQualifiedName~AuthenticationTests` -- passed: 13/13 authentication tests.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj` -- blocked by pre-existing unrelated `MenuManagement.razor` compile errors in dirty working tree (`_categories`, `CategoryDialogId`, `NewCategory`, category handlers missing).
- Earlier isolated app run after this story's login changes passed once unrelated MAUI Preferences failure was handled; final full app-test verification cannot complete until the unrelated dirty menu-management edits compile.

## Suggested Review Order

**Login contract**

- Login now validates locally before any user lookup.
  [`Authentication.cs:120`](../../src/Pos.Core/Authentication.cs#L120)

- Rehash-needed signal extends the password hasher contract.
  [`Authentication.cs:58`](../../src/Pos.Core/Authentication.cs#L58)

- Successful login upgrades outdated hash payloads without retaining plaintext.
  [`Authentication.cs:130`](../../src/Pos.Core/Authentication.cs#L130)

- Validation separates malformed input from generic credential failure.
  [`Authentication.cs:201`](../../src/Pos.Core/Authentication.cs#L201)

**Hash verification**

- PBKDF2 verification still uses fixed-time comparison.
  [`SqliteAuthenticationStore.cs:156`](../../src/Pos.Data/SqliteAuthenticationStore.cs#L156)

- Current algorithm and iteration count define rehash eligibility.
  [`SqliteAuthenticationStore.cs:174`](../../src/Pos.Data/SqliteAuthenticationStore.cs#L174)

**Login UI behavior**

- Login errors are exposed through assertive alert semantics.
  [`Login.razor:134`](../../src/Pos.App/Components/Pages/Login.razor#L134)

- Password input is cleared after every login attempt.
  [`Login.razor:214`](../../src/Pos.App/Components/Pages/Login.razor#L214)

- Preference access is isolated so login works in unpackaged/test hosts.
  [`Login.razor:197`](../../src/Pos.App/Components/Pages/Login.razor#L197)

**Regression coverage**

- Hash tests cover lower-iteration payload verification and upgrade detection.
  [`AuthenticationTests.cs:21`](../../tests/Pos.Core.Tests/AuthenticationTests.cs#L21)

- Login tests prove malformed input does not query the store.
  [`AuthenticationTests.cs:91`](../../tests/Pos.Core.Tests/AuthenticationTests.cs#L91)

- Login tests prove generic failure for unknown, bad-password, and inactive accounts.
  [`AuthenticationTests.cs:103`](../../tests/Pos.Core.Tests/AuthenticationTests.cs#L103)

- Login tests prove outdated hash payloads are saved with current hashes.
  [`AuthenticationTests.cs:118`](../../tests/Pos.Core.Tests/AuthenticationTests.cs#L118)

- App tests cover accessible Vietnamese login validation and password clearing.
  [`LocalLoginTests.cs:11`](../../tests/Pos.App.Tests/LocalLoginTests.cs#L11)
