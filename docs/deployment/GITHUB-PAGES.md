# Public download mirror on GitHub Pages

Owner: Release engineering. Applies to the public marketing/download mirror only. The dynamic portal
(`src/Pos.Portal.Web`) still owns accounts, licence issue and PayOS; Pages cannot run ASP.NET.

- Site: <https://magnumopus161.github.io/Pos/>
- Branch: `gh-pages` (branch source, legacy build, `.nojekyll`, no Actions minutes)
- Generator: [`scripts/build-github-pages.py`](../../scripts/build-github-pages.py)

## Why

GitHub Actions is budget-blocked for this private repository (see [CI-BUILDS.md](CI-BUILDS.md)), and GitHub
Releases are the only free file host. The Pages mirror gives an install page that links the newest release
assets without a server, and exposes `/releases/latest.json` in the same shape the in-app updater already
reads, so a build published here can update itself.

Pages is public even though the repository is private. It contains no orders, accounts or secrets.

## Publish a new build

1. Build the packages locally (see the manual path in [CI-BUILDS.md](CI-BUILDS.md)), e.g.
   `scripts/build-portal-releases.ps1 -Roles Local -Version 1.0.0 -Build <n>` for the Windows installer plus
   update zip, and the `dotnet publish ... net11.0-android` command for each Android role you publish
   (`Local` and/or `LanClient`; the role digit differs in the version code). Keep the Android `versionCode` above
   every version already installed on target devices.
2. Rename the files to the published convention (no `local`/`lan` wording): `orkoi-pos-windows-<v>-<b>-setup.exe`,
   `orkoi-pos-windows-<v>-<b>.zip`, `orkoi-pos-android-<v>-<b>.apk` (Local), `orkoi-pos-android-client-<v>-<b>.apk`
   (Client), `orkoi-pos-android-server-<v>-<b>.apk` (Server). Put them in one directory and create a GitHub
   Release, tag
   `v<version>-<build>`.
3. If publishing only some roles, seed `artifacts/pages/releases/latest.json` with the current public feed before
   regenerating. The generator replaces entries for roles present in the new asset directory and retains the other
   published roles and their original download tags. Generate the mirror and force-push it to `gh-pages`:

   ```bash
   mkdir -p artifacts/pages/releases
   curl -fL https://magnumopus161.github.io/Pos/releases/latest.json -o artifacts/pages/releases/latest.json
   python scripts/build-github-pages.py --tag v1.0.0-<build> --output artifacts/pages --download-source <asset-dir> --release-notes "<notes>"
   cd artifacts/pages && touch .nojekyll && git init -q -b gh-pages
   git add -A && git commit -m "chore(pages): publish build <build>"
   git push -f https://github.com/magnumopus161/Pos.git gh-pages
   ```

4. Wait for the Pages build (`gh api repos/magnumopus161/Pos/pages --jq .status` until `built`), then check
   `/`, `/download.html` and `/releases/latest.json` return 200 and that every asset link downloads.

## Rules and limits

- Prices come from `src/Pos.Portal.Web/appsettings.json`; plan modules mirror `PortalPlanCatalog.All`. Re-run
  the generator after a price or catalogue change — the static page does not read configuration at runtime.
- Pages carries only the public information pages, the price list, the install guide, support notes and the
  download page. Account, order lookup, licence download and admin stay on the dynamic portal.
- Windows builds are unsigned and Android is debug-signed; label every release "CI build, not release
  candidate".
- The feed URLs baked into a build point at `https://magnumopus161.github.io/Pos/releases/latest.json`.
  Changing the host means rebuilding, not re-uploading.
- The generator reads the role from the file name: `-server` / `-client` mean the LAN roles, any other name is
  Local. Keep the published names when re-publishing an asset.
- Keep the tag, the release notes and `/releases/latest.json` in step: the updater trusts that file for
  version, size and (when present) SHA-256.

## Known gaps

- No automation: publishing is manual until Actions minutes return. A workflow that calls the generator on
  `release: published` is the natural follow-up.
- `downloadSha256`/`updateSha256` are empty in the feed because the release host does not expose a checksum
  file; verify SHA-256 from the local `sha256sum` output before publishing if the updater must check it.
- No custom domain, and the mirror is not referenced from the dynamic portal yet.
