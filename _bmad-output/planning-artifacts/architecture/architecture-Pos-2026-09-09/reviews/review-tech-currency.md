# Technology Currency Review

Reviewed 2026-09-09 against official Microsoft lifecycle/download pages, PostgreSQL version policy, NuGet flat-container metadata, npm registry metadata, local `dotnet --info`, and the existing repository package graph.

## Verdict

**Pass after exact frontend toolchain pinning.** Selected technologies are current, mutually compatible, and supported for the initiative horizon.

## Confirmed Baselines

| Technology | Selected | Evidence / compatibility |
| --- | ---: | --- |
| .NET runtime / ASP.NET Core / EF Core | 10.0.12 | Current .NET 10 servicing line; .NET 10 LTS supported through 2028-11-14; repository already targets `net10.0`. |
| .NET SDK | 10.0.303 | Latest stable SDK already installed locally; pin with `global.json` and `rollForward: latestPatch` rather than using the installed 10.0.400 preview SDK. |
| Npgsql EF provider / Npgsql | 10.0.3 | Current NuGet stable; nuspec supports EF Core `[10.0.4, 11.0.0)`, so EF 10.0.12 is compatible. |
| PostgreSQL | 18.6 | Current supported 18.x minor on official version policy. |
| Microsoft.Playwright | 1.62.0 | Latest stable listed by NuGet and already used in repository tests. |
| Testcontainers.PostgreSql | 4.15.0 | Latest stable observed on NuGet. |
| Tailwind CLI | 4.3.3 | Current npm `latest`; exact version and lockfile required rather than `@4`. |
| Unpoly.Blazor.Shadcn | commit `17f821d38fa20c80f8659ff55d128253e0e19b58` | Existing source baseline; must be consumed through immutable package or pinned submodule for reproducible CI. |

## Required Adjustments

1. Add `global.json` pinned to SDK `10.0.303` with patch roll-forward; do not build release candidates with `10.0.400-preview`.
2. Use central NuGet package management and checked-in lock files for Commercial projects.
3. Replace runtime `npx @tailwindcss/cli@4` resolution with a checked-in npm lockfile pinned to `4.3.3`.
4. Make the Shadcn source dependency reproducible by exact package digest or pinned submodule commit.
5. Re-run currency/security review at each .NET servicing upgrade and before unrestricted GA.
