---
title: 'US-30 Documentation, UAT, Training, and Deployment Enablement'
type: 'chore'
created: '2026-09-09'
status: 'in-review'
baseline_commit: 'cc71593c4239cd99401be4bada65deee6d83a29c'
review_loop_iteration: 0
context:
  - '_bmad-output/specs/spec-fnb-market-gap-roadmap/documentation-plan.md'
  - 'AGENTS.md'
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** Most capabilities lack versioned manual UAT, complete Vietnamese role guides, training material, and enforceable configuration/deployment documentation. Documentation drift currently does not fail the release gate.

**Approach:** Backfill an executable guide for every current roadmap capability, complete persona and operational docs, and add a deterministic gate for required files, structure, links, and environment variables. Automated validation never substitutes for clean-machine, provider, or hardware sign-off.

## Boundaries & Constraints

**Always:** Use Vietnamese and exact UI labels for operator/training procedures. Each guide covers metadata, scope, prerequisites, synthetic data, happy/invalid/denied/disabled paths, restart/offline/recovery, persisted/report effects, cleanup, automated mapping, manual evidence, and limitations. Keep `docs/deployment/CONFIGURATION.md` the sole configuration source and catalog every literal environment key with default, sensitivity, scope, restart, validation, and safe example. Redact PII, secrets, private endpoints, and machine paths.

**Ask First:** Changing product behavior, permissions/defaults, non-documentation release requirements, or recording external sign-off as passed.

**Never:** Invent screenshots, evidence, certification, clean-machine results, credentials, RPO/RTO, silent-install support, or GA readiness; duplicate configuration truth; mark US-30 Done without independent dry-run evidence.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|---------------|----------------------------|----------------|
| Complete docs | Guides/catalog are current | Gate emits auditable pass evidence | Release retains artifact |
| Undocumented key | Literal environment key absent from catalog | Gate identifies key/source | Release fails closed |
| Incomplete guide | Missing metadata, section, file, or link | Gate identifies file defect | Release fails closed |
| External evidence pending | Sign-off remains blank | US-30 stays In progress/No-Go | Never infer a pass |

</frozen-after-approval>

## Code Map

- `_bmad-output/specs/spec-fnb-market-gap-roadmap/documentation-plan.md:1`; `stories.md:400` -- required tree, template, and acceptance contract.
- `_bmad-output/feature-matrix.md:32`; `tests/Pos.E2E.Tests/COVERAGE.md:1` -- capability inventory and truthful automated/manual evidence.
- `docs/README.md:1`; `docs/deployment/CONFIGURATION.md:1`; `docs/{user,deployment,support,release}/` -- incomplete index, sole config catalog, and reusable guides.
- `src/Pos.App/MauiProgram.cs:208`; `SelfOrderLanHost.cs:19`; `src/Pos.Data/LocalDistributionService.cs:50`; `src/Pos.Cloud/Program.cs:15` -- environment-key discovery boundaries.
- `scripts/run-release-gate.ps1:1`; `src/Pos.Core/ReleaseQuality.cs:40`; `.github/workflows/release-gate.yml:1` -- fail-closed evidence integration.

## Tasks & Acceptance

**Execution:**
- [x] Current-capability guides under `docs/testing/features/` -- backfill executable per-capability UAT using the mandated template and truthful evidence/blank sign-off fields.
- [x] `docs/user/*.md` -- complete cashier, service, kitchen, manager, owner, and training/handover guides; preserve and cross-link existing specialized guides.
- [x] `docs/deployment/*.md`, `docs/support/*.md`, `docs/release/*.md`, `docs/README.md` -- complete canonical install/config/update/backup/hardware/go-live/runbook/release navigation and explicit No-impact/known-limit statements.
- [x] `scripts/test-documentation.ps1` and automated tests -- validate inventory, metadata/sections, local links, unsafe placeholders/secrets, and literal environment-key coverage with focused failing fixtures.
- [x] `scripts/run-release-gate.ps1`, `src/Pos.Core/ReleaseQuality.cs`, workflow/template -- require and retain documentation-gate evidence before Go.
- [x] `_bmad-output/feature-matrix.md`, US-30 guide -- record produced artifacts and automated evidence while retaining In progress until independent clean-machine dry-run/sign-off.

**Acceptance Criteria:**
- Given any current roadmap capability, when QA opens its guide, then required scenarios, effects, cleanup, mappings, and unsigned evidence fields exist.
- Given each persona, when training occurs, then Vietnamese workflows, practice, competency, escalation, and handover records exist.
- Given a key is undocumented or a mandatory file/link disappears, when validation runs, then it fails actionably and blocks release.
- Given automation passes without independent dry-run or applicable external approval, when status is reported, then US-30 remains In progress and No-Go.

## Spec Change Log

## Design Notes

Use common headings plus capability-specific scenario tables. Guides link to, never copy, runtime values from `CONFIGURATION.md`.

## Verification

**Commands:**
- `powershell -File scripts/test-documentation.ps1` -- all 30 guides, persona/deployment/support files, links, metadata, and environment keys pass.
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj -c Release --no-restore` -- documentation gate fixtures and release evaluator regressions pass.
- `dotnet build Pos.slnx -c Release --no-restore` -- documentation/release integration builds cleanly.
- `powershell -File scripts/run-release-gate.ps1 -Evidence docs/release/release-evidence.template.json` -- documentation evidence is present; overall decision remains No-Go while signed external evidence is missing.

**Manual checks (if no CLI):**
- A non-author deployment/support person must dry-run the guides on a clean Windows profile/database and sign `docs/deployment/GO-LIVE-CHECKLIST.md`; until then US-30 is not Done.

**Implementation verification (2026-09-09):**
- Documentation gate: 30/30 guides and 31 code/script environment keys passed; evidence emitted at `artifacts/documentation-gate/us30-final/documentation-evidence.json`.
- Focused matrix/release tests: 12 passed, 0 failed, 0 skipped (`DocumentationQualityTests|ReleaseQualityTests`).
- Release solution build: 0 warnings, 0 errors.
- Full Core run: 340 passed, 1 unrelated existing `SelfOrderTests.Public_submission_uses_current_pos_price_options_promotions_and_tax_and_is_idempotent` failure (expected 90,000, actual 110,000); product behavior was not changed under this documentation-only approval.
- No new WebView test applies because no route, UI, runtime behavior, persistence, or E2E bootstrap changed; the existing 273-case result is retained only as historical mapping, not rerun evidence.
- Independent clean-machine documentation dry-run remains unsigned; release evaluation therefore remains No-Go.
