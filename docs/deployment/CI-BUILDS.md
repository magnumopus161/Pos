# CI builds — Windows and Android, Server and Client

Owner: Development / Release engineering. Workflow: [build.yml](../../.github/workflows/build.yml). Applies to app version 1.0.0, schema 1. Last verified 2026-10-04: GitHub run #3 of this workflow succeeded for all four jobs and uploaded the four artifacts (Android ~104 MB, Windows ~86 MB each). Android APKs from that run were not installed or run on a device.

## Blocker: GitHub Actions budget (2026-12-12)

Every run since at least push `3b83bd0` fails in about two seconds with **"The job was not started because an Actions
budget is preventing further use."** — the account's included Actions minutes/spending limit for this private repository
are exhausted, so no job (Windows, Android or Firebase) ever starts. This is billing, not workflow code: raise the
spending limit or make more minutes available in **Settings → Billing**, then re-run. Until then the local path below is
the only way to get an APK to testers.

The public download mirror is served from GitHub Pages instead of Actions: see
[GITHUB-PAGES.md](GITHUB-PAGES.md) for the publish recipe (branch source, no minutes).

## Manual path: distribute from a developer machine

```powershell
dotnet workload install android
dotnet publish src/Pos.Uno/Pos.Uno.csproj -c Release -f net11.0-android `
  -p:EnablePosAndroid=true -p:AndroidPackageFormat=apk `
  -p:PosDeploymentRole=LanClient -p:ApplicationDisplayVersion=1.0.0 -p:ApplicationVersion=<code> `
  -o artifacts/android-LanClient
npm install -g firebase-tools
$env:GOOGLE_APPLICATION_CREDENTIALS = 'C:\path	o\service-account.json'   # Firebase App Distribution Admin
firebase appdistribution:distribute "artifacts/android-LanClient/com.orkoi.pos-Signed.apk" `
  --app "1:<project-number>:android:<hash>" --groups pos-client --release-notes "run <code> (<sha>)"
```

Use `--groups pos-server` for the Server role. `AndroidPackageFormat=apk` is required; a Release publish without it
produces an AAB. The machine needs the `android` workload plus an Android SDK (roughly 12-15 GB of free disk).

## What it does

Every `git push` (any branch or tag) and every manual run starts four package builds in parallel on GitHub-hosted `windows-latest` runners:

| Artifact (14 days) | Role | Format | Notes |
|---|---|---|---|
| `pos-windows-LanServer-<run>` | `PosDeploymentRole=LanServer` | `.zip` of an unpackaged Release publish + `.sha256` | Owns SQLite and the protected LAN host. Still needs `--lan-listen=<private-IP>` at run time. |
| `pos-windows-LanClient-<run>` | `LanClient` | same | No local business authority; configured with server address and certificate pin. |
| `pos-android-Local-<run>` | `Local` | `.apk` + `.sha256` | Standalone single-device POS, embedded assemblies, arm64-v8a and x86_64. |
| `pos-android-LanServer-<run>` | `LanServer` | `.apk` + `.sha256` | Debug configuration, embedded assemblies, arm64-v8a and x86_64. |
| `pos-android-LanClient-<run>` | `LanClient` | same | Same. |

File names carry version, run number and full commit SHA, for example `pos-android-LanClient-1.0.0.42-<sha>.apk`. The run number (plus a role digit, see Firebase section) is the Android `versionCode`. Whether a newer APK installs **over** an older one depends on signing: see "Stable Android signing key" below.

New runs for the same ref cancel older in-progress ones. Android builds include the Local (single-device), LanServer and LanClient roles. Windows builds include
LanServer and LanClient.

## Distribute to testers: Firebase App Distribution (Android)

> **2026-12-12 — pipeline repointed to `src/Pos.Uno`.** `src/Pos.App` (the old Blazor Hybrid host) no longer exists, so the
> workflow builds `src/Pos.Uno/Pos.Uno.csproj` with `-p:EnablePosAndroid=true`, publishes an explicit
> `-p:AndroidPackageFormat=apk` (Release would otherwise emit an AAB, which Firebase App Distribution cannot serve), and
> needs no Node/Tailwind step or `wwwroot` asset check because the Uno app carries XAML pages and XAML styles only. The
> app package ID is unchanged (`com.orkoi.pos`, `src/Pos.Uno/Pos.Uno.csproj`), so existing Firebase apps, tester
> groups and secrets keep working. **Not yet verified:** the repointed `android`/`distribute-android` jobs have not run on
> GitHub, and the Android workload/SDK could not be exercised on the development machine (about 2 GB of free disk).

On pushes to `main`, once `android` succeeds for both roles, the `distribute-android` job uploads the two APKs to **one** Firebase app (package `com.orkoi.pos`; Server and Client share that package ID). Tester **groups** decide who gets which role: `pos-server` receives LanServer, `pos-client` receives LanClient. Testers get an email and install through the link or the Firebase App Tester app. Other branches only produce Actions artifacts. The job does nothing (a notice in the log) until both secrets below exist.

The Android `versionCode` is now the run number followed by one digit: `0` for Local, `1` for LanServer and `2` for LanClient (run 31 → `310`/`311`/`312`), so the three roles are distinct releases and each role's code keeps rising.

One-time setup (needs a Google account; no Firebase SDK is added to the app):

1. [Firebase console](https://console.firebase.google.com) → create/choose a project → **Add app → Android**, package name exactly `com.orkoi.pos`. Skip `google-services.json`. Copy the **App ID** (`1:…:android:…`, under Project settings → Your apps).
2. **App Distribution → Get started → Testers & Groups**: create groups whose aliases are exactly `pos-server` and `pos-client`, and add tester emails.
3. [Google Cloud console](https://console.cloud.google.com) for the same project: enable **Firebase App Distribution API**; **IAM → Service Accounts → Create** with role **Firebase App Distribution Admin**; **Keys → Add key → JSON**.
4. Repository secrets: `FIREBASE_APP_ID` (the App ID) and `FIREBASE_SERVICE_ACCOUNT` (the whole JSON text). Delete the downloaded JSON afterwards.

Without the stable signing key (`POS_ANDROID_KEYSTORE_BASE64`, see below) the job still uploads but logs a warning: every build then has a different signature and a tester must uninstall the previous build first, which deletes that app's data. Add the keystore secrets **before** inviting testers. A device holds one role at a time (shared package ID): switching a device from Client to Server replaces the app and, if the signature differs, requires uninstalling.

Release notes contain the role, run number, commit and the first 500 characters of the commit message, passed through a file/environment variable rather than interpolated into a shell. Verified 2026-10-04 against a real Firebase project: run #6 uploaded both roles (the upload steps succeeded and `releases.list` returned HTTP 200). That run used the debug-key APKs. Not verified: testers receiving the email, installing from the link on a real phone, or installing a newer build over an older one.

**Troubleshooting 403 `PERMISSION_DENIED`.** The first attempts failed because `FIREBASE_SERVICE_ACCOUNT` held a key from a different Google Cloud project than the Firebase app (key `project_id` ≠ the project number inside `FIREBASE_APP_ID`). The `Diagnose Firebase access` step prints the service-account email, its `project_id`, the App ID's project number and the API's own answer; use it first. The key must belong to the same project as the Firebase app and carry **Firebase App Distribution Admin** (the default `firebase-adminsdk-…` account works but is broader than needed; a dedicated account with only that role is the least-privilege choice).

## Install a build

1. Open the workflow run in the repository's **Actions** tab and download the artifact (browser login required).
2. Verify the `.sha256` file against the downloaded zip/APK.
3. **Windows:** extract and run `Pos.Uno.exe`. Server only: start with `--lan-listen=<private-IP>`.
4. **Android:** install the APK (`adb install --no-incremental <file>`). Server and Client share the stable package ID `com.orkoi.pos`, so one device holds only one role. Installing the other role needs the same signing key to replace it; otherwise uninstall first. **Uninstalling deletes that app's data**, so never do it on a device holding data you need.

## Stable Android signing key (optional, recommended)

Each GitHub run starts on a fresh runner whose auto-generated debug key differs, so without a stable key every new APK is rejected over the previous one (`INSTALL_FAILED_UPDATE_INCOMPATIBLE`). To keep updates installable, create one keystore **once**, keep the original offline in your password manager, and add four repository secrets:

| Secret | Content |
|---|---|
| `POS_ANDROID_KEYSTORE_BASE64` | Base64 of the keystore file |
| `POS_ANDROID_KEYSTORE_PASSWORD` | Keystore password |
| `POS_ANDROID_KEY_ALIAS` | Key alias |
| `POS_ANDROID_KEY_PASSWORD` | Key password |

PKCS12 keystores (the keytool default) use one password for store and key, so set `POS_ANDROID_KEY_PASSWORD` equal to the keystore password.

```powershell
keytool -genkeypair -keystore pos-ci.keystore -alias pos-ci -keyalg RSA -keysize 2048 -validity 10000
[Convert]::ToBase64String([IO.File]::ReadAllBytes('pos-ci.keystore')) | Set-Clipboard
```

When `POS_ANDROID_KEYSTORE_BASE64` is present the workflow signs with it; passwords reach the Android SDK through environment variables (`env:` property prefix), not the command line. Never commit the keystore or put these values in logs, issues or artifacts. Losing the key means every installed device must uninstall before it can take a new build. This CI key is for test builds only; do not reuse it as a Play Store/release key.

## Properties and inputs

| Name | Where | Default | Effect |
|---|---|---|---|
| `android_configuration` | Manual run input | `Debug` | `Release` builds the Android package in Release configuration. **Release is unverified**: trimming/AOT may break reflection-dependent code. Use only on a throwaway run. |
| `POS_DISPLAY_VERSION` | Workflow `env` | `1.0.0` | `ApplicationDisplayVersion` of every package. |
| `github.run_number` | GitHub | n/a | Android `versionCode` = run number + role digit (`0` Local, `1` Server, `2` Client). |
| `FIREBASE_APP_ID`, `FIREBASE_SERVICE_ACCOUNT` | Optional repository secrets | unset (distribution skipped) | Enable Firebase App Distribution on `main`. |
| Tester group aliases `pos-server`, `pos-client` | Workflow `env` (`SERVER_GROUPS`, `CLIENT_GROUPS`) and Firebase console | `pos-server` / `pos-client` | Must match the groups created in Firebase. |

Optional secrets: the four `POS_ANDROID_*` values above (absent = debug key). No other secret, certificate, signing password or provider credential is read or stored. No installer identity, data path, schema or backup format changes.

## Limits — these are not release candidates

- Windows output is **unsigned and unpackaged** (no MSIX, no updater channel). Android is signed with a throw-away debug key (or the optional CI key); a later differently signed release build will not install over it without uninstalling (data loss for that app).
- Tests are **not** executed by this workflow; a green build proves compilation/packaging only. Run the test selection in `AGENTS.md` separately.
- Real phones were never exercised with an APK from this workflow. The verified Android path is emulator x86_64. The arm64-v8a library is present in the package but device behaviour is unverified; see [ANDROID-MOBILE-NAVIGATION.md](../testing/ANDROID-MOBILE-NAVIGATION.md).
- Signed Windows packages, update rehearsal and evidence remain in [release-gate.yml](../../.github/workflows/release-gate.yml) (self-hosted runner).

## Clean-checkout fixes found by the first runs

The first two runs failed in all four jobs because the build silently relied on files that existed only on the developer machine: (1) the repository-root `node_modules` (the `tailwindcss` package resolved from a folder above the repository), fixed by the `npm ci` step; (2) the library demo's `node_modules`, needed by the Tailwind v3 preview probe, fixed in `Pos.Uno.csproj` by installing it when missing (also fixes fresh clones). Verified by a clean recursive clone build and then run #3. A clean-clone build needs Node/npm and network access to the npm registry.

### Android app opened with "There is no content at …" (fixed)

APKs from runs up to #6 opened to an error page because `wwwroot/index.v3.html` (the app's host page) and three Tailwind v3 files were **missing from the APK**. They are generated during the build and are git-ignored, so on a clean checkout they did not exist when the Android asset pipeline collected files (the Windows zip was complete). Fixed in `Pos.Uno.csproj`: the four files are declared statically and generated before the static-web-asset targets run (`BuildPosTailwind3Preview` now runs before `ResolveProjectStaticWebAssets`). To keep this from recurring silently, both CI jobs now fail unless **every file under `src/Pos.Uno`** is present in the package (58 files at the time of writing; Android entries `assets/wwwroot/...`, Windows `wwwroot/...`). The check was proven on a known-bad APK (reports the four files) and a known-good one, and run on GitHub (all four jobs OK). Testers who installed a build from run #6 or earlier must install a newer one.

## Prerequisites: no submodules, no Node toolchain

`vendor/Unpoly.Blazor.Shadcn` was removed on 2026-12-12 and the repository no longer declares any submodule, so
`actions/checkout` needs no `submodules:` input and no read-only token. The Uno app (XAML pages, XAML resource
dictionaries) and the plain-HTML licence portal have no Tailwind/`npm` build, so the jobs install only the .NET SDK,
the workloads and the JDK. A clean clone plus `dotnet workload install android maui-windows` is enough. The paragraphs
below about `wwwroot` asset checks and `Pos.Uno.csproj` record earlier failures of the deleted Blazor Hybrid host and
are kept only as history.

## Local rehearsal evidence (2026-10-04)

The exact commands in the workflow were run on a developer machine (SDK 10.0.400): Windows LanServer Release publish succeeded in 3m03s (650 files, 177.7 MB); Android LanClient Debug publish succeeded in 6m47s and produced exactly one `com.orkoi.pos-Signed.apk` (106.3 MB) containing arm64-v8a and x86_64 libraries. The optional signing path was rehearsed with a throwaway keystore: LanServer Android Debug publish succeeded and `apksigner verify --print-certs` showed the throwaway certificate (`CN=POS CI throwaway`), while the default build showed `CN=Android Debug`; the throwaway key and outputs were deleted. LanClient Windows and LanServer Android without a key were not separately rehearsed. Run #3 on GitHub then confirmed workload installation, `InstallAndroidDependencies`, the Debug-key Android path (no keystore secrets were set) and artifact upload. The optional keystore path has not run on GitHub.

## Support and rollback

Failures appear per matrix cell in the Actions log; `fail-fast` is off so one role failing does not hide the others. To stop CI builds, disable the workflow in the Actions tab or delete `build.yml`. Retention expires artifacts after 14 days; there is nothing to clean on devices or servers.
