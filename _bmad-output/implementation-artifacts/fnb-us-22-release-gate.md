---
status: in-progress
story: US-22
---

# US-22 — Quality, security and release acceptance gate

## Implemented

- Fail-closed `ReleaseGateDecision` domain policy: any Sev-1/2, failed/skipped test, missing migration/restore, security, rollback, Windows, hardware or dependency evidence blocks release.
- Evidence schema enforces the expected kind for every named gate, full candidate SHA binding, timestamps, SHA-256 artifact integrity, nonnegative counts, zero skipped tests and signed manual approvals.
- `scripts/run-release-gate.ps1` runs audited restore/build, signed package/update checks, clean install/upgrade retention, Core/App/migration and complete real WebView tests with `POS_RUN_WEBVIEW_E2E=1`, then retains verified artifacts and a machine-readable decision.
- Passing external evidence is hash-verified and copied into the release bundle; `scripts/release-gate.ps1` is only a compatibility wrapper, so approval switches cannot substitute for evidence.
- Release checklist, fail-closed JSON template, known-issues register, security review and rollback rehearsal records are canonicalized under `docs/release` and `docs/deployment`.

## Current decision: NO-GO

The software implementation of the gate is complete, but US-22 cannot be marked Done before external candidate acceptance exists. US-18 recovery and fault-injection evidence is complete. Current explicit blockers are US-19 live-tenant/legal certification where applicable, US-20 production-certificate clean-machine evidence, US-21 physical-device certification, and candidate-specific Windows/DPI, security, rollback, known-issue and final approvals.

## Evidence rule

Historic passing TRX is regression context only. A release candidate requires fresh zero-failed/zero-skipped evidence bound to its full commit hash. Every passing artifact must exist and match its declared SHA-256. WebView automation does not certify hardware, native DPI/high contrast or production deployment.
