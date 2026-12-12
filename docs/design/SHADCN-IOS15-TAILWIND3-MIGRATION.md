# Historical record: Shadcn / iOS 15 / Tailwind 3 UI migration

**Status:** retired on 2026-12-12 · **Owner:** Development · **Kept for traceability only** — nothing on this page is a
current instruction.

## What it covered

Between 2026-09 and 2026-12 the product UI was built on a vendored component library (`vendor/Unpoly.Blazor.Shadcn`) with
a Blazor Hybrid host (`src/Pos.App`), Tailwind-produced stylesheets (`app.css`, `brand.css`, with a v3 and a v4 host
variant), and an iOS 15 / Safari compatibility track for the web surface.

## What replaced it

| Removed | Replaced by |
|---|---|
| `vendor/Unpoly.Blazor.Shadcn` submodule, `Unpoly.Blazor` package, library components (`Input`, `Combobox`, `Field`, `Calendar`, …) | Uno Platform XAML controls plus the shared POS controls in `src/Pos.Uno/Controls` (for example `PosCombobox`, `PosDatePicker`, `PosPageHeader`) and XAML resource dictionaries in `src/Pos.Uno/Styles` |
| `src/Pos.App` Blazor Hybrid host, `Routes.razor`, `wwwroot/index*.html` | `src/Pos.Uno`, a single Uno app for `net10.0-desktop`, `net10.0-windows10.0.19041.0` and (opt-in) `net10.0-android` |
| Tailwind build (`npm ci`, `PosTailwind3Preview`, `app.v3.css`, `brand.v3.css`) and the `wwwroot` asset preflight | No Node toolchain at all; the Windows/Android packages carry XAML and its resources |
| Blazor portal components (`src/Pos.Portal.Web/Components/**`) | Plain HTML templates in `src/Pos.Portal.Web/Html/*.html` rendered by `PortalHtml`, styled by `wwwroot/portal.css` |
| iOS 15 / Safari web-surface work | Out of scope: the POS is a Windows desktop app; the licence portal is plain HTML that any current browser renders |

The removal is recorded in `MEMORY.md` and in the repository history (`refactor(portal): drop the component-library
submodule and serve the licence site as plain HTML`). Its operational consequences are documented where they still
matter: [`../deployment/CONFIGURATION.md`](../deployment/CONFIGURATION.md) (no new keys, no Node prerequisite),
[`../deployment/RUN-FROM-SOURCE.md`](../deployment/RUN-FROM-SOURCE.md) (build prerequisites) and
[`../deployment/CI-BUILDS.md`](../deployment/CI-BUILDS.md) (jobs build `src/Pos.Uno` and skip npm entirely).

## Why it is kept

Release evidence from 2026-09/10 names these files, hosts and test classes. Keeping the record lets an auditor map an old
result to what existed at the time; it must never be used to plan current work.
