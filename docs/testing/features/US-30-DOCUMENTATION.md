# US-30 — Documentation, UAT and deployment handover

**Capability:** US-30 delivery documentation · **Entry point:** `docs/` plus `scripts/test-documentation.ps1` · **Applies to:**
current development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Delivery lead · **Last verified:** 2026-12-12

## How to use this checklist

1. Read the guide you are validating and keep its metadata current.
2. Run `US30-01` onwards in order.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED` — never a historical pass after an impacting change.

## Scope

This documentation set itself: the feature-test guides, role guides, the configuration reference, deployment/update/backup docs,
the support runbook and the feature matrix — including that they match the shipped app and that no secret, credential or customer PII
appears in them.

## Prerequisites

- A checkout with the current app version and schema.
- A dry-run operator who did not write the feature (independent reader).
- `powershell -File scripts/test-documentation.ps1` runnable locally.

## Test data

| Item | Value |
|---|---|
| Guide under test | any guide in `docs/testing/features` |
| Config diff | the variables changed by the release |
| Evidence folder | `artifacts/documentation-gate/` |

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US30-01 | Happy path | Run the documentation gate, then have the independent reader execute one guide end to end without help. | Gate passes (guides + environment keys); the reader completes the guide and records evidence with only documented steps. | RETEST REQUIRED | — |
| US30-02 | Invalid/boundary | Break one guide deliberately (remove a required section, a metadata field, the status column or a local link) and re-run the gate. | The gate fails naming the exact guide and field, then passes again after the fix. | PASS (AUTOMATED) | `scripts/test-documentation.ps1` + `DocumentationQualityTests` cover metadata, sections, scenarios, case table columns, links and environment keys. |
| US30-03 | Disabled/unavailable | Check the guides for every variable the build reads and for any feature that is off by default. | Every environment key is catalogued in `docs/deployment/CONFIGURATION.md`; a default-off feature is documented as off. | RETEST REQUIRED | — |
| US30-04 | Permission denial | Attempt a documented action with an account the guide says cannot do it. | The guide's denial statement matches observed behaviour; a mismatch is a documentation defect. | RETEST REQUIRED | — |
| US30-05 | Restart/offline | Run a guide's restart and offline steps exactly as written. | The documented recovery matches; a guide that assumes network or a restart it does not mention is a defect. | RETEST REQUIRED | — |
| US30-06 | Failure/retry/recovery | Follow every failure/retry section of a guide, including the expected messages. | Quoted messages and codes match the build (Vietnamese UI text quoted verbatim), and the recovery leads to a consistent state. | RETEST REQUIRED | — |
| US30-07 | Deployment handover | Dry-run install, update, backup/restore and rollback instructions on a clean machine/profile. | A non-author completes them without undocumented steps; product/version identity, data paths, permissions and uninstall retention are stated. | NOT RUN | Independent clean-machine rehearsal has not happened; US-30 stays In progress / No-go. |

## Related impact

- A code, migration, permission, shared-component or route change makes every affected `PASS` a `RETEST REQUIRED` until re-run.
- Documentation must never carry real credentials, tokens, endpoints, PII or unredacted screenshots.
- Automated evidence never replaces manual UAT, provider approval, hardware certification or the clean-machine rehearsal.

## Cleanup

Revert the deliberate break from `US30-02`, restore any test account you changed, and keep the gate output as evidence.

## Automated test mapping

- `scripts/test-documentation.ps1` → `tools/Pos.DocumentationGate` with rules in `src/Pos.Core/DocumentationQuality.cs`; tests in
  `tests/Pos.Core.Tests/DocumentationQualityTests.cs`. Current result: **Passed (33 guides, 35 environment keys)**.
- The release gate collects the documentation result as mandatory evidence.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No independent clean-machine dry run has been signed off, so US-30 remains In progress / No-go; the Vietnamese operator and trainer
guides are being converted to English and are not yet a complete localized set.
