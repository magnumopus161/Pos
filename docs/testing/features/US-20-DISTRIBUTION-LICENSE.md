# US-20 — Installer, update, rollback and licence

**Capability:** US-20 distribution and licence handling · **Screens:** installer, app start-up, **Kiểm tra thiết bị** (`/support`)
· **Applies to:** current development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Deployment / Product QA · **Last verified:** 2026-12-12

> Nothing in this guide is a released installer. The Windows build ships unpackaged today; the Store MSIX is a decision, not an
> implementation (see [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md)).

## How to use this checklist

1. Use a clean Windows test account without an installed Store package and a dedicated, backed-up UAT database.
2. Run `US20-01` onwards in order.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.

| App version/commit | Database/profile | Tester | Date/time |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Scope

Install, first start, identity and data path, licence import (valid, forged, downgrade, expired), update check with and without a
configured channel, rollback with data retention, and uninstall data retention.

## Prerequisites

- A Windows test account with no previous package, write access to `%LOCALAPPDATA%\BeansAndBills\POS`, and enough free space.
- Two synthetic accounts: one with `SupportDiagnostics`/`SettingsManage`, one without.
- Synthetic artefacts: a valid `.bblicense` for each plan (mini, lite, standard, pro-fnb), a forged-signature file, an expired
  licence, and a sandbox update package/manifest.

## Test data

| Item | Value |
|---|---|
| Licence files | valid per plan, forged signature, expired period, mismatched plan |
| Update | manifest with a wrong signature, a package with a wrong publisher, a valid sandbox package |
| Identity | `ApplicationId` from `src/Pos.Uno/Pos.Uno.csproj` |

Record the baseline of the data directory, schema version and licence state before starting.

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US20-01 | Happy path | Install/launch the build, create the administrator, import a valid `.bblicense` on **Kiểm tra thiết bị**, restart, then check the licence display and the data path. | Clean start, licence imported and displayed, data path `%LOCALAPPDATA%\BeansAndBills\POS` created, no blocking gate (licence enforcement was removed on 2026-10-27). | RETEST REQUIRED | — |
| US20-02 | Invalid/boundary | Import no file, an empty file, invalid JSON, a forged signature, a licence whose expiry precedes its issue date, and a plan that does not exist. | Each attempt is refused with a field-local Vietnamese error and `aria-invalid`; the existing licence state is unchanged. | RETEST REQUIRED | — |
| US20-03 | Disabled/unavailable | With no update channel configured, press check-for-update; import an expired licence; then create a sale and open `/support`. | Update reports "not configured" without inventing a version; an expired licence is displayed but blocks nothing; the sale completes. | RETEST REQUIRED | — |
| US20-04 | Permission denial | Sign in without the support/settings permission; check navigation, `/support` directly and the import action. | Route denied, no import action, no audit row. | RETEST REQUIRED | — |
| US20-05 | Restart/offline | Import a licence, close the app, reopen with no network. | Licence state and data restored; start-up never needs the network. | RETEST REQUIRED | — |
| US20-06 | Failure/retry/recovery | Retry the same signed file after a bad file, re-import the same entitlement, double-click import, and roll back one build. | Import is idempotent, identity and orders survive, and a rollback keeps `%LOCALAPPDATA%\BeansAndBills\POS` intact. | RETEST REQUIRED | — |
| US20-07 | Uninstall retention | Uninstall the app on the test machine, then reinstall and start. | Shop data remains in the stable directory; only an explicit, approved delete removes it. | RETEST REQUIRED | — |
| US20-08 | Update manifest | Point the updater at a sandbox manifest, then at a manifest with a wrong signature or a wrong publisher. | The valid manifest is accepted with its checksum; the invalid one is rejected and the running build is unchanged. | RETEST REQUIRED | — |

## Related impact

- Data path and identity must stay stable across installs, updates and rollbacks; a changed `ApplicationId`/publisher would create
  a separate package instead of an update.
- Never log a private key, licence token or credential. Diagnostic bundles must not contain `pos.db3`.
- An older build restores the pre-2026-10-27 licence gates, so never use a downgrade to bypass anything.

## Cleanup

Remove the synthetic licence files, keep the imported state only on the disposable profile, and restore the test machine's
previous build.

## Automated test mapping

- Core: `DistributionTests`, licence signature/verification tests, update-manifest verification.
- Real app: the distribution/support group in `tests/Pos.E2E.Tests/Uno/*` with `POS_RUN_UNO_E2E=1`; a skipped test is **NOT RUN**.
- Packaging and signing are outside automation: `scripts/build-windows-package.ps1` and the release gate remain manual/signed.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No Store package exists, no production code-signing certificate has been used, and no clean-machine install/upgrade/uninstall has
been recorded. Android distribution goes through CI → Firebase App Distribution
([`../../deployment/CI-BUILDS.md`](../../deployment/CI-BUILDS.md)).
