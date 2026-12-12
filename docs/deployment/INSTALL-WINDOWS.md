# Windows installation

**Applies to:** app version 1.0.0 · **Schema:** 1 · **Owner:** Deployment · **Last reviewed:** 2026-12-12

This page covers installing the Windows POS, the data it keeps, how to reset a test machine, and which distribution
channel is decided versus implemented. Dated review notes for individual changes live in
[`MEMORY.md`](../../MEMORY.md); this page states only the current behaviour.

## What ships today

| Item | Status |
|---|---|
| Target | Windows x64, package type **unpackaged** (`WindowsPackageType=None`, self-contained Windows App SDK) |
| Build | `dotnet publish src/Pos.Uno/Pos.Uno.csproj -c Release -f net11.0-windows10.0.19041.0 -p:PosDeploymentRole=<Local\|LanServer\|LanClient>` (or `scripts/build-portal-releases.ps1`) |
| 1-click installer | `tools/Pos.WindowsSetup` wraps the published `.zip` into an unsigned per-user `.exe` installing to `%LOCALAPPDATA%\Programs\ORKOI POS*` without UAC; hosted on the portal `/download` page |
| Output | `Pos.Uno.exe` plus `Pos.Core.dll`, `Pos.Data.dll`, `Pos.Uno.Presentation.dll` and native dependencies |
| Signed MSIX / Microsoft Store package | **Decision only, not implemented.** No Partner Center identity has been reserved, no Store package has been built, submitted or installed |
| Android APK | Buildable only with `-p:EnablePosAndroid=true`; CI publishes it, see [`CI-BUILDS.md`](CI-BUILDS.md) |

The LAN role is fixed at build time. A `LanServer` build hosts the local database and the HTTPS LAN listener; a
`LanClient` build keeps the same UI and sales flow but talks to a Server over the pinned certificate. There is no
runtime switch that turns one role into the other.

## Requirements

- Windows 11 (or Windows 10 2004+) x64, with WebView2 runtime where a web surface is used.
- A normal user profile with write access to `%LOCALAPPDATA%\BeansAndBills\POS`, and free space of at least twice the
  database size plus 256 MiB for a migration.
- Interactive installation. Silent/unattended installation is **not supported**.
- Private-LAN firewall rules only for the endpoints actually enabled (LAN listener, self-order, waiter). The installer
  never opens a firewall port.

## Install or update

1. Stop the running app (same Windows user).
2. Back up: **Sao lưu dữ liệu** → create a `.bbbackup`, and verify it before continuing.
3. Replace the whole published folder with the new build — binaries **and** assets together. Mixing an old binary with
   new assets is unsupported.
4. Start `Pos.Uno.exe`. The app keeps using the existing data directory, so orders, settings and users survive.
5. Verify one cash sale, one receipt, one shift close and the report totals.

Updating a `LanServer`/`LanClient` pair means updating **both** sides to matching builds; reconcile any unresolved Client
recovery intent before rolling back.

## Data locations and retention

| Path | Contents |
|---|---|
| `%LOCALAPPDATA%\BeansAndBills\POS` | `pos.db3`, receipt preview files, logs, diagnostic bundles, branch-report exports |
| `%LOCALAPPDATA%\BeansAndBills\POS\receipts` | Files written by the `FilePreview` receipt adapter |
| `%LOCALAPPDATA%\BeansAndBills\Portal` | Licence portal data (separate process, order-only data) |

Uninstalling or deleting the app folder does **not** remove `%LOCALAPPDATA%\BeansAndBills\POS`; deleting shop data is a
separate destructive action that needs a verified backup, the shop owner's approval and a reviewed path. Rolling back is
"stop the app, restore the previous folder and data directory" — schema downgrades are not supported, so a backup written
by a newer build must not be restored into an older one.

## Fresh shop go-live

1. Start the app, complete `/setup` with the first administrator.
2. Sign in, open a shift, and configure payment, printer and the optional features you sell.
3. Run one synthetic shift: menu item → cart → cash sale → receipt → report.
4. Create a `.bbbackup` and validate it on the same machine.
5. Complete [`GO-LIVE-CHECKLIST.md`](GO-LIVE-CHECKLIST.md).

A blocked migration is not fixed by reinstalling repeatedly: preserve the data directory and logs, restore the latest
verified backup, or escalate with a redacted diagnostic bundle (see [`../support/DIAGNOSTIC-BUNDLE.md`](../support/DIAGNOSTIC-BUNDLE.md)).

## Reset a UAT installation to first run

On a test machine only:

```powershell
./scripts/reset-pos-local-profile.ps1
```

The script stops the running POS process, archives `%LOCALAPPDATA%\BeansAndBills\POS` under
`%LOCALAPPDATA%\BeansAndBills\ResetArchives\POS-<timestamp>`, creates a clean profile, and leaves any imported licence
file in place so a reset cannot be used to restart entitlement. Use `-WhatIf` first. The archive contains the previous
database and potentially customer data: treat it like a backup and delete it only under the shop's data-retention rules.

Rollback from a reset: stop the app, move the fresh profile aside, restore the archived directory unchanged.

## Licence file

Licences are ECDSA-P256 signed JSON (`.bblicense`). Only the **public** verification key is deployed, through
`POS_LICENSE_PUBLIC_KEY_PEM`; signing material stays with the issuer. An authorised operator imports the file on the
**Kiểm tra thiết bị** page. As of 2026-10-27 a licence is verified and displayed but **does not gate** sales, modules or
routes (see [`CONFIGURATION.md`](CONFIGURATION.md)).

## Distribution channel decision (not implemented)

The intended customer channel is a **Microsoft Store MSIX**, which avoids buying a separate CA code-signing certificate.
Nothing of that plan is built: there is no Partner Center account, product identity, submission or installed Store
package, and the current manifest identity (`BeansAndBills.POS`, publisher `CN=Beans and Bills`) is a development
identity.

Before a Store submission:

1. Reserve the app name and record the assigned `Name`, `Publisher` and `PublisherDisplayName` in the release handoff
   (never passwords or tokens).
2. Reconcile `Package.appxmanifest`, project properties, the runtime publisher/version check, release scripts and the
   update channel with the assigned identity. A different `Name`/`Publisher` makes the Store app a **separate package**,
   not an in-place update, so plan the data move through a verified backup.
3. Add and test a Store build/release gate; the current `scripts/build-windows-package.ps1` is a direct-signing path, and
   the built-in signed-manifest HTTPS updater expects an independently trusted MSIX with publisher
   `CN=Beans and Bills`.
4. Install the Store-delivered candidate on independent clean profiles and record identity, first-run licence import,
   sales, backup/restore, update, rollback and uninstall retention evidence under US-20 and US-22.

Direct distribution (self-managed MSIX with an OV code-signing certificate) remains a **non-selected** option. If it is
chosen later it needs its own signing key custody, timestamping, publisher identity migration and test gates; the
existing `POS_SIGNING_CERTIFICATE_PATH` / `POS_SIGNING_CERTIFICATE_PASSWORD` variables and the PFX checks in
`build-windows-package.ps1` are the starting point, not a proven production path. Never place a certificate or its
password in the repository, a log, a ticket or a command line.
