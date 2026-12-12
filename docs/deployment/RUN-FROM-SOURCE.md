# Build and run from source (Windows / Android, LanServer / LanClient / Local)

Owner: Development · Applies to app 1.0.0, schema 1 · Last verified 2026-12-12 on Windows 11, .NET SDK 10.0.403,
Uno.Sdk 7.0.22

All four configurations come from **one source tree**, `src/Pos.Uno` (Uno Platform). There is no separate Client or
Server project: the role and the platform are chosen by **MSBuild parameters at build time** and are then fixed inside
the produced binary.

## Prerequisites

1. **.NET SDK 10** (`global.json` asks for `10.0.300` and allows a later feature band):

   ```powershell
   dotnet --list-sdks   # 10.0.3xx or 10.0.4xx
   ```

2. **No submodules and no Node.js.** Since 2026-12-12 `vendor/Unpoly.Blazor.Shadcn` is gone, the POS uses only XAML plus
   XAML resource dictionaries, and the licence portal is plain HTML with `portal.css`. There is no Tailwind step and no
   `npm ci`, and `git submodule update` is not needed.
3. **Visual Studio** with the ".NET desktop development" workload (and ".NET Multi-platform App UI development" when you
   build Android). VS 18.x (2026) is required because the project targets .NET 11. Android additionally needs
   `dotnet workload install android` and an Android SDK.

## The four build configurations

| # | Platform | Role | Parameters |
|---|---|---|---|
| 1 | Windows | Local (single counter, local SQLite, LAN listener off) | *(default)* |
| 2 | Windows | LanServer | `-p:PosDeploymentRole=LanServer` |
| 3 | Windows | LanClient | `-p:PosDeploymentRole=LanClient` |
| 4 | Android | Local / LanServer / LanClient | `-p:EnablePosAndroid=true` plus `-p:PosDeploymentRole=…` |

```bash
# 1. Windows – Local (default)
dotnet build src/Pos.Uno/Pos.Uno.csproj -f net11.0-windows10.0.19041.0

# 2. Windows – LanServer
dotnet build src/Pos.Uno/Pos.Uno.csproj -f net11.0-windows10.0.19041.0 -p:PosDeploymentRole=LanServer

# 3. Windows – LanClient
dotnet build src/Pos.Uno/Pos.Uno.csproj -f net11.0-windows10.0.19041.0 -p:PosDeploymentRole=LanClient

# 4. Android – example LanServer (Debug, embedded assemblies, runs on a device or emulator)
rm -rf src/Pos.Uno/obj   # required after a Windows build or test run; see the obj trap below
dotnet build src/Pos.Uno/Pos.Uno.csproj -f net11.0-android -c Debug -p:EnablePosAndroid=true \
  -p:PosDeploymentRole=LanServer -p:RuntimeIdentifier=android-x64 -p:EmbedAssembliesIntoApk=true
```

Valid `PosDeploymentRole` values are `Local` (default), `LanServer` and `LanClient`; anything else makes the build **fail on
purpose**, because the role is baked into the binary and cannot change at runtime.

### Confirmed traps before interleaving Windows and Android builds

- **Delete `src/Pos.Uno/obj` before an Android build** if a Windows build or test ran first. Shared build state causes
  collisions such as `ApplyCompressionNegotiation`, `blazor.modules.json` or "No file exists for the asset …".
- **Do not run a Windows build/test and an Android build in parallel** in the same project; the cause is the same.
- Changing `PosDeploymentRole` needs a clean build (`--no-incremental` or a deleted `obj`); incremental output is not
  reusable across roles.

## Running the app after a build

- **Windows:** always run a **complete publish directory**, never a copied `bin/Debug` folder. Debug publish:

  ```powershell
  dotnet publish src/Pos.Uno/Pos.Uno.csproj -f net11.0-windows10.0.19041.0 -c Debug `
    -p:PosDeploymentRole=Local -o <new-publish-directory>
  ```

  Then start `Pos.Uno.exe` from that directory. A Release publish uses `dotnet publish -c Release`, and
  `scripts/build-windows-package.ps1` covers a signed MSIX.
- **Android:** `adb install --no-incremental <file.apk>`. LanServer and LanClient **share the package id**
  `com.beansandbills.pos`, so one device holds one role; switching roles means uninstalling (which deletes app data) or
  signing with the same keystore.

### Start-up arguments per role

| Role | Requirement at start-up |
|---|---|
| Local | No extra arguments. |
| LanServer | `--lan-listen=<literal private IP>` (for example `--lan-listen=192.168.1.20`). Missing or invalid means the LAN listener is refused and no endpoint/pin is published. Optional `--lan-port=<1024..65535>` (default 8443). |
| LanClient | Pair the device through the UI (**Kết nối máy chủ LAN**), or pass a one-off `--lan-server=https://<server-ip>:<port>` **and** `--lan-cert-sha256=<64-hex>`. |

Changing the build role, the listen IP or the Client configuration always needs an app restart. Full key reference:
[`CONFIGURATION.md`](CONFIGURATION.md).

## Launching from Visual Studio

A launch fault recorded on 2026-10-06 (`0xc000027b`, faulting module `Microsoft.UI.Xaml.dll 3.1.7.0`) did **not** recur
after the build tree was restored and rebuilt, so the cause was stale `obj`/asset state, **not** a missing runtime —
WebView2 154.x and Windows App Runtime 1.7 were already installed and matched the loaded DLL.

If the app still fails to start, work through this order:

1. Check **Debug → Properties → Application arguments** for the role (LanServer needs `--lan-listen=<IP>`, LanClient needs
   `--lan-server` plus `--lan-cert-sha256` or UI pairing; Local needs nothing).
2. Clear build state and rebuild: `Remove-Item src\Pos.Uno\obj -Recurse -Force`, `dotnet restore`, then
   `dotnet build src/Pos.Uno/Pos.Uno.csproj -f net11.0-windows10.0.19041.0 -c Debug`.
3. Run the freshly built executable directly, and the publish directory as well. If both stay alive for 60 seconds, the
   fault is in the Visual Studio launch profile, not the product.
4. Close VS, delete `.vs/`, reopen the solution and select the Windows debug target.
5. If `0xc000027b` persists, attach the newest Event Log Application ID 1000 entry (with its Report Id) to the ticket.
   Do not conclude "the runtime must be installed" while the installed runtime matches the loaded DLL.

The criterion for "fixed" is: the executable or F5 session for that role stays alive for **at least 60 seconds** with no
new `Pos.Uno.exe` event 1000.

### Low-integrity workspace warning

If the executable inherits `Mandatory Label\Low Mandatory Level` from the build workspace, Windows may run the POS at low
integrity. The normal database at `%LOCALAPPDATA%\BeansAndBills\POS` then cannot be written: the recorded symptom is
`UnauthorizedAccessException` in `LocalDatabaseAuthorityLease.Acquire` while opening `POS.authority.lock`, followed by a
WinUI exit with `0xc000027b`. A run with `--e2e-data` inside the same workspace can still start, which is **not** evidence
that the normal data path works.

Check the label with `icacls <path-to-Pos.Uno.exe>`. Do not delete the lock file, reset the profile, lower the data
directory's label or grant extra rights by guesswork. The verified workaround is to publish the complete app into a **new
directory outside the workspace** (for example `%LOCALAPPDATA%\BeansAndBills\DevApp-<build-id>`), so the copy inherits
normal rights, then run it there. Keep the POS profile untouched and never copy shop data into a build directory. This is
a developer-machine workaround, not a schema or product change.

## Related documents

- CI and Firebase: [`CI-BUILDS.md`](CI-BUILDS.md)
- Full build/runtime key reference: [`CONFIGURATION.md`](CONFIGURATION.md)
- Installing a packaged UAT build: [`INSTALL-WINDOWS.md`](INSTALL-WINDOWS.md)
- Real-app E2E: [`../testing/UNO-E2E-STATUS.md`](../testing/UNO-E2E-STATUS.md)
