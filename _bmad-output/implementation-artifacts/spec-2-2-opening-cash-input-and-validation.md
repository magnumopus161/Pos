---
title: 'Story 2.2: Opening Cash Input and Validation'
type: 'feature'
created: '2026-09-05'
status: 'done'
review_loop_iteration: 0
baseline_commit: '00ba2f12693485fd951aee3416eef793524a148e'
context:
  - '{project-root}/AGENTS.md'
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** Story 2.2 is still missing a dedicated implementation artifact and complete validation evidence. The current `/open-shift` page accepts opening cash through a numeric input and then normalizes malformed values to `0`, which can silently turn invalid input into a valid shift-opening amount.

**Approach:** Make opening-cash entry explicit, integer-only, and fail-closed at the UI and core boundary. Preserve the compact Shadcn shift-opening screen while adding focused validation and regression coverage for zero, positive integer, negative, malformed, decimal, and out-of-range VND amounts.

## Boundaries & Constraints

**Always:** Opening cash is a nonnegative integer VND value stored as `long`; `AuthSession.MaxOpeningCash` remains the documented upper bound; validation copy is Vietnamese and exposed through the existing alert pattern; no work session is saved when opening-cash validation fails; Shadcn components remain preferred over native controls when an equivalent exists; route/auth behavior from Story 2.1 must remain unchanged.

**Ask First:** If the maximum opening-cash amount or money storage type needs to change; if the UI should support formatted text with separators while typing; if validation requires a new shared form/validation framework rather than a targeted component fix.

**Never:** Do not allow decimal, negative, exponent/scientific notation, whitespace-only, currency-symbol-only, or mixed alphanumeric strings to be coerced into a valid amount; do not create duplicate work sessions during failed submit/retry; do not change login, permission, role, close-shift, or reporting behavior beyond what this story requires.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|--------------|---------------------------|----------------|
| Zero cash | Shift selected, opening cash `0` | Opens one work session with `OpeningCash == 0` | N/A |
| Positive integer | Shift selected, opening cash `1000000` | Opens one work session with the exact integer value | N/A |
| Missing cash | Shift selected, opening cash empty/whitespace | No work session is created | Vietnamese validation says opening cash is required/integer VND |
| Negative cash | Shift selected, opening cash `-1` | No work session is created | Vietnamese validation says cash must be nonnegative |
| Decimal cash | Shift selected, opening cash `1000.5` | No work session is created | Vietnamese validation says cash must be an integer VND amount |
| Scientific notation | Shift selected, opening cash `1e6` | No work session is created | Vietnamese validation says cash must be an integer VND amount |
| Mixed text | Shift selected, opening cash `abc1000` or `1,000đ` | No work session is created | Vietnamese validation says cash must be digits only unless formatting support is explicitly approved |
| Out of range | Shift selected, opening cash above `AuthSession.MaxOpeningCash` | No work session is created | Vietnamese validation includes the formatted maximum amount |

</frozen-after-approval>

## Code Map

- `src/Pos.App/Components/Pages/OpenShift.razor` -- `/open-shift` UI and submit flow. Current `_openingCash` defaults to `"1500000"`, uses `Type="number"`, `OpeningCashChanged` coerces invalid values to `"0"`, and `Open()` parses digits via `ParseCurrency`, so malformed strings can become valid values.
- `src/Pos.Core/Authentication.cs` -- `AuthSession.MaxOpeningCash` and `OpenShiftAsync(WorkShift, long)`. Core already rejects negative and over-maximum long values and persists `WorkSession.OpeningCash` on success.
- `tests/Pos.Core.Tests/AuthenticationTests.cs` -- existing core coverage for negative, over-maximum, and successful opening cash. Extend if core boundary semantics change.
- `tests/Pos.App.Tests/ShiftOpeningGateTests.cs` -- existing bUnit tests for `/open-shift` route gate and missing shift validation. Add UI submission tests for malformed/decimal/out-of-range cash and successful zero/positive integer values.
- `tests/Pos.E2E.Tests/PosDesktopFlows.cs` -- desktop flow types `1000000` into `#opening-cash`; keep the element id and successful flow compatible.

## Tasks & Acceptance

**Execution:**
- [x] `src/Pos.App/Components/Pages/OpenShift.razor` -- replace silent cash coercion with strict raw-string validation before calling `Auth.OpenShiftAsync` -- prevents malformed input from becoming `0` or digit-stripped values.
- [x] `src/Pos.App/Components/Pages/OpenShift.razor` -- adjust the cash input to support strict integer text entry while retaining id `opening-cash`, presets, reset, max guidance, compact styling, and keyboard form submission -- keeps UX stable and testable.
- [x] `tests/Pos.App.Tests/ShiftOpeningGateTests.cs` -- add bUnit coverage for the I/O matrix edge cases and assert failed submissions save no work session -- proves the UI boundary is fail-closed.
- [x] `tests/Pos.Core.Tests/AuthenticationTests.cs` -- add or preserve focused core assertions for max-bound and exact persisted integer values -- proves service-level safety remains independent of Razor markup.
- [x] `_bmad-output/feature-matrix.md` -- update the role-based login row evidence/notes to include Story 2.2 once implementation and validation pass -- keeps the matrix accurate.

**Acceptance Criteria:**
- Given the shift-opening form is displayed, when the user submits zero or a positive integer VND amount with a selected shift, then exactly one work session is created with that exact opening cash value.
- Given the user submits missing, negative, decimal, scientific-notation, mixed-text, or out-of-range cash, when validation runs, then Vietnamese accessible validation is shown and no work session is created.
- Given the existing E2E login/open-shift path types into `#opening-cash`, when the story is implemented, then the selector and successful integer flow still work.
- Given Story 2.1 route gating is already implemented, when this story changes the form, then authenticated users without an opened shift still remain on `/open-shift` until a valid submission succeeds.

## Spec Change Log

## Design Notes

Do strict validation on the raw string before converting to `long`. `long.TryParse` alone is acceptable only after rejecting signs, separators, decimals, exponents, and non-digit characters; this avoids browser-specific `<input type="number">` behavior and prevents `ParseCurrency("abc1000") == 1000` style coercion.

## Verification

**Commands:**
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj` -- expected: shift-opening bUnit tests pass, including malformed cash rejection.
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj` -- expected: authentication/open-shift core tests pass.
- `dotnet test` -- expected: all test projects pass; E2E skips remain intentional if environment lacks desktop automation.
- `dotnet build` -- expected: 0 warnings, 0 errors.

**Result:** Passed on 2026-09-06 with `dotnet test` and `dotnet build`.

## Suggested Review Order

1. `src/Pos.App/Components/Pages/OpenShift.razor` -- strict raw-string validation and cash input behavior.
2. `tests/Pos.App.Tests/ShiftOpeningGateTests.cs` -- bUnit coverage for accepted and rejected opening-cash inputs.
3. `tests/Pos.Core.Tests/AuthenticationTests.cs` -- service-level opening-cash boundary coverage.
4. `tests/Pos.Core.Tests/CloseShiftTests.cs` -- date-stable close-shift regression helper.
5. `_bmad-output/feature-matrix.md` and `_bmad-output/implementation-artifacts/review-summary-opening-cash-input-and-validation.md` -- story evidence and verification summary.
