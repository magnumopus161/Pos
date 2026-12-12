# Standalone offline Android register — execution plan

**Status:** planned, **not supported for selling** · **Owner:** Product, Engineering, Security, QA, Deployment · **Updated:**
2026-12-12 · **Today's reality:** Android builds exist only for the LAN roles (see below), never as a standalone register

## What already exists on Android

- `src/Pos.Uno/Pos.Uno.csproj` targets `net10.0-windows10.0.19041.0` by default and adds `net10.0-android` only with
  `-p:EnablePosAndroid=true`; `PosDeploymentRole` accepts only `Local`, `LanServer` or `LanClient`.
- Builds published so far are LAN roles: a LanServer and a LanClient APK under the package id `com.beansandbills.pos`, uploaded
  by the GitHub workflow to Firebase App Distribution (tester groups `pos-server`/`pos-client`). The GitHub Actions account
  budget currently blocks those jobs, and no CI Android run has succeeded since the repoint to `src/Pos.Uno`.
- Because both roles share one package id, switching roles on a device requires a reinstall (which deletes app data) or signing
  both builds with the same keystore.
- There is no commercial APK, no Android licence issuance, no Android PayOS confirmation, and no physical Android acceptance for
  a standalone register.

## Product goal

A **single Android phone or tablet** with no Windows machine and no LAN server, keeping its SQLite data and cart on the device:
offline sign-in, open shift, order entry, **cash** settlement, basic reports and a controlled local backup. PayOS creation and
status checks happen only when a connection exists. A bank VietQR speaker is never treated as payment evidence. Target outdoor
sellers and small eateries first; cafés after real label/print testing.

**Architecture decision:** a standalone Android register, **not** the Windows LAN waiter/guest surface. An Android device does not
sync bills with the Windows machine; each device has its own local database. Two registers selling simultaneously, or a shift
handover between devices, needs its own design and tests to avoid duplicate writes, lost bills or double payment. Never promise
offline PayOS QR: without the network it cannot be verified, so no QR sale may be stored as paid. Android 10 (API 29) is a
starting test target, not a final support commitment; confirm real devices and patch lifetime before fixing minSdk and price.

## Workstreams and gates

| Priority / owner | Work | Done when |
| --- | --- | --- |
| P0 — Engineering: build and UI host | Keep the Windows-only window frame/title bar out of the Android root while preserving routing, fonts, assets and the shared shell. Add the Android target through a build path that cannot break the Windows MSIX/Release build; verify project references, Android SDK/workload/Java. | `dotnet build -f net10.0-android` and the Windows build both succeed from a clean checkout; the app opens on a small phone and a tablet with no crash/black screen after cold start, rotation or background return; CI signs **only** with a dedicated UAT keystore. |
| P0 — Security/Data: local storage | Move Android data paths to app-private storage; make migration/backup/restore platform-correct. Replace the Windows DPAPI abstraction for state/licence with Android Keystore plus authenticated encryption, with no plaintext fallback and no private-key export; handle clear-data, reinstall, lost/changed device and a clock set backwards. Protect the PayOS credential or **disable QR configuration** until an Android secret store is verified; licence signing keys stay server-side only. | A valid licence can be created/read/restored; tampering, an old restore or a copy to another device is refused safely; reinstall/copy does not reset a trial when policy forbids it; a lost key has a documented data-recovery path, never silent deletion. |
| P0 — Product/Security: licence and authorization | Decide Android device identity, device/branch counts and re-issue after a phone replacement; check subscription rights at route **and** write/background service before any pilot; trial/offline grace/expiry must not block export or backup. Separate the Windows MSIX update path from the Android APK/Play path; never call `WinVerifyTrust` on Android. | A signed Android licence survives a native restart; expiry/downgrade and opening data on another device are refused correctly by E2E; a restore or device duplication cannot bypass it. A pending payment is still reconciled with the same reference once the network returns, with no second order. |
| P0 — QA/Engineering: offline selling | One-handed operation, item/size/topping targets, 320/360/390/600/800 dp screens; tables/service modes where needed, cart autosave, open/close shift, cash, history and reports. Handle OS kill, battery loss, storage full, timezone and clock errors, network flips and double taps. | 100 synthetic orders offline on a mid-range device; no order/money/cart/shift lost or duplicated after kill/restart; correct amounts on phone and tablet, keyboard/zoom/TalkBack, sunlight legibility; test in sun, low battery and with gloves when that is the use case. |
| P1 — Payment: online QR | Verify an Android secure store, signed PayOS request intent/reconciliation, background/callback/network loss and HTTPS/certificate handling; staff must never mark PayOS paid from a screenshot or a speaker. Bank VietQR/speaker stays outside the app until a verified API and per-order reference reconciliation exist. | Merchant sandbox plus one approved low-value real transaction, network loss before and after payment, restart; exactly one paid order per reference; the feature stays off until real-provider evidence exists. |
| P1 — Devices and backup | Choose genuinely supported Android models (OS version, RAM, storage, battery, brightness, water/sand protection) and a Bluetooth/USB/Wi-Fi printer only with certified drivers; share backups through Storage Access Framework with import/export documentation that does not grant full storage access. | Correct receipt/label printing on the real SKU, out-of-paper and disconnect/retry without a second paid order; checksummed backup restored on another device with valid rights; data outside directories other apps can read. |
| P1 — Deployment/Support/Legal | Choose Play Store or managed signed APK, app identity/keystore held by the owner, upgrade/rollback and schema-migration policy, Android Auto Backup/Play Data Safety and network-permission statements, device reset/loss procedure, contract/warranty/support channel. | CI release build with signature checks, version identity, old→new update on a clean device, install failure handling, uninstall/reinstall and data retention, pre-upgrade backup and a recovery rehearsal by a non-author; staff and owner update documentation ship together. |

## Pilot order

1. An **unreleased** Android candidate with a cash-selling UI, local data and a safe licence/trial. Never grant temporary rights in
   plaintext or self-declare an "offline POS".
2. Test two mainstream phones and one tablet on the chosen Android level: 360/390 dp phone and tablet, 24 hours offline,
   kill/restart, 100 sample orders, SQLite/schema/backup/restore, permissions/TalkBack, no Windows machine involved.
3. A supervised pilot at **one outdoor location and one small eatery**, cash first; the operator signs off the paper-fallback
   process. Add PayOS/printing only with separate evidence.
4. Fix price, device limits and contract, documentation/training/support, then a signed release, distribution and independent
   rehearsal — only then replace the "Android not supported" copy on the portal. Every affected manual `PASS` becomes
   `RETEST REQUIRED`.

**No immediate impact:** approving this plan changes no `TargetFrameworks`, configuration, installer, schema, app identity,
secret, price, licence or portal checkout. When Android coding starts, update
[CONFIGURATION](../deployment/CONFIGURATION.md), the Android install/update/backup guides, the runbook, the operator guide, the
feature matrix, manual UAT and `MEMORY.md` in the same change, and never ship an Android binary with a broken DPAPI path or no
licence protection. Windows remains the current product.
