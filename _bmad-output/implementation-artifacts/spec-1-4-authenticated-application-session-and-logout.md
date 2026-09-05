---
title: 'Story 1.4: Authenticated Application Session and Logout'
status: 'done'
baseline_commit: 'b61e901'
story_key: '1-4-authenticated-application-session-and-logout'
---

# Story 1.4: Authenticated Application Session and Logout

## Context

Source story: `_bmad-output/planning-artifacts/epics.md` Story 1.4.

## Scope

Ensure authenticated identity and permissions remain process-local during Blazor navigation, logout clears the current POS session including cart and work session, and reopened app sessions do not persist login.

## Tasks

- [x] Verify identity/permission snapshot remains in the scoped/singleton `AuthSession` during current-session navigation.
- [x] Allow `/logout` to execute for authenticated users even before shift opening.
- [x] Prevent logged-out `/logout` visits from being remembered as a protected return URL.
- [x] Ensure logout clears cart, authenticated identity, work-session context, and permission snapshot before returning to `/login`.
- [x] Ensure pre-shift logout also clears any in-memory cart state.
- [x] Add regression tests for logout route behavior, pre-shift logout, current-session identity availability, and no persistent login after constructing a new app session.

## Verification

- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore --filter FullyQualifiedName~SessionLogoutTests` -- passed: 3/3 selected app tests.
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore` -- passed: 69/69 core tests.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore` -- passed: 20/20 app tests.

## Suggested Review Order

**Route/session flow**

- `/logout` is identified as its own route type.
  [`AppRouteView.razor:28`](../../src/Pos.App/Components/AppRouteView.razor#L28)

- Logged-out `/logout` navigates to `/login` without storing `/logout` as a return URL.
  [`AppRouteView.razor:48`](../../src/Pos.App/Components/AppRouteView.razor#L48)

- Authenticated `/logout` is allowed before the open-shift gate, so users can sign out from pre-shift state.
  [`AppRouteView.razor:60`](../../src/Pos.App/Components/AppRouteView.razor#L60)

**Logout clearing**

- Logout page clears cart before clearing authentication/session context.
  [`Logout.razor:12`](../../src/Pos.App/Components/Pages/Logout.razor#L12)

- Logout clears `AuthSession` identity, work session, requested path, and permission snapshot.
  [`Logout.razor:13`](../../src/Pos.App/Components/Pages/Logout.razor#L13)

- Logout returns the terminal to `/login`.
  [`Logout.razor:14`](../../src/Pos.App/Components/Pages/Logout.razor#L14)

- The pre-shift screen also clears cart when using its logout action.
  [`OpenShift.razor:315`](../../src/Pos.App/Components/Pages/OpenShift.razor#L315)

**Regression coverage**

- Full authenticated logout clears cart, user identity, work session, and navigates to `/login`.
  [`SessionLogoutTests.cs:13`](../../tests/Pos.App.Tests/SessionLogoutTests.cs#L13)

- Pre-shift logout remains possible and clears cart/session state.
  [`SessionLogoutTests.cs:38`](../../tests/Pos.App.Tests/SessionLogoutTests.cs#L38)

- Current-session identity and permissions survive navigation helpers, while a new session starts unauthenticated.
  [`SessionLogoutTests.cs:60`](../../tests/Pos.App.Tests/SessionLogoutTests.cs#L60)
