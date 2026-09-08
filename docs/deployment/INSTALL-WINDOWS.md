# Windows installation

**Applies to:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Deployment · **Last reviewed:** 2026-09-07

Prerequisites: supported Windows architecture, .NET/Windows App SDK dependencies packaged by the release, current WebView2, writable per-user app-data directory, and sufficient disk for database, previews, support logs and backups. Verify publisher signature, product/version identity and artifact checksum before installation.

Install using the approved signed release procedure; unattended installation is not currently documented or supported. On first run create the administrator, configure shop/payment/devices, open a test shift, run the go-live checklist and validate a backup. Approve only required device TCP ports; never commit private endpoints.

US-21 adds `<app-data>/logs/support` with at most five 256 KiB rotated files and no database migration. Uninstall data-retention behavior depends on the signed installer and must be confirmed in release UAT; do not promise deletion. Back up before uninstalling and obtain explicit approval before removing app data.
