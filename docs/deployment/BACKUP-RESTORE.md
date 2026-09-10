# Backup and restore

**Applies to:** current development build · **Schema:** 1 · **Owner:** Deployment · **Last reviewed:** 2026-09-09

## Backup policy

Use **Sao lưu dữ liệu** with authorized `SettingsManage` access. Create a backup before update, migration, restore, device deployment or high-risk configuration. Scheduled/manual backups include the SQLite snapshot and allowed assets/config; support logs and diagnostic ZIPs are operational evidence, not business backup content.

Store packages on an approved protected destination separate from the workstation. The product does not define contractual retention, RPO or RTO yet; record the shop-approved schedule and retention in the go-live evidence rather than inventing values.

## Create and verify

1. Confirm no payment is `AwaitingPayment`, `PartiallyPaid`, `Pending` or `Unknown` and sufficient destination/free disk exists.
2. Create the backup and record app/schema version, operator, UTC/local timestamp, path and package checksum.
3. Use the product verification action; require readable manifest, exact sizes/checksums and SQLite `integrity_check=ok`.
4. Copy to the protected destination and verify again. A copied file that was not verified is not a usable backup.
5. Periodically restore the package into a clean test profile and complete the post-restore checks below.

## Restore on same or new machine

1. Stop sales, preserve the current data directory and confirm the package schema is not newer than the app supports.
2. Launch under the intended Windows account; DPAPI-protected license/update state is account-bound and may require authorized re-provisioning.
3. Select the verified package. The app creates a safety backup and stages restore for startup.
4. Restart once. If application fails, the restore coordinator rolls back database/assets to the safety backup; do not delete staged/safety files manually.
5. Verify administrator login, active/closed shifts, latest paid order/payment, customer masking, cash/report totals, inventory/loyalty ledgers, configured provider states and one safe device preview/probe.
6. Create and verify a fresh post-restore backup before reopening sales.

## Failure and disaster exercise

For checksum, compatibility, integrity, disk-full, interrupted staging or startup failure: stop, retain original/package/safety backup and redacted diagnostics, and follow [RUNBOOKS.md](../support/RUNBOOKS.md). Never edit SQLite, remove WAL/journal files, blind-downgrade schema, or repeatedly apply the same uncertain restore.

A non-author must rehearse backup/change/restore on a clean profile/database and record elapsed time; observed timing informs future RPO/RTO decisions but is not a guarantee.

## Evidence

| Tester | Date/time | App/schema/commit | Source/destination | Checksum/integrity | Restore profile | Post-check | Evidence |
|---|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

**Impact review:** Commercial Story 1.1 adds a separate PostgreSQL-backed Commercial database and Data Protection key ring; the desktop SQLite backup package is unchanged and does not include Commercial accounts, provider links, server sessions or OIDC token material. Commercial backup/restore must be handled as a paired PostgreSQL/key-ring operation in `docs/deployment/COMMERCIAL-PLATFORM.md`. Existing protected data, update/license account binding and provider secrets still require their documented provisioning rules.
