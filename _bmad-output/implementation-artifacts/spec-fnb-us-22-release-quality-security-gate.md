---
title: 'US-22 Release quality, security, and acceptance gate'
type: 'feature'
created: '2026-09-07'
status: 'in-progress'
review_loop_iteration: 0
baseline_commit: '7337bbc4bc0da7e11de5baf6aa32fb426d6a0c09'
context:
  - 'AGENTS.md'
  - '_bmad-output/specs/spec-fnb-market-gap-roadmap/stories.md'
  - 'tests/Pos.E2E.Tests/COVERAGE.md'
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** Release evidence is scattered across historical TRX files and prose, with no enforceable release decision contract. Stale documentation, disabled-by-default dependency auditing, and a newly reproduced narrow-navigation failure allow a build to appear releasable despite skipped tests, critical defects, or missing recovery/security/hardware proof.

**Approach:** Add a fail-closed machine-readable release evaluator and self-hosted Windows workflow, repair current in-scope UI regressions, expand all-page quality coverage, and publish auditable release/security evidence. The current candidate must remain **No-Go** while applicable P0 stories or manual approvals are incomplete.

## Boundaries & Constraints

**Always:** Reject skipped, missing, stale, interrupted, malformed, or failed evidence; require zero failed/skipped release tests; retain TRX/logs; audit packages with `NuGetAudit=true`; record commit/build/schema, commands, counts, known issues, rollback, native Windows/DPI, hardware, and approvals. Preserve US-21 work and offline-first behavior.

**Ask First:** Waiving a gate, lowering severity, suppressing/excluding a failure, accepting a vulnerable dependency, or changing production behavior beyond a reproduced release defect.

**Never:** Fabricate manual/CI/hardware proof, count skips as passes, claim GA/US-22 Done from WebView evidence, auto-approve screenshots, expose secrets/PII/database content, or implement US-18/19/20/30 inside this story.

## I/O & Edge-Case Matrix

| Scenario | State | Expected behavior |
|----------|-------|-------------------|
| Complete candidate | Clean commit and all current signed evidence | `Go` report with hashes, counts, timestamps, approvals |
| Invalid tests | Failure, skip, zero tests, stale/missing TRX, interrupted run | `No-Go` naming the exact gate/artifact |
| Security failure | Vulnerability, audit unavailable, or unresolved review finding | `No-Go`; retain scanner output; no offline bypass |
| Open risk | Sev-1/2 issue, unfinished P0 dependency, unsigned rollback/native/hardware check | `No-Go` with owner and blocker |
| UI regression | Keyboard, 320/390 navigation, page surface, or Blazor error fails | Fix root cause and rerun; never weaken assertion |

</frozen-after-approval>

## Code Map

- `src/Pos.Core/ReleaseQuality.cs` -- typed evidence model and fail-closed evaluator.
- `scripts/run-release-gate.ps1` -- new build/test/audit/TRX/report orchestrator.
- `.github/workflows/release-gate.yml` -- manually dispatched self-hosted Windows gate; no hosted hardware claims.
- `tests/Pos.Core.Tests/ReleaseQualityTests.cs` -- decision matrix.
- `tests/Pos.E2E.Tests/WebViewNavigationTests.cs` -- current 320/390 failure after the US-21 nav link; preserve semantic icon assertion.
- `tests/Pos.E2E.Tests/WebViewInteractionTests.cs`, `WebViewQualityTests.cs` -- keyboard and all-page surface/Blazor/overflow checks.
- `tests/Pos.E2E.Tests/WebViewApp.cs`, `README.md`, `COVERAGE.md` -- real process harness and evidence ledger.
- `Directory.Build.props` -- retain offline local default; release command explicitly enables mandatory online audit.
- `docs/release/` -- checklist, structured evidence template, security review, known issues, and decision report.
- `_bmad-output/feature-matrix.md` -- truthful In progress/No-Go state until external prerequisites pass.
- US-21 implementation/review artifacts -- read-only except the reproduced shared-navigation regression.

## Tasks & Acceptance

**Execution:**
- [x] `src/Pos.Core/ReleaseQuality.cs`, `tests/Pos.Core.Tests/ReleaseQualityTests.cs` -- implement and test fail-closed evidence evaluation, expected evidence kinds, full commit binding, schema validation, and SHA-256 requirements.
- [x] `tools/Pos.ReleaseGate`, `scripts/run-release-gate.ps1`, `.github/workflows/release-gate.yml` -- execute build, signed distribution checks, Core/App, migration/restore, full real WebView, package audit, artifact hash verification, external-evidence retention, and decision reporting.
- [x] `NavMenu.razor`, `WebViewNavigationTests.cs` -- repair the empty-icon narrow-navigation regression without weakening the test.
- [x] `WebViewQualityTests.cs`, `WebViewInteractionTests.cs` -- cover every applicable page at desktop/320/390, focus, overflow, and Blazor-error states.
- [x] `docs/release/*`, E2E `README.md`/`COVERAGE.md`, `feature-matrix.md` -- publish canonical evidence and the current No-Go decision.

**Acceptance Criteria:**
- Given any required proof is absent, stale, skipped, failed, vulnerable, unsigned, or malformed, when evaluated, then a nonzero `No-Go` report identifies every blocker.
- Given a self-hosted release run, when automation completes, then build, Core/App, migration/restore, full WebView, keyboard/page-quality, and dependency-audit artifacts are retained with zero skips.
- Given current prerequisites, when the report is generated, then incomplete P0/manual/native/hardware obligations remain No-Go blockers.
- Given navigation at 320/390 pixels, when the sheet is inspected, escaped, and used, then each visible link has icon geometry, main remains visible, focus returns, and routing works.

## Spec Change Log

- 2026-09-07: Implemented the automated gate and repaired the release-suite regressions. `artifacts/release-gate/us22-automated-final4` records Release build success, Core 219/219, App 75/75, migration/restore 5/5, real WebView 273/273, keyboard/page quality 87/87, zero skips, and zero vulnerable packages. Decision remains **No-Go** because the run preceded a clean candidate commit and required manual/P0 evidence is missing or unsigned.
- 2026-09-09: Hardened evidence against path-only or misclassified claims: schema v1 requires expected kinds, full candidate SHA, artifact SHA-256 and valid counts; the CLI verifies artifact bytes, and the runner retains verified manual evidence. Removed boolean approval shortcuts by making the legacy script delegate to the canonical evidence-based gate. Validation passed Core 339/339, App 80/80, release-policy tests 10/10, release-tool build with zero warnings/errors, integrity accept/tamper smoke, and focused real WebView self-order 1/1 with no skips. The full candidate gate remains not run until an immutable commit and external evidence exist.

## Design Notes

Structured evidence drives the decision; automation cannot author human approvals. The full workflow requires self-hosted Windows because generic hosted agents cannot certify MAUI native behavior or devices.

## Verification

**Commands:**
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore --filter ReleaseQuality`
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore`
- `POS_RUN_WEBVIEW_E2E=1 dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-build --filter "Name=Product_dialog_traps_keyboard_focus_and_restores_trigger_on_escape|Name~Mobile_navigation_does_not_hide_main"`
- `powershell -File scripts/run-release-gate.ps1 -Evidence docs/release/release-evidence.local.json` -- expected No-Go until P0/manual proof is supplied.
- `NuGetAudit=true NuGetAuditMode=all dotnet list Pos.slnx package --vulnerable --include-transitive --format json`

**Manual checks (if no CLI):**
- Independent approvers sign native Windows resize/DPI, physical hardware, rollback, security/PII/secret, and known-issue triage; blanks remain blockers.
