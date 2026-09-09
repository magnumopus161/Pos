---
spec: _bmad-output/specs/spec-configurable-auto-shift-selection/SPEC.md
status: done
updated: 2026-09-07
---

# Configurable automatic shift selection implementation

## Delivered

- Added `WorkShiftTemplate`, `WorkShiftSelection`, `WorkShiftBusinessDatePolicy`, and `WorkShiftScheduler` domain primitives.
- Enforced non-empty immutable IDs, normalized unique codes, trimmed Vietnamese names/notes, created/updated metadata, minute-precision non-zero durations, active-shift overlap prevention, inactive exclusion, `[Start, End)` boundaries, overnight matching, and configurable shift-start/calendar business-date policies.
- Seeded stable default `Ca sáng`, `Ca chiều`, and `Ca tối` templates equivalent to the former fixed choices.
- Persisted templates offline in SQLite as one validated configuration update. `AuthorizedSettingsStore` allows authenticated sales users to read opening-shift configuration and requires `Settings.Manage` for mutation.
- Replaced the fixed-row Settings editor with a compact Shadcn editor dialog supporting arbitrary create/edit/activate/deactivate/delete/reorder operations, business-date policy and notes. Failed validation does not partially persist a list mutation.
- Updated opening-shift UI to load active templates, select by immutable template ID, auto-select from an injectable local clock, show Automatic/Manual state, provide explicit refresh, preserve strict opening-cash validation, warn without selecting outside configured hours, and explain previous-day assignment for overnight shifts.
- Added immutable work-session and close-report snapshots for template ID, code, name and start/end times. Navigation, close-shift, history and daily employee reporting display snapshot names instead of recalculating from current configuration. History/report retrieval includes after-midnight orders under the snapshotted business date.
- Added an additive SQLite migration path for snapshot columns. Legacy enum-only rows remain readable and receive the former Vietnamese labels without mutating historical rows.
- Opening an existing work session remains stable across navigation, clock boundaries and app restart; auto-selection runs only when opening a new session or explicitly refreshing the proposal.

## Validation

- Core suite: **227 passed / 0 failed / 0 skipped**. Coverage includes boundaries, overnight policies, normalization, overlap rejection, immutable snapshots, rename safety and legacy SQLite migration.
- App suite: **75 passed / 0 failed / 0 skipped** after the final accessibility correction. Focused shift/design/accessibility subset: **41 passed**.
- App build: **0 warnings / 0 errors**.
- Focused real WebView Settings, opening/closing boundary, startup, history and report groups: **62 passed / 0 failed / 0 skipped** (`configurable-auto-shift-focused.trx`).
- Dedicated arbitrary-shift editor validation/restart regression: **2 passed / 0 failed / 0 skipped** (`configurable-shifts-editor-final.trx`), also included in the broader Settings evidence.
- Final post-adjustment history/report regression: **17 passed / 0 failed / 0 skipped** (`configurable-auto-shift-reports-final.trx`).
- Direct opening-screen auto-selection and refresh regression: **1 passed / 0 failed / 0 skipped** (`configurable-auto-shift-selection-final3.trx`); an immediately preceding locator-only attempt reached all selection assertions but timed out looking up the refresh button by the wrong accessible name.
- Final arbitrary-shift metadata persistence/restart check: **1 passed / 0 failed / 0 skipped** (`configurable-shifts-metadata-final.trx`).

## Operational rules

- The POS machine's local clock and timezone are authoritative; this feature does not provide cloud schedule synchronization.
- Active ranges are start-inclusive and end-exclusive. A time outside every active range is never assigned to the nearest or first shift.
- Changing a template never changes an already-open or historical work-session/close-report snapshot.
- Manual selection remains enabled under the current store policy. A future stricter override policy can require a dedicated claim without changing persisted snapshots.
