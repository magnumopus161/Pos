# Visible Windows MAUI E2E tests

These NUnit/Appium tests launch the real unpackaged `Pos.App.exe`, create an isolated SQLite database, and operate the visible MAUI `BlazorWebView` through Windows UI Automation. They do not replace the fast bUnit tests.

## One-time setup

1. Enable **Windows Developer Mode**.
2. Install Appium and its Windows driver:

   ```powershell
   npm install -g appium
   appium driver install windows
   ```

3. Install Microsoft **WinAppDriver 1.2.1** as Administrator from:
   `https://github.com/microsoft/WinAppDriver/releases/download/v1.2.1/WindowsApplicationDriver_1.2.1.msi`

   The runner also accepts a non-admin administrative-image extraction at:
   `%LOCALAPPDATA%\WinAppDriver\Windows Application Driver\WinAppDriver.exe`.

## Watch the tests

From the repository root:

```powershell
.\scripts\run-e2e.ps1
```

Slow the actions down to make every click easier to follow:

```powershell
.\scripts\run-e2e.ps1 -StepDelayMs 1500
```

Run one feature:

```powershell
.\scripts\run-e2e.ps1 -Filter "FullyQualifiedName~Menu_option_group"
.\scripts\run-e2e.ps1 -Filter "FullyQualifiedName~Sales_card"
.\scripts\run-e2e.ps1 -Filter "FullyQualifiedName~History_date"
```

Each test gets a fresh temporary database and removes it afterward. A screenshot is written to the test output `screenshots` directory when a test fails. The app only honors the `--e2e-data` database override in Debug builds.
