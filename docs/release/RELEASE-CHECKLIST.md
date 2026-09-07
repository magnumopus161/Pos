# Release acceptance gate

A release is **NO-GO by default**. Automated tests are necessary but cannot approve hardware, Windows native behavior, security review or rollback rehearsal.

## Automated evidence

Run from a clean release candidate commit:

```powershell
./scripts/release-gate.ps1
```

This runs Core and App tests, the full WebView category with `POS_RUN_WEBVIEW_E2E=1`, parses failed/skipped counters, runs a transitive vulnerable-package scan, and writes commit-bound TRX/log/JSON evidence under `artifacts/release-gate`. The default invocation intentionally returns NO-GO because manual approvals are absent.

Only after attaching signed evidence may the release owner pass the corresponding switches:

```powershell
./scripts/release-gate.ps1 -WindowsSmokeApproved -HardwareApproved `
  -SecurityReviewApproved -RollbackRehearsalPassed -DependenciesReady
```

A switch is an assertion about attached evidence, not a way to waive it.

## Mandatory go/no-go checks

- [ ] Candidate commit/tag is immutable and build artifacts map to it.
- [ ] Severity-1/2 issue count is zero for checkout, payment, recovery, backup/restore, permission and migration.
- [ ] Core, App, full functional/keyboard WebView suite: zero failed and zero skipped.
- [ ] Migration from supported old database and backup/change/restore pass; evidence attached.
- [ ] Windows production-like install/launch/resize/DPI/200%-zoom smoke signed.
- [ ] Dialog keyboard focus/Escape/return and narrow mobile navigation signed.
- [ ] Physical receipt/label/drawer/network matrix signed; WebView/loopback is not substituted.
- [ ] Dependency scan reviewed; critical/high findings resolved or formally blocked from release.
- [ ] Secret storage, diagnostic redaction, PII backup/export permissions and least privilege reviewed.
- [ ] Rollback rehearsal restores application and data; timestamps, operator and bundle recorded.
- [ ] Known issues contain no Sev-1/2 and customer-facing limitations are approved.
- [ ] Product owner, engineering, QA/security and deployment owner sign GO.

## Current dependency blockers

At creation of this gate, US-18 crash recovery, US-19 production e-invoice and US-20 signed distribution remain separate unfinished P0 gates. Therefore US-22 remains **In progress / NO-GO**, even if this repository's automated suites pass.

## Sign-off

| Role | Name | Evidence / date | Decision |
|---|---|---|---|
| Product owner | | | NO-GO |
| Engineering | | | NO-GO |
| QA / security | | | NO-GO |
| Deployment / hardware | | | NO-GO |
