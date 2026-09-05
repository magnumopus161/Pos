---
title: 'Story 2.1: Required Shift Opening Gate'
status: 'done'
baseline_commit: '4e0d9fe'
story_key: '2-1-required-shift-opening-gate'
---

# Story 2.1: Required Shift Opening Gate

## Context

Source story: `_bmad-output/planning-artifacts/epics.md` Story 2.1.

## Scope

Force authenticated users without an opened work session through `/open-shift`, render exactly one required shift selection among Sáng/Chiều/Tối, and block submission with accessible Vietnamese validation until a shift is selected.

## Tasks

- [x] Verify protected routes redirect authenticated users without work sessions to `/open-shift`.
- [x] Verify `/open-shift` is allowed through the route gate and does not self-redirect.
- [x] Make shift selection explicit instead of defaulting to a preselected shift.
- [x] Expose the shift choices as an accessible single-selection group using Shadcn buttons.
- [x] Show accessible Vietnamese validation when submitting without a shift.
- [x] Ensure no work-session record is created when shift selection is missing.

## Verification

- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore --filter FullyQualifiedName~ShiftOpeningGateTests` -- passed: 3/3 selected app tests.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore` -- passed: 24/24 app tests.

## Suggested Review Order

**Route gate**

- Authenticated users without a work session are routed through the shift-opening gate.
  [`AppRouteView.razor:66`](../../src/Pos.App/Components/AppRouteView.razor#L66)

- `/open-shift` is allowed by the gate and does not redirect back to itself.
  [`AppRouteView.razor:68`](../../src/Pos.App/Components/AppRouteView.razor#L68)

**Shift selection UI**

- Shift choices are rendered as one required radiogroup.
  [`OpenShift.razor:100`](../../src/Pos.App/Components/Pages/OpenShift.razor#L100)

- Each Shadcn button exposes radio state while retaining visual pressed styling.
  [`OpenShift.razor:106`](../../src/Pos.App/Components/Pages/OpenShift.razor#L106)

- Shift starts with no default selected value.
  [`OpenShift.razor:224`](../../src/Pos.App/Components/Pages/OpenShift.razor#L224)

- Missing shift produces assertive Vietnamese validation.
  [`OpenShift.razor:172`](../../src/Pos.App/Components/Pages/OpenShift.razor#L172)

- Work-session creation is skipped unless `_shift` has a value.
  [`OpenShift.razor:295`](../../src/Pos.App/Components/Pages/OpenShift.razor#L295)

**Regression coverage**

- Protected route navigation redirects signed-in users without work sessions to `/open-shift`.
  [`ShiftOpeningGateTests.cs:13`](../../tests/Pos.App.Tests/ShiftOpeningGateTests.cs#L13)

- `/open-shift` remains stable and allowed before shift selection.
  [`ShiftOpeningGateTests.cs:31`](../../tests/Pos.App.Tests/ShiftOpeningGateTests.cs#L31)

- UI renders exactly three shift choices and blocks submit without creating a work session.
  [`ShiftOpeningGateTests.cs:49`](../../tests/Pos.App.Tests/ShiftOpeningGateTests.cs#L49)
