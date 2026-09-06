---
spec: _bmad-output/specs/spec-configurable-auto-shift-selection/SPEC.md
status: in-progress
updated: 2026-09-06
---

# Configurable automatic shift selection implementation

## Delivered

- Added `WorkShiftTemplate`, `WorkShiftSelection`, and `WorkShiftScheduler` domain primitives.
- Added validation for required shift names/codes, duplicate codes, invalid durations, active-shift overlap, inactive shift exclusion, and overnight shifts.
- Added default configured shifts equivalent to the previous fixed shift options.
- Extended settings persistence with offline SQLite-backed shift-template storage using the existing local settings table.
- Added authorization wrapper support: authenticated sales users can read shift templates for opening a shift; only `Settings.Manage` can save shift configuration.
- Updated opening-shift UI to load configured active shifts, auto-select the shift matching current local time, show Vietnamese auto-selection/no-match messaging, and pass the calculated business date into `AuthSession.OpenShiftAsync`.
- Updated settings UI with compact shift-configuration controls for name, start/end time, and active state, plus validation/save/reset actions.
- Added focused core tests for configured auto-selection, overlap rejection, inactive no-match behavior, and overnight previous-business-date behavior.

## Validation

- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore`: 143 passed.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore`: 44 passed.
- `dotnet build src/Pos.App/Pos.App.csproj --no-restore`: passed after stopping the previously running `Pos.App` process that was locking build outputs.
- `dotnet test --no-restore`: 187 passed, 3 E2E skipped.

## Remaining

- Persist richer immutable shift-template snapshot fields directly on `work_sessions` beyond the existing `WorkShift` enum and business date.
- Support adding/removing arbitrary shift rows from the UI instead of editing the seeded/default three rows only.
- Add UI/component tests for the auto-selection status line and settings validation states.
