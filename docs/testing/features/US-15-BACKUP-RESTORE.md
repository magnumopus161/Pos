# US-15 — Backup, restore and data export

**Capability:** US-15 data protection · **Route:** **Sao lưu dữ liệu** (`/data-protection`) · **Applies to:** current
development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12

## How to use this checklist

1. Use a dedicated, backed-up UAT profile/database.
2. Run `US15-01` onwards in order; a failure stops the dependent cases.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.

## Scope

Create, schedule, validate and restore a `.bbbackup` package, plus exporting operational data. Restore must never silently replace
live data, and a corrupt package must be refused.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); a separate UAT profile.
- Two synthetic accounts: one with `SettingsManage` (and `Data.BackupManage`), one without.
- A destination folder you control; for the cloud case, a provider client already installed and signed in.

## Test data

| Item | Value |
|---|---|
| Backup A | taken before any synthetic order |
| Backup B | taken after one paid order and one cash movement |
| Corrupt file | a truncated copy of B |

Record the baseline order, cash, stock and licence state before starting.

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US15-01 | Happy path | Create backup A, sell one item, create backup B, then restore B on the same machine after a restart. | Both packages report success with a size and timestamp; restore reproduces the order and cash movement exactly once. | RETEST REQUIRED | — |
| US15-02 | Invalid/boundary | Try restoring a truncated file, a package from a newer schema, a package from another device identity, and a destination inside the live data directory. | Each attempt is refused with a Vietnamese message and no change to live data; the live database path is never offered as a destination. | RETEST REQUIRED | — |
| US15-03 | Disabled/unavailable | Configure a schedule, then make the destination unwritable (or remove the cloud client) and run a backup; close a shift afterwards. | The app reports the failure without failing the sale or the shift; the shift-close backup failure is a warning, not a second close. | RETEST REQUIRED | — |
| US15-04 | Permission denial | Sign in without the backup permission; check navigation, `/data-protection` directly and a restore action. | Route denied, no restore action, no audit row. | RETEST REQUIRED | — |
| US15-05 | Restart/offline | Restore B, restart, then reopen with no network. | Restored data persists; the app never needs the network to read the database. | RETEST REQUIRED | — |
| US15-06 | Failure/retry/recovery | Interrupt a restore (close the app mid-way), reopen and retry; verify the pre-restore snapshot still exists. | The retry completes or the previous data stays intact; no half-restored state is treated as success. | RETEST REQUIRED | — |

## Related impact

- Restoring also restores settings, users, licences and product photos; after a restore, verify one paid order, the shift report and
  the cash ledger before selling again.
- A backup taken before a schema upgrade cannot be restored into the newer build.
- Diagnostic bundles never include the database or a backup file.

## Cleanup

Delete the synthetic packages once the evidence is captured, restore the schedule to its previous value, and reconcile the cash
ledger.

## Automated test mapping

- Real app: `UnoBackupAndReceiptPrintTests` (create, verified package, corrupt-file refusal), run with `POS_RUN_UNO_E2E=1`; a skipped
  test is **NOT RUN**.
- Core: package manifest, checksum and schema-compatibility contracts in `tests/Pos.Core.Tests`.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No cloud-provider upload verification and no independent clean-machine restore rehearsal have been recorded.
