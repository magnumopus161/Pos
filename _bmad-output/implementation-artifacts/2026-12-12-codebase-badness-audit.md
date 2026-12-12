# Codebase audit — what is still bad (BMAD review lens)

Date: 2026-12-12 · Scope: whole repository (`src`, `tests`, `docs`, release path) · Method: static evidence from
source, docs, feature matrix, CI/Pages state. No new runtime tests were executed for this audit.

**Verdict.** The code is unusually well instrumented for a solo project — exact-intent recovery, pinned TLS,
backup manifest, 1 000+ test facts — but the *shippable* surface is thin: nothing is signed, nothing is
deployed, nothing runs automatically, and the acceptance ledger (644 `RETEST REQUIRED`, 399 `NOT RUN`) is far
ahead of the evidence. The three things a shop needs on day one (install, sell, prove the sale) exist; the
things that make them trustworthy (signed build, current manual proof, reachable licence host) do not.

Severity: **P0** = cannot ship/sell, **P1** = will hurt within the first month, **P2** = erosion, **P3** = polish.

## P0 — ship blockers

| # | Finding | Evidence | Impact |
|---|---|---|---|
| 1 | **The selling half of the portal has no deployment.** Accounts, order lookup, `.bblicense` download and `/admin` only exist in the ASP.NET app; the only live site is the static GitHub Pages mirror, which has no account or licence link. Coolify has 8 apps, none of them `Pos`. | `docs/deployment/GITHUB-PAGES.md` “known gaps”; Pages nav has no `/account`; `mcp__coolify__list_applications` | A visitor can read prices and download installers but cannot buy, register or retrieve a licence from the live URL. |
| 2 | **CI is dead and the release path is a human on one laptop.** Every workflow run since at least 2026-12-11 fails in 2–5 s: “The job was not started because an Actions budget is preventing further use.” Newest build (557) was produced by hand. | `gh run list`, `gh run view 48937646894`; `docs/deployment/CI-BUILDS.md` blocker | No build/test gate on push, no reproducible artifact, no Firebase distribution, Pages published manually. |
| 3 | **Nothing is code-signed.** Windows ships an unsigned `.exe` (SmartScreen “More info → Run anyway”), Android is signed with a throwaway debug key so updates over an older install need an uninstall (data loss). | `scripts/build-portal-releases.ps1` debug key path; release notes; `docs/deployment/CI-BUILDS.md` | Trust cost at install, and the self-updater cannot actually update an installed app. |
| 4 | **“Green” means little: the real-app suites are opt-in.** 177 E2E cases plus the portal browser journey are behind `POS_RUN_UNO_E2E=1` / `POS_RUN_PORTAL_E2E=1` and call `Assert.Ignore` otherwise. | `tests/Pos.E2E.Tests/Uno/UnoDesktopApp.cs:43,71`; `docs/testing/MOBILE-NAVIGATION-E2E.md:26` | Plain `dotnet test` passes with zero UI, printer, LAN or portal coverage. |

## P1 — first-month pain

| # | Finding | Evidence | Impact |
|---|---|---|---|
| 5 | **Licence enforcement was removed** on 2026-10-27: no sale, module, kitchen, self-order or LAN path is blocked by licence state; a licence is only verified and displayed. | `_bmad-output/feature-matrix.md` 2026-10-27 entry | The subscription being sold gates nothing; a shop can run forever unpaid. |
| 6 | **Data at rest is plaintext.** SQLite `pos.db3` and `.bbbackup` are ordinary SQLite and an ordinary ZIP with no password; only distribution state uses DPAPI. | `src/Pos.Data/LocalDataProtectionService.cs` (`ZipFile`, `pos.db3`), `WindowsProtectedCredentialStore.cs` | Customer names/phones and revenue readable from any copied backup or stolen disk. |
| 7 | **Portal admin is one static shared secret with no throttle.** Only `/account/*` carries the `account-write` limiter; `/admin` and `/api/releases/upload` are unlimited, and the token is echoed into every form. | `src/Pos.Portal.Web/Program.cs:50`, `PortalEndpoints.cs:21-24`, `PortalPages.cs` admin handlers | Unlimited guessing of `POS_PORTAL_ADMIN_TOKEN`; one leaked token publishes arbitrary binaries and confirms old orders. |
| 8 | **Two portal implementations exist.** The dynamic templates and `scripts/build-github-pages.py` now duplicate home, pricing, install, contact and download copy; the generator also hardcodes the plan→module table. | `src/Pos.Portal.Web/Html/*.html` vs the generator | Every copy or price change is done twice; the live mirror will drift from the product. |
| 9 | **Acceptance debt dwarfs the proof.** 644 `RETEST REQUIRED`, 399 `NOT RUN`; the feature matrix still calls the whole LAN “not Done”, Client parity incomplete, physical/Android/UAT unrun. | `grep -ro` over `docs` + `_bmad-output` | Nobody can say what currently works; historical PASS is routinely invalidated and not renewed. |
| 10 | **LAN Client is deliberately incomplete.** The remote bill workspace throws `NotSupportedException` for many operations (11 sites) — option mutation, final-line delete, transfer/merge/split parity. | `src/Pos.Core/LanSalesBillWorkspace*.cs` | Staff on a tablet cannot finish the bill work the Server can do. |
| 11 | **Version skew is only checked once.** Compatibility is verified in the health handshake, not per request; docs still instruct “update every machine to the same version”. | `src/Pos.Core/LanPinnedClient.cs:235,335`; `LanProtocol` | A half-updated fleet breaks mid-shift with contract mismatches instead of a clear refusal. |

## P2 — erosion

12. **God classes.** `LanServerHost.cs` 1 323 lines, `InventoryManagementModel` 1 309, `SettingsModel` and
    `LanPinnedClient` 1 238, `SqliteOpenBillStore` 1 224, `CheckoutModel` 925; XAML pages of 754/686. One class
    usually means several reasons to change and hard review.
13. **No TODO/FIXME/HACK markers at all** (0 in `src`). Debt lives only in prose (`MEMORY.md`, feature matrix),
    so it cannot be grepped or ticked off by tooling.
14. **Portal security headers are thin:** `Referrer-Policy` + `Cache-Control` only — no CSP, `X-Frame-Options`
    or `X-Content-Type-Options`. Admin and upload pages are frameable.
15. **Portal cookie is `Secure` unconditionally**, so any plain-HTTP host or dev run cannot authenticate
    (reproduced while auditing); there is no documented HTTP dev profile.
16. **Artifacts differ per invocation.** `PosUpdateFeedUrl` is baked only when passed, so two publishes of the
    same commit produce different binaries; a demo build carried `http://localhost:5099` in its metadata.
17. **Pairing residual risk recorded but unsolved** — an attacker already on the LAN whose prompt the operator
    approves can pin itself; SAS before GA is still only a recommendation (ADR-001).
18. **Two release-upload paths** (`/admin/upload-release`, `/api/releases/upload`) with separate validation.
19. **Two plan-content sources that already disagree:** `PortalPlanCatalog.IncludedModules` (4 modules for
    `lite`) vs `SubscriptionPlanModules.ForCode` (6). The pricing page renders the first, the mirror the same,
    the entitlement catalogue the second.
20. **Feed lacks checksums** (`downloadSha256`/`updateSha256` empty) although the updater supports them; the
    mirror trusts GitHub for integrity.
21. **Build environment is fragile:** repo directory 4.1 GB, `C:` was at 254 MB free and needed manual deletes
    before a publish; testhost locks `bin/Debug` so deletes partially fail.
22. **Tests are slow and known flaky** — lost-click and heading-timing failures are absorbed with retries in
    the tests (`OrderScreen` parity retry loop); the whole suite is not cheap enough to run per commit.
23. **No custom domain, no version/SBOM surface on the mirror**; Pages is `magnumopus161.github.io/Pos/`.

## P3

24. Portal copy is Vietnamese-only while docs are English (fine for the shop, awkward for a distributor).
25. `docs/testing/features/*` are long checklists with no owner per row; the RETEST markers have no expiry.
26. Dead CSS/JS from retired previews (`portal-site.css`, `portal-flat.css`, `design-samples.css`,
    `portal-v3-preview.js`) still ships in `wwwroot`.

## What is genuinely good (don’t regress it)

- Exact-intent durable recovery (unknown cash/EDC/restart) is a real, tested differentiator.
- Pinned-certificate HTTPS + SRP pairing instead of trusting the LAN.
- Backup manifest + verified restore path, not a naive file copy.
- Plain-HTML portal with no client framework: fast, accessible-by-default, easy to audit.
- The test breadcrumb trail is honest — it fails loudly instead of marking things Done.

## Suggested order of attack

1. Deploy the dynamic portal (Coolify app + HTTPS + real `POS_PORTAL_ADMIN_TOKEN`), point the mirror’s
   account/licence links at it.
2. Restore CI budget; if not, at least add a local pre-push script that runs the fast suites and refuses a
   release without `pos-e2e` proof.
3. Buy one code-signing cert; wire it into `build-portal-releases.ps1` before the next public build.
4. Encrypt backups (password + `PRAGMA key`, or a signed envelope) and document key handling.
5. Rate-limit `/admin` and the upload endpoints; add CSP/X-Frame-Options.
6. Kill the duplication: generate the mirror pages from the same HTML as the portal so copy lives once.
7. Decide licence enforcement (gate again or drop the subscription language from the site).

## Resolution — 2026-12-12 (uncommitted working tree)

Done in code: #4 (real-app E2E runs by default via `E2eSwitch`; `POS_RUN_UNO_E2E=0` opts out — a missing
`Pos.Uno` build now fails loudly instead of skipping green), #8/#19 (Pages generator and portal pricing both
list `SubscriptionPlanModules` entitlements with `SubscriptionFeatureLabels` wording), #10 documented (#13:
nine `TODO(lan-parity)` markers on the client `NotSupportedException` sites), #12 partially (`SettingsModel`
and `LanServerHost` split into partials; `LanServerHost.Routes.cs` is still ~800 lines), #14 (CSP +
`X-Frame-Options` + `nosniff` + Permissions-Policy), #15 (`POS_PORTAL_INSECURE_HTTP` wired into cookie name/
policy, HTTPS redirection and HSTS), #16 (default `PosUpdateFeedUrl` baked into `Pos.Uno`), #20 (generator
fills feed SHA-256 checksums). The diff also carries the .NET 10→11 migration, whose `(decimal)(double)`
exactness change corrupted REAL-stored VAT rates on read-back; `Vat.ValidateRate` now canonicalises rates
to ≤4 decimal places (see `MEMORY.md` 2026-12-12 entry). Evidence: Core 832/832, Portal 60/60, Uno.Tests
683 pass + 1 rotating LAN-host flake (passes isolated). Owner-requested retest run the same day: focused
real-app E2E (VAT 9/9, settings 5/5, sales/checkout 7/7, orders/history 5/5, LAN two-process 2/2), portal
browser journey 1/1 on real Edge + live CSP/header probe over plain HTTP, feed generator SHA-256 verified
against synthetic fixtures, Windows net11 publish built locally (build 558 setup.exe + zip, not uploaded).
Android net11 publish NOT RUN: `NETSDK1147` — workload `android` not installed for SDK 11 and `C:` had
1.38 GB free (see `MEMORY.md`). Manual UAT cases remain RETEST REQUIRED.

Still open: #1 Coolify deployment, #2 CI budget, #3 code signing, #5 licence-enforcement decision,
#6 backup encryption, #7 `/admin` rate limiting (headers landed), #9 acceptance debt, #11 per-request
version check, #17 pairing SAS, #18 single upload path, #21 disk/build fragility, #22 test flakiness,
#23 custom domain, #24–#26 polish (dead preview CSS still ships).
