---
title: 'US-20 signed installer, safe upgrade, rollback, and licensing'
type: 'feature'
created: '2026-09-09'
status: 'done'
review_loop_iteration: 0
baseline_commit: 'e03f99f8699e3b71b318fc867faa560b59d0c877'
context:
  - 'AGENTS.md'
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** The Windows app still has template identity and unpackaged development output. Shops cannot prove a signed, data-preserving install/upgrade path, and the app has no safe update-channel or offline-license behavior.

**Approach:** Introduce branded MSIX distribution with fail-closed signing/reproducibility checks, startup migration safeguards, signed update metadata, and locally durable license/trial grace state. Surface version, schema, update, and license status in the protected support UI without interrupting an active sale.

## Boundaries & Constraints

**Always:** Keep shop data in a stable per-user path outside package-version folders; preserve it on upgrade/uninstall by default. Verify signatures before offering/installing updates. Back up and integrity-check the database before schema migration. Block update launch while any payment session is unresolved. Keep license and update failures non-destructive, redacted, restart-safe, and usable offline through the configured grace period. Treat certificate/private-key material as external secrets. Keep US-20 `In progress` until a signed artifact passes clean-machine install/upgrade/retention evidence.

**Ask First:** Changing the released package identity/publisher after artifacts are distributed; shortening an already-issued license/grace period; deleting customer data during uninstall; enabling automatic update installation rather than operator-controlled download/install.

**Never:** Commit signing keys, license signing keys, tokens, or production endpoints; trust unsigned manifests/licenses; migrate during a payment operation; count trial/license checks as sales revenue or remote telemetry; claim signing/install certification from unit or WebView tests alone; implement deferred US-30 backfill.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|---------------|----------------------------|----------------|
| Fresh install | Signed stable/pilot MSIX; no data | Launches with branded identity and creates stable data directory | Invalid/missing signature fails the release workflow |
| Safe upgrade | Existing schema-1 database | Preflight checks disk/integrity, creates verified backup, upgrades in place, retains data | Failure records recovery guidance and leaves original database usable |
| Update available | Valid signed manifest with newer compatible build | Support UI shows channel, release notes, defer deadline, and verified package action | Reject stale, malformed, incompatible, downgraded, or invalidly signed metadata |
| Payment active | Pending/unknown/part-paid payment exists | Update installation remains blocked | Explain that payment must be reconciled first |
| License outage | Valid cached license/trial within grace | Counter remains usable and shows remaining grace | Redacted warning; retries cannot shorten cached entitlement |
| License expired | Grace exhausted before new sale starts | Block protected selling actions, retain support/backup access | Never terminate an in-progress checkout; show activation/recovery guidance |

</frozen-after-approval>

## Code Map

- `src/Pos.App/Pos.App.csproj`; `Platforms/Windows/Package.appxmanifest`; `Resources/AppIcon/*`; `Resources/Splash/*` -- replace template identity/assets and produce configurable signed MSIX.
- `src/Pos.App/MauiProgram.cs` -- stable data path and startup/distribution service wiring; current `FileSystem.AppDataDirectory` is package-sensitive.
- `src/Pos.Core/DataProtection.cs`; `src/Pos.Data/LocalDataProtectionService.cs` -- reuse checksummed SQLite backup/schema metadata; add pre-migration safety contract rather than parallel backup logic.
- `src/Pos.Data/SqliteOrderStore.cs:186` -- existing persisted non-paid sessions are the source of truth for update blocking.
- `src/Pos.Core/HardwareSupport.cs`; `src/Pos.Data/LocalHardwareSupportService.cs:122`; `src/Pos.App/Components/Pages/SupportDiagnostics.razor` -- version/schema diagnostics and protected operator surface.
- `.github/workflows/release-gate.yml`; `scripts/run-release-gate.ps1`; `scripts/build-signed-update-manifest.ps1` -- extend existing fail-closed candidate evidence with package, signed channel manifest, signature, and install-upgrade smoke results.
- `docs/deployment/INSTALL-WINDOWS.md`; `docs/deployment/UPDATE-ROLLBACK.md` -- currently state installer/channel automation is unsupported.

## Tasks & Acceptance

**Execution:**
- [x] `src/Pos.Core/Distribution.cs`; `src/Pos.Data/LocalDistributionService.cs` -- model and persist signed update-channel, defer, payment-safe install readiness, license/trial/grace, and startup-preflight outcomes.
- [x] `src/Pos.App/Pos.App.csproj`; `src/Pos.App/Platforms/Windows/Package.appxmanifest`; branded SVG assets -- establish stable Beans & Bills identity/version and secret-driven MSIX signing without local secret defaults.
- [x] `src/Pos.App/MauiProgram.cs`; startup/data-protection code -- migrate legacy app data by copy-with-verification, then run disk/integrity/backup preflight before database initialization.
- [x] `src/Pos.App/Components/Pages/SupportDiagnostics.razor`; diagnostic bundle implementation -- show app/build/schema/channel/license/update/recovery status and guarded actions using existing compact Shadcn patterns.
- [x] `scripts/build-windows-package.ps1`; `scripts/build-signed-update-manifest.ps1`; `scripts/test-windows-upgrade.ps1`; release workflow/evaluator -- produce checksummed package and ECDSA-signed channel artifacts, then verify signature plus install → launch → seed → upgrade → retained-data → uninstall-retention on self-hosted Windows.
- [x] Core/App/WebView tests, deployment docs, `tests/Pos.E2E.Tests/COVERAGE.md`, and `_bmad-output/feature-matrix.md` -- cover the matrix and record software versus externally signed evidence truthfully.

**Acceptance Criteria:**
- Given configured signing secrets, when CI builds a candidate, then a reproducible branded MSIX, checksum, signature evidence, and upgrade-smoke artifacts are emitted; missing/invalid signing evidence fails closed.
- Given an old database and sufficient disk, when the upgraded app starts, then it creates and validates a pre-migration backup before initialization and preserves orders/settings/assets.
- Given a signed update or license response, when it is validated, then only newer compatible metadata extends local state; replay, downgrade, tampering, clock rollback, and outage cannot erase valid grace.
- Given pending payment or active checkout state, when update/license state changes, then selling is not interrupted and update installation is unavailable until reconciliation.
- Given SettingsManage/SupportDiagnostics access, when support is opened or diagnostics exported, then app version, build, schema, channel, license state, and safe recovery status appear without secrets.

## Spec Change Log

- 2026-09-09: Implementation completed through the software and local package-validation boundary. US-20 remains `in-progress` because the destructive install/upgrade/uninstall-retention rehearsal was not run outside a dedicated clean Windows account and no production signing certificate evidence exists.
- 2026-09-09: Runtime downloads now require Windows trust plus exact signed package publisher/identity/version after signed-manifest SHA-256 verification. Conflicting equal-build replay is rejected, and release rehearsal evidence is full-commit-bound with clean-profile, machine/SID/OS, package hash/signer, identity/version, database-integrity, and uninstall-retention facts.
- 2026-09-09: Upgrade rehearsal no longer deletes and replaces the prior app database with a handcrafted orders fixture. It requires the installed old app to initialize its own database, adds a synthetic administrator sentinel with a random non-reusable credential in place, then requires candidate database/routing readiness, a verified pre-migration backup containing that sentinel, post-migration retention, and uninstall retention.

## Design Notes

Use signed envelopes over canonical payload bytes with an embedded public verification key; private keys remain CI/provider secrets. The app may download a verified package but delegates replacement to Windows/MSIX after explicit operator action. Trial start and last-known-valid entitlement are monotonic durable state; wall-clock rollback produces a warning and cannot grant extra time.

## Verification

**Commands:**
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore` -- distribution and migration-safety tests pass.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore` -- UI contracts and DI pass.
- `POS_RUN_WEBVIEW_E2E=1 dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-build --filter FullyQualifiedName~WebViewDistributionTests` -- real support/update/license flows pass with zero skips.
- `pwsh ./scripts/build-windows-package.ps1` and `pwsh ./scripts/test-windows-upgrade.ps1` on the release runner -- signed artifact and clean-machine retention evidence pass; otherwise US-20 remains `In progress`.

**Latest evidence (2026-09-09):** Debug solution build passed with 0 warnings/errors; Core 346/346 and App 81/81 passed; focused distribution plus upgrade-probe tests passed 11/11; startup-marker test passed 1/1; affected distribution, startup/auth boundary, and navigation WebView tests passed 38/38 with zero skips in `us20-startup-upgrade-rehearsal.trx`. The reviewed package script previously produced and Authenticode-verified a local test-signed Pilot `1.0.2.3` MSIX with stable identity, and the separate ECDSA update-manifest script generated and self-verified a checksum-bound envelope. Runtime verification and the strengthened clean-profile candidate-bound rehearsal contract are fail-closed, but the destructive package rehearsal itself was not rerun in this development profile and this remains neither production-certificate nor independent clean-machine upgrade evidence.

## Suggested Review Order

**Distribution and licensing boundary**

- Start with signed metadata, DPAPI state, bounded downloads, and offline-grace rules.
  [`LocalDistributionService.cs:8`](../../src/Pos.Data/LocalDistributionService.cs#L8)

- Review cryptographic envelopes and permission-protected distribution operations.
  [`Distribution.cs:177`](../../src/Pos.Core/Distribution.cs#L177)

- Confirm counter, QR, and waiter entry points block only new sales.
  [`SelfOrdering.cs:129`](../../src/Pos.Core/SelfOrdering.cs#L129)
  [`WaiterOrdering.cs:152`](../../src/Pos.Core/WaiterOrdering.cs#L152)

**Upgrade and operator experience**

- Verify legacy SQLite copying and pre-migration backup fail closed.
  [`LocalDistributionService.cs:343`](../../src/Pos.Data/LocalDistributionService.cs#L343)

- Trace startup ordering before any SQLite store initialization.
  [`MauiProgram.cs:49`](../../src/Pos.App/MauiProgram.cs#L49)

- Inspect release notes, activation, deferral, and verified package actions.
  [`SupportDiagnostics.razor:56`](../../src/Pos.App/Components/Pages/SupportDiagnostics.razor#L56)

**Release evidence and packaging**

- Validate branded stable package identity and publisher metadata.
  [`Package.appxmanifest:9`](../../src/Pos.App/Platforms/Windows/Package.appxmanifest#L9)

- Review certificate checks and deterministic package evidence generation.
  [`build-windows-package.ps1:1`](../../scripts/build-windows-package.ps1#L1)

- Confirm channel envelopes bind the deployed verifier, URI, and package checksum.
  [`build-signed-update-manifest.ps1:1`](../../scripts/build-signed-update-manifest.ps1#L1)

- Check the release gate requires package, manifest, and destructive upgrade evidence.
  [`run-release-gate.ps1:111`](../../scripts/run-release-gate.ps1#L111)
  [`ReleaseQuality.cs:53`](../../src/Pos.Core/ReleaseQuality.cs#L53)

**Verification**

- Review cryptographic, migration, authorization, payment-block, and restart regressions.
  [`DistributionTests.cs:12`](../../tests/Pos.Core.Tests/DistributionTests.cs#L12)

- Finish with real Windows WebView activation and expired-sale behavior.
  [`WebViewDistributionTests.cs:12`](../../tests/Pos.E2E.Tests/WebViewDistributionTests.cs#L12)
