# US-22 — Release gate

**Capability:** US-22 release gate · **Entry point:** `scripts/run-release-gate.ps1` · **Applies to:** current development build
(`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Release engineer · **Last verified:** 2026-12-12

## How to use this checklist

1. Run on a clean checkout with the toolchain restored and a disposable data profile.
2. Run `US22-01` onwards in order; a gate failure stops the release.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.

## Scope

Build, unit/integration tests, documentation drift, dependency/secret scan, packaging, signing, upgrade rehearsal and the evidence
folder the gate writes. Out of scope: store publishing and marketing sign-off.

## Prerequisites

- Windows build machine with the .NET SDK from `global.json` and the workloads the app needs.
- Signing material referenced through environment variables only (`POS_SIGNING_CERTIFICATE_PATH`,
  `POS_SIGNING_CERTIFICATE_PASSWORD`, `POS_UPDATE_SIGNING_CERTIFICATE_PATH`, `POS_UPDATE_SIGNING_CERTIFICATE_PASSWORD`,
  `POS_UPDATE_PACKAGE_URI`, `POS_OLD_MSIX_PATH`) — never committed.
- A previous MSIX for the upgrade rehearsal, and `artifacts/` writable.

## Test data

| Item | Value |
|---|---|
| Commit | a build commit of the release candidate |
| Old package | the last shipped MSIX |
| Evidence folder | `artifacts/release-gate/<timestamp>/` |

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US22-01 | Happy path | Run `scripts/run-release-gate.ps1` on a clean tree with signing variables set. | Every stage reports success, the package and update manifest are produced, and the evidence folder holds the logs and checksums. | RETEST REQUIRED | — |
| US22-02 | Invalid/boundary | Run with a missing signing variable, a wrong certificate password, no `POS_OLD_MSIX_PATH`, and one intentionally failing unit test. | Each failure stops the gate before packaging with a specific message; nothing is signed with a placeholder. | RETEST REQUIRED | — |
| US22-03 | Disabled/unavailable | Run with `POS_RUN_UNO_E2E` unset and with the documentation gate failing. | Unset E2E is reported as **not run** (never as passing) and a documentation failure blocks the release. | RETEST REQUIRED | — |
| US22-04 | Permission denial | Run without administrator rights and from a non-clean tree. | The gate reports what it cannot do instead of producing a partial package; uncommitted changes are flagged. | RETEST REQUIRED | — |
| US22-05 | Restart/offline | Interrupt the gate mid-package, then re-run offline; run twice into the same evidence folder. | The re-run cleans stale outputs and succeeds; a stage that needs the network reports it instead of hanging; artifacts are never mixed between runs. | RETEST REQUIRED | — |
| US22-06 | Failure/retry/recovery | Fail one packaging step, retry only that step, then re-run the whole gate. | The retry reuses the verified build, the whole-gate re-run produces a fresh package, and no partial artifact is ever signed. | RETEST REQUIRED | — |
| US22-07 | Upgrade rehearsal | Install the old MSIX, then the new one over it, and open the app with existing shop data. | Data survives the in-place upgrade; schema migrates forward; a rollback to the old package still reads the migrated data or is explicitly refused. | RETEST REQUIRED | — |

## Related impact

- The attestation/protected-assembly hashes must match the packaged files.
- The update manifest must be signed by the update key and point at a reachable `POS_UPDATE_PACKAGE_URI`.
- A green gate never substitutes for manual UAT, hardware tests or an independent clean-machine rehearsal.

## Cleanup

Keep the evidence folder as release evidence, delete local packages that are not needed, and rotate any temporary signing material.

## Automated test mapping

- The gate itself: `scripts/run-release-gate.ps1` runs the full unit suite, the documentation gate and the packaging steps; its result
  is the automated evidence.
- Any skipped test in that run is **NOT RUN**, not a pass.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

The gate has not been exercised on a clean machine in the last recorded run; no store packaging or production certificate exists; the
upgrade rehearsal requires an old MSIX that is not kept in the repository.
