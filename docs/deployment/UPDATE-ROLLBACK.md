# Update and rollback

**Applies to:** Beans & Bills POS MSIX · **Schema:** 1 · **Owner:** Deployment · **Last reviewed:** 2026-09-19

## Update channels

Configure the installation environment before first launch:

- `POS_RELEASE_CHANNEL`: `Pilot` or `Stable` (default `Stable`).
- `POS_UPDATE_MANIFEST_URI`: HTTPS address of the channel manifest.
- `POS_UPDATE_PUBLIC_KEY_PEM`: ECDSA-P256 public key used to verify manifests.
- `POS_LICENSE_PUBLIC_KEY_PEM`: public license-verification key.

The app accepts only signed, unexpired manifests for its configured channel, a strictly greater build and publication time, a compatible schema, an HTTPS package URL, and a valid SHA-256 package checksum. `scripts/build-signed-update-manifest.ps1` binds that checksum and the final package URI into a separately ECDSA-signed channel envelope. After download, Windows trust verification must also accept the MSIX/MSIXBundle; its signed manifest must contain identity `BeansAndBills.POS`, publisher `CN=Beans and Bills`, and the exact manifest version/build. Checksum success alone is insufficient. Replay (including a conflicting equal-build manifest), downgrade, channel mismatch, tampering, oversized metadata, unsafe version paths, and future-dated metadata fail closed. Operators check or defer an update in `/support`; installation remains an explicit Windows/MSIX action and is unavailable while any payment session is unresolved.

## Safe migration

Before database initialization for a new schema marker, startup:

1. checks SQLite integrity;
2. requires free space of at least twice the current database size plus 256 MiB;
3. creates a SQLite-consistent backup under `%LOCALAPPDATA%\BeansAndBills\POS\backups\pre-migration`;
4. verifies backup integrity;
5. only then permits initialization.

A failure blocks startup with recovery guidance and does not replace the original database. Existing queued restore safety behavior remains unchanged.

### Menu/catalog update impact (2026-09-11)

Bulk option assignment, unique-name validation across archived records, and archive restore/permanent-delete actions do **not** change schema 1, data paths, environment variables, installer properties, restart requirements or backup format. Existing catalog rows remain compatible. Before update, take the normal verified backup; after update, smoke-test `/menu-management`, one product-option assignment and one restart. Rollback to another schema-1-compatible build preserves catalog data, but older builds may not expose the new restore/delete and bulk actions. Do not use an older build to bypass duplicate-name validation or manually delete SQLite rows.

### Custom title-bar update impact (2026-09-19)

The Windows app now vendors `BlazorHybrid.TitleBarKit` as a pinned git submodule and replaces the native caption with a Blazor-rendered title bar while retaining the native resize border. There is **no impact** on schema 1, data paths, environment variables, installer properties, secrets, licence/payment contracts, backup format or restart requirements. Build and release checkouts must run `git submodule update --init --recursive`; the recorded submodule commit is part of the release source. After update, manually verify drag, double-click maximize/restore, minimize/maximize/close, right-click system menu, resize, high contrast and 100%/150%/200% DPI. Rollback to a schema-1-compatible prior build restores the native caption and preserves data. Do not replace the pinned submodule files manually.

### PayOS-only checkout update impact (2026-09-21)

The desktop POS no longer offers manual QR or the local VietQR adapter. Existing non-PayOS QR settings load fail-closed as PayOS with QR and cash+QR disabled; cash and independent-EDC card remain available. Before updating, finish or resolve every Pending/Unknown payment and take a verified backup. After updating, the built-in administrator must save both protected PayOS keys and run an approved low-value transaction before enabling QR. Rolling back can re-expose unsupported manual QR behavior and must not be used to resolve an in-flight PayOS payment; reconcile the original reference first. There is **no schema-version, installer-property, data-path, backup-format, or restart-requirement change**.

## Candidate rehearsal

On a dedicated clean Windows account, run:

```powershell
./scripts/test-windows-upgrade.ps1 `
  -OldPackage D:\releases\previous.msix `
  -NewPackage artifacts\windows-package\package\new.msix `
  -CandidateCommit (git rev-parse HEAD)
```

The release script requires an initially clean dedicated Windows profile; it verifies both signatures and the expected publisher, installs and launches the old package, requires that old app to create its real SQLite/authentication schema, inserts a synthetic administrator sentinel with a random non-reusable credential without deleting or replacing that database, and upgrades in place. The candidate must report runtime readiness only after routing opens the migrated authentication database, create a verified pre-migration backup containing the sentinel, preserve the sentinel and user asset, retain package identity/version, and retain data after uninstall. Its structured evidence records the full candidate commit, machine, user SID, OS, package hashes/signers, runtime/schema readiness, backup path/hash, versions, identity, database integrity, and uninstall retention. `-AllowDestructiveReset` exists only for an explicitly approved disposable local profile and is deliberately not used by the release gate. This evidence is mandatory; without it US-20 and the release gate remain No-Go.

## Rollback and licensing outage

Rollback only to a signed build explicitly compatible with schema 1. Preserve `%LOCALAPPDATA%\BeansAndBills\POS`; do not blindly restore older data after an application rollback. If migration has begun or integrity is uncertain, stop sales and use the verified pre-migration/safety backup procedure.

A license-server outage does not interrupt an active checkout. Cached entitlement continues through its signed offline grace. Trial, last-observed time, cached license, and cached manifest state are protected with Windows DPAPI for the current user; clock rollback, state editing, or deleting only the state file cannot restart or extend trial/grace. Once trial/grace is exhausted, starting a new counter, QR self-order, or waiter bill is blocked while existing carts/bills, support, and backup access remain available.

If `/support` reports that distribution state was changed, deleted, or belongs to another Windows account, do not recreate files manually. Preserve `%LOCALAPPDATA%\BeansAndBills\POS`, export a redacted diagnostic bundle, and escalate for license re-provisioning under the intended Windows account.

## Commercial Platform impact

**Removed 2026-09-11.** The commercial SaaS backend (PostgreSQL schema, OIDC registration and its migration/rollback path) was deleted with the local-first/no-cloud pivot. Desktop update behaviour is therefore unaffected by any commercial component: `src/Pos.Portal.Web` is a standalone website with no external database and no migration path of its own: it is updated by redeploying the site, keeping the same `POS_PORTAL_DATA_DIR` orders file. Its licence orders must be backed up separately from customer backups as described in [LICENSE-PORTAL-HOSTING.md](LICENSE-PORTAL-HOSTING.md). Guidance for dismantling an existing Commercial deployment is in `COMMERCIAL-PLATFORM.md`.
