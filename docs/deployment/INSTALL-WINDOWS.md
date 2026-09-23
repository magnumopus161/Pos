# Windows installation

**Product identity:** `BeansAndBills.POS` · **Publisher:** `CN=Beans and Bills` · **Schema:** 1 · **Owner:** Deployment · **Last reviewed:** 2026-09-20

## BR date/import and shared Calendar callback update — 2026-09-23

Owner: Deployment; current development build, schema unchanged. Deploy matching POS app and updated Unpoly component library assemblies together, then restart the app; do not mix old/new Calendar component builds on rollback. File import now continues after an oversized file and displays original filenames. No new environment variable, installer property, secret-store field, data path, permission, migration, backup format, unattended option or uninstall-data behavior. Keep a verified backup/preflight, verify a cross-month branch export and one date picker on another route after update/rollback; independent two-branch clean-profile rehearsal and OS DPI/NVDA sign-off remain NOT RUN.

## Manager override M4 update review — 2026-09-22

Owner: Deployment; current development build, schema unchanged. Price and negative-stock exceptions now require the relevant manager role claim (or one-time manager credentials for a cashier request). No new environment variable, installer property, secret-store field, data path, migration, or unattended option; changing a role requires re-login, while installing the updated app requires the usual restart. Match the app assemblies when updating or rolling back, verify a synthetic cashier/manager approval against order and audit after deployment, and retain a verified backup. **Rollback to a pre-M4 build restores its older direct-permission flow**; do not permit trading under that build until its override policy has been assessed. Uninstall data retention and product identity are unchanged; independent clean-machine deployment and approval remain NOT RUN.

## Offline branch pack M6 update review — 2026-09-22

Owner: Deployment; current development build, schema unchanged. Branch export now writes a temporary file and moves it into place only after a complete write; aggregation requires organization identity and rejects cross-organization or overlapping same-branch periods. No environment variable, installer property, secret, permission, data path, migration or restart requirement was added. Preserve `.posreport` files during update/rollback; SHA-256 detects changed content but is not a digital signature. Run the independent two-profile file-transfer rehearsal before production use.

## Recipe/costing M3 update review — 2026-09-22

Owner: Deployment; current development build, schema unchanged. The recipe/costing hardening changes sale validation and gross-margin interpretation only; it adds no environment variable, installer property, secret, permission, data path, migration or restart requirement. Update/rollback uses the normal verified-backup procedure and must deploy matching app assemblies. Before reopening sales, verify one synthetic recipe sale and one correction against the retained inventory ledger. Rollback preserves existing movements/snapshots but must not be used to bypass an inactive-ingredient or missing-cost warning.

## Cloud-folder backup UI review — 2026-09-15

The updated backup screen can detect an installed OneDrive or Google Drive Desktop folder, but the provider application remains a customer-managed prerequisite. Install/sign in to that client before configuring cloud-folder backup and verify one `.bbbackup` on the provider website. This UI-only change adds no database migration, OAuth secret, app-owned cloud endpoint, product identity, unattended option or restart requirement. Preserve the existing database and backup destination during update/rollback; rollback can still use the persisted path as a normal folder.

## QR UI update review — 2026-09-14

Owner: Deployment; current development build, schema unchanged. Install/update the assembly and bundled `wwwroot` assets as one version, then restart POS. Preserve the normal backup/preflight procedure; this UI refactor introduces no migration or new permissions/data paths. No impact on product identity, unattended options or uninstall data retention. Rollback must restore the matching assembly/assets; no schema downgrade is introduced by this UI change. Clean-machine deployment rehearsal remains not run. See [US-13](../testing/features/US-13-TABLE-QR-SELF-ORDER.md).

## Release artifact

Build only on the dedicated Windows release runner:

```powershell
$env:POS_SIGNING_CERTIFICATE_PATH = 'D:\release-secrets\beans-and-bills.pfx'
$env:POS_SIGNING_CERTIFICATE_PASSWORD = '<from secret store>'
./scripts/build-windows-package.ps1 -Version 1.0.0 -Build 1 -Channel Stable
```

The script fails if the PFX is missing, outside its validity window, lacks a code-signing private key, has the wrong publisher subject, or the emitted MSIX signature is invalid. Distribute the MSIX together with `package-evidence.json` and `SHA256SUMS.txt`. Never place the PFX or password in the repository, logs, tickets, or command-line arguments.

The release gate also requires a separate ECDSA P-256 update-signing PFX through `POS_UPDATE_SIGNING_CERTIFICATE_PATH` and `POS_UPDATE_SIGNING_CERTIFICATE_PASSWORD`, plus the candidate's final HTTPS package URI. `scripts/build-signed-update-manifest.ps1` emits the signed pilot/stable envelope consumed by the app; the update-signing private key must remain separate from the public verifier certificate deployed as `POS_UPDATE_PUBLIC_KEY_PEM`. The gate compares that certificate with the signing PFX before accepting the manifest artifact.

Before installation, compare the SHA-256 checksum and confirm Windows reports the expected publisher. The in-app downloader independently requires both the signed-manifest checksum and Windows trust verification of an MSIX/MSIXBundle whose signed manifest publisher is exactly `CN=Beans and Bills`. Install only the approved pilot/stable candidate. The target is Windows x64 with supported WebView2; use a standard user profile with write access to `%LOCALAPPDATA%\BeansAndBills\POS`, at least twice the existing database size plus 256 MiB free for migration, and approved private-LAN firewall rules only for enabled QR/waiter endpoints. Silent/unattended installation is **not documented as supported**; use interactive MSIX installation.

## Data retention

Production data uses `%LOCALAPPDATA%\BeansAndBills\POS`, independent of package versions. On first packaged launch, legacy MAUI app-data files are copied with SHA-256 verification; source files are not deleted. Upgrade and default MSIX uninstall preserve this directory. Explicit deletion of shop data requires a verified backup and owner approval.

For a fresh shop, launch the app, create the administrator, configure payment/devices, run a synthetic test shift and paid order, verify receipt/report, then create and validate a backup. Complete [GO-LIVE-CHECKLIST.md](GO-LIVE-CHECKLIST.md). If startup reports a blocked migration, do not retry installation repeatedly: preserve the data directory and logs, restore the latest verified backup or escalate with a redacted diagnostic bundle.

Default MSIX uninstall leaves business data in the stable directory. Deleting shop data is a separate destructive action requiring a verified backup, shop-owner approval, explicit path review and post-delete confirmation. Installer/update has no automatic firewall opening; apply only reviewed private-LAN rules documented in [CONFIGURATION.md](CONFIGURATION.md). Mobile waiter is available automatically on trusted private-LAN HTTP; there is no operator-facing switch or certificate prerequisite. Restrict its port to the shop LAN and use **Thu hồi** when a paired device is no longer used.

## Reset a UAT installation to first run

For a test machine only, the fastest safe reset is:

```powershell
./scripts/reset-pos-local-profile.ps1
```

The script stops `Pos.App`, archives `%LOCALAPPDATA%\BeansAndBills\POS` under `%LOCALAPPDATA%\BeansAndBills\ResetArchives\POS-<timestamp>`, creates a clean profile, and preserves the signed licence/trial state so reset cannot be used to restart entitlement. Relaunch Beans & Bills POS and verify that `/setup` appears. After creating the first administrator, login and opening a shift lead to the resumable `/store-setup` wizard; **Vào bán hàng** must remain available, and reopening the wizard after restart must retain its step. No environment variable or installer property was added for this local SQLite state. The archive includes the prior database, assets, local configuration and potentially customer data; protect it like a backup, validate the new setup, then retain or delete it only under the shop's approved data-retention process. Use `-WhatIf` to preview. Do not run this on a live shop machine without a verified backup, owner approval and an agreed rollback path.

This utility does not uninstall/reinstall MSIX, change schema, remove licence state, or alter machine environment variables. Rollback is to stop the app, move the fresh profile aside and restore the archived directory unchanged.

## License provisioning

The license issuer supplies an ECDSA-P256 signed `.bblicense` JSON file. Configure only its public verification key through `POS_LICENSE_PUBLIC_KEY_PEM`; private signing material remains with the issuer. An authorized operator imports the file at **Hỗ trợ & chẩn đoán**. A new installation has a 30-day local trial; a validated license can allow up to its signed offline-grace period (maximum 90 days).
