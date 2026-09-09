# Windows installation

**Product identity:** `BeansAndBills.POS` · **Publisher:** `CN=Beans and Bills` · **Schema:** 1 · **Owner:** Deployment · **Last reviewed:** 2026-09-09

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

Default MSIX uninstall leaves business data in the stable directory. Deleting shop data is a separate destructive action requiring a verified backup, shop-owner approval, explicit path review and post-delete confirmation. Installer/update has no automatic firewall opening; apply only reviewed private-LAN rules documented in [CONFIGURATION.md](CONFIGURATION.md).

## License provisioning

The license issuer supplies an ECDSA-P256 signed `.bblicense` JSON file. Configure only its public verification key through `POS_LICENSE_PUBLIC_KEY_PEM`; private signing material remains with the issuer. An authorized operator imports the file at **Hỗ trợ & chẩn đoán**. A new installation has a 30-day local trial; a validated license can allow up to its signed offline-grace period (maximum 90 days).
