---
status: in-progress
story: US-22
---

# US-22 — Quality, security and release acceptance gate

## Implemented

- Fail-closed `ReleaseGateDecision` domain policy: any Sev-1/2, failed/skipped test, missing migration/restore, security, rollback, Windows, hardware or dependency evidence blocks release.
- `scripts/release-gate.ps1` runs Core/App and full real WebView category with `POS_RUN_WEBVIEW_E2E=1`, parses TRX failed/skipped counts, scans transitive packages for vulnerabilities and emits commit-bound JSON evidence.
- Manual approval switches default false and cannot silently convert missing evidence into a pass.
- Release checklist, known-issues register, security review and rollback rehearsal templates.

## Current decision: NO-GO

US-22 cannot be marked done before its dependencies and manual acceptance exist. US-18 recovery and fault-injection evidence is now complete. Current explicit blockers include US-19 production provider where applicable, US-20 signed distribution, physical device certification and candidate-specific Windows/security/rollback sign-off.

## Evidence rule

Historic passing TRX is regression context only. A release candidate requires fresh zero-failed/zero-skipped evidence bound to its commit. WebView automation does not certify hardware, native DPI/high contrast or production deployment.
