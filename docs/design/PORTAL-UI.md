# ORKOI Portal UI (2026-09-25)

Owner: Product/design · Scope: `src/Pos.Portal.Web` only · Status: candidate, manual UAT pending. The owner's repeated Hanken Grotesk/JetBrains Mono HTML reference supersedes option C for the home; Portal Release opt-in suite 57/57 (including Edge browser) on the 2026-09-26 candidate. No shipping raster; `_design/portal-direction-c.png` is a historical sketch, not a site asset.

## Product truth

Visitors are small café/eatery operators evaluating ORKOI's Windows cashier; existing licence owners need retrieval. The subscription pilot is off by default. Microsoft Store opens a search for ORKOI (no reserved listing/product ID yet); Google Play is visibly unavailable, with no empty link. No public installer download or Android cashier release is claimed. The existing POS desktop visual system in root `DESIGN.md` is not replaced by this website design.

## Direction contract

THESIS: A compact split landing page based on the owner's Hanken Grotesk reference, not the former editorial spread. A shop owner sees the Windows cashier offer, a sample order and direct plan/Store actions.

OWN-WORLD: White ground, royal blue #1d4ed8, slate foreground, flat bordered controls and a two-column terminal illustration. Locally hosted Hanken Grotesk and JetBrains Mono (each SIL OFL) cover the body/headings and terminal figures respectively; no external font CDN, glow, shadow or decorative gradients.

STORY: The hero shows a clearly labeled sample order, with plan comparison and Store search beside it. Pricing remains the single feature comparison. Account and historical order tasks retain ordinary accessible forms.

FIRST VIEWPORT: Compact sticky header with four routes plus separate Windows/plan CTAs on wide screens; statement, primary plan action, Store search, disabled Google Play and numbered two-feature cards on the left; a bordered noninteractive sample POS order with status, metrics and floating Windows label on the right. Slim horizontal footer. On phones the order follows the hero copy. No invented version, trial download or encrypted-database claim.

FORM: Owner-supplied Hanken Grotesk split-hero HTML supersedes option C for the public home and typography. Signature interaction: a real Microsoft Store search deep link, no dead Google Play anchor, and keyboard-visible focus on navigation and CTAs.

FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance.

All primary navigation remains visible at 320px (two rows), with a skip link and visible focus. The root POS design system stays independent; no raster ships with this direction.

## Necessary routes

- `/`: concise proposition, explicitly illustrative order and plan/Store actions.
- `/pricing`: single source for four subscription plans, 17 yes/no feature rows each, configurable prices and separately quoted first-year setup packages.
- `/account` and `/account/verify`: one-use email link, plan selection/renewal when pilot is allowed, existing-owner licence retrieval when closed.
- `/download` and `/guides/install`: installation prerequisites and checklist; Store search opens the Windows Store but is not an app-specific install link. Google Play has no link until an Android release.
- `/contact`: short support triage. `/don-hang` and `/don-hang/{reference}`: historic buyer lookup; `/admin`: operator reconciliation; `/error`: recovery page. They are not promoted as new checkout pages.
- `/portal` permanently redirects to `/pricing`; `/guides/backup` continues redirecting to installation guidance. Keep historical signed licence download and webhook endpoints untouched.

Interaction note (2026-09-25): the entire Portal `Components` tree was audited: the site uses local `Unpoly.Blazor.Shadcn` for navigation menus/links, cards, inputs, fields, buttons, alerts, badges, tables and short static selects. Semantic layout/headings, plain inline text/brand/skip links and feature lists remain native HTML because substituting a button/card would change their meaning; SSR forms and hidden inputs stay native for cookie/antiforgery/file behavior. Contract tests scan all Portal Razor components for prohibited native controls and tables; the unused historical `PlanComparison` now uses library `Table*` with caption and scoped headers. This does not reactivate past one-time-plan sales or change current pricing. The `Unpoly.Blazor` 0.1.0 runtime accelerates *only* marked public GET shell links: `#main-content` is replaced and focus moves to main; account/admin/lookup forms, download links and provider redirects remain normal full requests, antiforgery-protected. All public links still work with JavaScript disabled. Portal Release + opt-in Edge 57/57 (synthetic, 320/390/1440 nav and no-JS fallback), manual keyboard/HTTPS/CSP/assistive UAT still open.

Finish verdict (2026-09-26 reference follow-up): desktop/home now mirrors the supplied HTML's sticky compact header, centered two-column hero, numbered feature cards, terminal status/three metrics/order/visual-only actions and floating Windows label, plus a slim footer. Home/Portal shared palette is royal blue with locally hosted Hanken + JetBrains Mono; terminal data and actions are explicitly illustrative, not clickable. `/pricing` ends after plan and installation quotes, without Store/Google/contact buttons; Store actions stay on `/` and `/download`. Edge 320/390/1440 captures, the 57/57 opt-in Portal suite and focused font/static-asset browser check 1/1 were reviewed. Still open: independent keyboard/zoom/screen-reader, Store listing/deep-link verification and deployed HTTPS review. Shared website rules live in `wwwroot/portal-site.css`; the app's POS CSS and root `DESIGN.md` remain independent. No new environment setting or schema. See `docs/testing/features/LICENSE-PORTAL-WEBSITE.md` for manual retest and `docs/deployment/LICENSE-PORTAL-HOSTING.md` for deployment/rollback.
