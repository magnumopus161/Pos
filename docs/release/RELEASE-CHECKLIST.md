# Release acceptance gate

A release is **NO-GO by default**. Automated tests are necessary but cannot approve hardware, Windows native behavior, security review, rollback rehearsal, or legal/provider certification.

## Canonical command

Run from a clean, immutable candidate commit on the dedicated Windows release runner:

```powershell
./scripts/run-release-gate.ps1 `
  -Evidence C:\secure\pos-release-evidence.json `
  -PackageVersion 1.0.0 -PackageBuild 1 -PackageChannel Stable `
  -PackageUri https://updates.example.vn/pos/1.0.0.msix `
  -OldPackage C:\secure\previous\pos.msix
```

`scripts/release-gate.ps1` is only a compatibility wrapper for the same command. Approval switches are not accepted: a boolean cannot replace signed evidence.

This also runs the documentation gate, which requires all 30 feature guides, mandatory persona/operational files, valid local links, cataloged literal environment keys, and no suspicious secret assignment. Missing signed manual evidence keeps the default invocation at NO-GO.

The gate runs audited restore, deterministic Release build, signed MSIX and update-manifest verification, clean install/upgrade/data-retention rehearsal, Core/App/migration tests, the complete real WebView suite with `POS_RUN_WEBVIEW_E2E=1`, keyboard/page-quality extraction, and a transitive package audit. It retains logs, TRX, evidence, and decisions under `artifacts/release-gate`.

## Evidence contract

Start from `docs/release/release-evidence.template.json`. For each passing manual or prerequisite item:

- set `Status` to `Passed` and use the required evidence name/kind;
- set `CandidateCommit` to the full candidate SHA;
- set `RecordedAt`, `ApprovedBy` for manual approvals, and a file path in `Artifact`;
- set `ArtifactSha256` to the SHA-256 of that file.

The runner verifies the digest before copying manual evidence into the retained bundle. The evaluator rejects wrong schema/kind, abbreviated or mismatched commits, stale/future timestamps, absent files or hashes, duplicate items, vulnerabilities, zero tests, failures, and skips. Missing template values intentionally produce NO-GO.

## Mandatory go/no-go checks

- [ ] Candidate commit/tag is immutable, clean, and all evidence names that exact commit.
- [ ] Severity-1/2 issue count is zero for checkout, payment, recovery, backup/restore, permission, and migration.
- [ ] Core, App, full functional/keyboard WebView suite: zero failed and zero skipped.
- [ ] Documentation gate: all required roadmap guides plus supplemental foundational guides, required files/sections/scenarios, links, environment catalog, and secret checks pass.
- [ ] Independent non-author dry-run of customer/deployment instructions on a clean machine/profile/database is signed.
- [ ] Migration from a supported old database and backup/change/restore pass.
- [ ] Signed package and signed update manifest match their recorded checksums.
- [ ] Clean install, launch, in-place upgrade, retained data, and uninstall behavior pass.
- [ ] Windows production-like resize, DPI, 200% zoom, high contrast, dialog focus, and mobile navigation smoke are signed.
- [ ] Physical receipt/label/drawer/network matrix is signed; loopback/emulator evidence is not substituted.
- [ ] Dependency scan and secret storage, diagnostic redaction, PII access, ACLs, and least privilege are reviewed.
- [ ] Rollback rehearsal restores application and data with operator, timestamps, checksums, and logs.
- [ ] Known issues contain no Sev-1/2 and customer-facing limitations are approved.
- [ ] Applicable P0 prerequisites, including live e-invoice certification, are approved.
- [ ] Product owner, engineering, QA/security, and deployment owner sign GO.

## Current decision

**NO-GO.** Software automation and the fail-closed policy are implemented. US-19 live tenant/legal evidence, US-20 production-certificate clean-machine evidence, US-21 physical-device certification, and candidate-specific security, rollback, native Windows/DPI, known-issue, and final approvals remain external release evidence—not work that automation may fabricate.
