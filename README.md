# ORKOI POS

Local-first point-of-sale (POS) software for cafés and F&B shops, built on **.NET 11** (`global.json`: `11.0.100`, `Uno.Sdk` `7.0.22`) with **Uno Platform**.

## Repository Structure

- `src/Pos.Core` — Pure domain & business logic (pricing, VAT policy, ESC/POS receipt layout, shifts, LAN contracts, self-update). Zero UI dependencies.
- `src/Pos.Data` — Local SQLite persistence (`sqlite-net-pcl`), schema migrations, backup/restore, and DPAPI secret storage.
- `src/Pos.Uno.Presentation` — MVUX presentation layer (`Uno.Extensions.Reactive`), role-based navigation, embedded LAN server (`Watson` HTTPS), LAN client, and peripheral device services.
- `src/Pos.Uno` — Multi-platform Uno Platform POS application (`ORKOI`, id `com.orkoi.pos`) targeting `net11.0-desktop` (Skia Desktop), `net11.0-windows10.0.19041.0` (Windows), and optional `net11.0-android` (`-p:EnablePosAndroid=true`). Holds XAML pages, shared controls, and design tokens.
- `src/Pos.Portal.Web` — Standalone ASP.NET Core licence & download portal (`net11.0`, plain HTML templates under `Html/*.html` and `wwwroot/portal.css`, decoupled from `Pos.Core`).
- `tests/` — `Pos.Core.Tests`, `Pos.Uno.Tests`, `Pos.Portal.Web.Tests`, and `Pos.E2E.Tests` (UI Automation E2E against the real Skia `Pos.Uno` app).
- `tools/` — Windows setup packager and release/documentation gates (`Pos.WindowsSetup`, `Pos.ReleaseGate`, `Pos.DocumentationGate`, `Pos.UpgradeProbe`).

Business calculations live in `src/Pos.Core` for fast, hardware-free testing, while POS terminals run offline on SQLite with direct ESC/POS thermal printing, cash drawer triggers, and local LAN counter sync.

## Prerequisites & Building from Source

> For the complete 4-configuration matrix (Windows / Android × `Local` / `LanServer` / `LanClient`), CLI arguments, publish steps, and Visual Studio F5 troubleshooting, see [`docs/deployment/RUN-FROM-SOURCE.md`](docs/deployment/RUN-FROM-SOURCE.md).

- Requires **.NET 11 SDK** (`11.0.100` or later per `global.json`) and Desktop/Uno workloads (plus the Android workload when building APKs).
- **No git submodules and no Node.js / Tailwind step**: both the app and portal build directly with `dotnet`.

```bash
# 1. Windows WinAppSDK – Local (default)
dotnet build src/Pos.Uno/Pos.Uno.csproj -f net11.0-windows10.0.19041.0

# 2. Skia Desktop – Local (fast local dev & UI E2E)
dotnet build src/Pos.Uno/Pos.Uno.csproj -f net11.0-desktop

# 3. Build for a specific LAN role (LanServer or LanClient)
dotnet build src/Pos.Uno/Pos.Uno.csproj -f net11.0-desktop -p:PosDeploymentRole=LanServer
dotnet build src/Pos.Uno/Pos.Uno.csproj -f net11.0-desktop -p:PosDeploymentRole=LanClient

# 4. Android APK (delete src/Pos.Uno/obj first if switching from Windows builds)
dotnet build src/Pos.Uno/Pos.Uno.csproj -f net11.0-android -p:EnablePosAndroid=true

# 5. Run the local licence & download portal
dotnet run --project src/Pos.Portal.Web/Pos.Portal.Web.csproj
```

Valid `PosDeploymentRole` values are `Local` (default), `LanServer` (`--lan-listen=<IP>`), and `LanClient` (pair via the **Kết nối máy chủ LAN** UI or pass `--lan-server=... --lan-cert-sha256=...`).

## Testing

```bash
dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj
dotnet test tests/Pos.Portal.Web.Tests/Pos.Portal.Web.Tests.csproj
dotnet test tests/Pos.Uno.Tests/Pos.Uno.Tests.csproj
```

- For real-app Uno E2E runs (`tests/Pos.E2E.Tests`, controlled by `POS_RUN_UNO_E2E=1` and `POS_UNO_DLL_PATH`), see the out-of-workspace harness instructions and test status in [`docs/testing/UNO-E2E-STATUS.md`](docs/testing/UNO-E2E-STATUS.md).

## UI & Assets

- Shared controls: [`src/Pos.Uno/Controls/`](src/Pos.Uno/Controls/) (`PosPageHeader`, `PosField`, `PosAlert`, etc.).
- Flat design tokens (terracotta / cream palette and compact typography): [`src/Pos.Uno/Styles/BrandTokens.xaml`](src/Pos.Uno/Styles/BrandTokens.xaml) and [`src/Pos.Uno/Styles/CompactControls.xaml`](src/Pos.Uno/Styles/CompactControls.xaml).
- Sample menu thumbnails: [`src/Pos.Uno/Assets/img/products/`](src/Pos.Uno/Assets/img/products/) (configured via `Product.Image`).

## Documentation

- Documentation index: [`docs/README.md`](docs/README.md)
- Configuration & environment variables: [`docs/deployment/CONFIGURATION.md`](docs/deployment/CONFIGURATION.md)
- Windows install & ESC/POS printer setup: [`docs/deployment/INSTALL-WINDOWS.md`](docs/deployment/INSTALL-WINDOWS.md), [`docs/deployment/PRINTER-SETUP-WINDOWS.md`](docs/deployment/PRINTER-SETUP-WINDOWS.md)
- GitHub Pages download mirror & release publishing: [`docs/deployment/GITHUB-PAGES.md`](docs/deployment/GITHUB-PAGES.md)

## License & Agent Tooling

- License: [`LICENSE`](LICENSE) (Proprietary Software License — ORKOI POS).
- `.agents/` and `.claude/skills/` are gitignored; pinned agent skills are listed in [`skills-lock.json`](skills-lock.json).
