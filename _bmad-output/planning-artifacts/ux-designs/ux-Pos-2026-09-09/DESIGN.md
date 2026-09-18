---
name: Beans & Bills Commercial
status: final
description: Trustworthy commercial web identity for evaluating, purchasing, activating, and supporting Beans & Bills POS.
sources:
  - ../../prds/prd-Pos-2026-09-09/prd.md
  - ../../prds/prd-Pos-2026-09-09/addendum.md
  - ../../../../src/Pos.App/wwwroot/brand.css
  - ../../../../src/Pos.App/Styles/app.tailwind.css
updated: 2026-09-09
colors:
  background: '#FAF5EE'
  foreground: '#3A302A'
  card: '#FFFFFF'
  card-foreground: '#3A302A'
  primary: '#974817'
  primary-foreground: '#FFFFFF'
  primary-hover: '#8C3F12'
  primary-container: '#FBE8D8'
  secondary: '#F6F0E8'
  secondary-foreground: '#3A302A'
  muted: '#F3ECE3'
  muted-foreground: '#6F665F'
  accent: '#FAEDE4'
  accent-foreground: '#974817'
  border: '#E8DFD5'
  input: '#E8DFD5'
  ring: '#A8531D'
  positive: '#3F6B4A'
  positive-light: '#E9F0EA'
  positive-text: '#2E5137'
  warning: '#A9762A'
  warning-light: '#F8EFDF'
  warning-text: '#7A5417'
  destructive: '#B3261E'
  destructive-light: '#FBEAE8'
  destructive-text: '#8C1D18'
typography:
  display-xl:
    fontFamily: 'EB Garamond, Georgia, serif'
    fontSize: 56px
    fontWeight: '600'
    lineHeight: '1.02'
    letterSpacing: -0.025em
  display-lg:
    fontFamily: 'EB Garamond, Georgia, serif'
    fontSize: 42px
    fontWeight: '600'
    lineHeight: '1.08'
    letterSpacing: -0.02em
  display-md:
    fontFamily: 'EB Garamond, Georgia, serif'
    fontSize: 32px
    fontWeight: '600'
    lineHeight: '1.15'
    letterSpacing: -0.015em
  title:
    fontFamily: 'Manrope, system-ui, sans-serif'
    fontSize: 20px
    fontWeight: '700'
    lineHeight: '1.3'
  body:
    fontFamily: 'Manrope, system-ui, sans-serif'
    fontSize: 16px
    fontWeight: '400'
    lineHeight: '1.6'
  body-compact:
    fontFamily: 'Manrope, system-ui, sans-serif'
    fontSize: 14px
    fontWeight: '400'
    lineHeight: '1.5'
  label:
    fontFamily: 'Manrope, system-ui, sans-serif'
    fontSize: 14px
    fontWeight: '600'
    lineHeight: '1.4'
  meta:
    fontFamily: 'Manrope, system-ui, sans-serif'
    fontSize: 12px
    fontWeight: '600'
    lineHeight: '1.4'
    letterSpacing: 0.04em
rounded:
  sm: 4px
  md: 8px
  lg: 12px
  full: 9999px
spacing:
  '1': 4px
  '2': 8px
  '3': 12px
  '4': 16px
  '5': 20px
  '6': 24px
  '8': 32px
  '10': 40px
  '12': 48px
  '16': 64px
  section: 96px
  margin-mobile: 20px
  margin-desktop: 48px
  content-max: 1200px
components:
  public-header:
    background: '{colors.background}'
    border: '{colors.border}'
  hero:
    background: '{colors.background}'
    heading: '{typography.display-xl}'
  scenario-selector:
    background: '{colors.card}'
    selected: '{colors.accent}'
    border: '{colors.border}'
    radius: '{rounded.lg}'
  capability-filter:
    background: '{colors.card}'
    border: '{colors.input}'
    radius: '{rounded.md}'
  evidence-disclosure:
    background: '{colors.card}'
    border: '{colors.border}'
    radius: '{rounded.lg}'
  fit-stepper:
    active: '{colors.primary}'
    pending: '{colors.muted}'
    radius: '{rounded.full}'
  choice-card:
    background: '{colors.card}'
    selected: '{colors.accent}'
    border: '{colors.border}'
    radius: '{rounded.md}'
  fit-result-panel:
    background: '{colors.primary-container}'
    foreground: '{colors.foreground}'
    border: '{colors.border}'
    radius: '{rounded.lg}'
  price-breakdown:
    background: '{colors.card}'
    border: '{colors.border}'
    total: '{typography.display-md}'
  eligibility-gate:
    background: '{colors.warning-light}'
    foreground: '{colors.warning-text}'
    radius: '{rounded.md}'
  status-timeline:
    active: '{colors.primary}'
    complete: '{colors.positive}'
    blocked: '{colors.destructive}'
  organization-location-switcher:
    background: '{colors.card}'
    border: '{colors.input}'
    radius: '{rounded.md}'
  portal-sidebar:
    background: '{colors.card}'
    foreground: '{colors.foreground}'
    border: '{colors.border}'
  data-table-list:
    background: '{colors.card}'
    border: '{colors.border}'
  sensitive-action-dialog:
    background: '{colors.card}'
    border: '{colors.border}'
    radius: '{rounded.lg}'
    shadow: none
  activation-grant-reveal:
    background: '{colors.primary-container}'
    border: '{colors.primary}'
    radius: '{rounded.md}'
  diagnostic-preview:
    background: '{colors.secondary}'
    border: '{colors.border}'
    radius: '{rounded.md}'
  inline-alert:
    background: '{colors.warning-light}'
    foreground: '{colors.warning-text}'
    radius: '{rounded.md}'
  empty-state:
    background: '{colors.card}'
    foreground: '{colors.muted-foreground}'
  pagination:
    foreground: '{colors.foreground}'
    active: '{colors.primary-container}'
    radius: '{rounded.sm}'
---

# Beans & Bills Commercial — Design Spine

This file owns visual identity. `EXPERIENCE.md` owns behavior. Both inherit `Unpoly.Blazor.Shadcn`; these tokens define the Beans & Bills brand delta. The spines win on conflict with any future mockup.

## Brand & Style

Beans & Bills looks like a careful hospitality operator: warm, direct, organized, and honest about what is ready. The commercial surface extends the existing POS identity rather than creating a second brand. Cream and sand create a familiar café materiality; terracotta marks deliberate action; dark warm ink keeps long-form explanation readable. EB Garamond gives product stories and decisive totals human warmth. Manrope carries forms, evidence, and operational detail.

The public Website may breathe more than the POS, but it never becomes a decorative lifestyle site. The Portal remains compact and operational. Product proof, limitations, costs, and next actions outrank imagery. No visual treatment may imply certification, availability, savings, urgency, or endorsement that the content model does not support.

## Colors

- **Cream background (`{colors.background}`)** is the public and Portal canvas. It avoids a cold SaaS appearance and preserves continuity with the POS.
- **White card (`{colors.card}`)** holds Offers, evidence, forms, and operational panels. Cards are separated by `{colors.border}`, never floating shadows.
- **Terracotta (`{colors.primary}`)** is reserved for the primary action, active navigation, verified links, and decisive numeric emphasis. It is not a decorative wash.
- **Pale terracotta (`{colors.accent}` / `{colors.primary-container}`)** highlights selected choices and Fit Results. It never substitutes for semantic status.
- **Positive, warning, and destructive families** communicate governed state only. Every status combines color with text and, where useful, an icon.
- **Muted sand** supports secondary panels and skeletons. Disabled text must retain readable contrast; do not lower opacity globally.

Dark mode is outside MVP. Do not infer dark tokens from the desktop POS or system preference.

## Typography

EB Garamond is the display voice: one major heading per public section, key Offer totals, and decisive result statements. Use `{typography.display-xl}` only on wide public hero surfaces; narrow screens step down to `{typography.display-lg}`. Portal page titles use `{typography.display-md}` at most.

Manrope is the functional voice. Forms, navigation, tables, status labels, prices, evidence metadata, and support content use `{typography.body}`, `{typography.body-compact}`, `{typography.label}`, or `{typography.meta}`. Financial figures use tabular numerals. Avoid all-caps Vietnamese; short metadata may use tracking without transforming case.

Line length for explanatory prose is 62–72 characters. Never shrink body text below 14px to preserve a multi-column layout.

## Layout & Spacing

The public Website uses a responsive 12-column grid inside `{spacing.content-max}` with `{spacing.margin-desktop}` margins and generous section rhythm up to `{spacing.section}`. Content alternates between focused one-column explanation and balanced two-column proof/action compositions. Do not fill every column.

The Portal uses the same grid but denser spacing: 24–32px page gaps, 16–24px panel padding, and 8–12px spacing within related controls. Data-heavy surfaces may use the full content width. Forms cap readable field groups at 720px unless a side summary is essential.

At narrow widths, all surfaces become one column with `{spacing.margin-mobile}`. Sticky actions may sit at the viewport bottom only when they do not cover error, consent, or pricing details.

## Elevation & Depth

The system is flat. Hierarchy comes from tone, border, spacing, and type—not shadow. All elevation tokens are `none`. Popovers, dialogs, and sheets use an opaque white surface, a clear border, and a subdued overlay. Hover changes color or border emphasis; it does not lift the element.

## Shapes

Use `{rounded.sm}` for compact inputs and table controls, `{rounded.md}` for buttons and standard fields, and `{rounded.lg}` for cards, dialogs, and summaries. `{rounded.full}` is reserved for status badges and avatars. Never use oversized pill buttons as primary Website decoration.

## Components

All equivalents must use `Unpoly.Blazor.Shadcn`; native controls appear only when the library has no equivalent or for hidden/accessibility state.

- **Public header** — `{components.public-header}`. Wordmark left, concise navigation, and one primary CTA; narrow navigation uses a `Sheet`.
- **Hero** — `{components.hero}`. One promise, one qualification sentence, one primary and one secondary action, plus an evidence/limitation cue; no stock-photo split hero.
- **Scenario selector** — `{components.scenario-selector}`. White, bordered, and flat; selected state adds pale terracotta and a visible marker.
- **Capability filter** — `{components.capability-filter}`. Compact sand-tinted controls, applied-filter chips, and a bordered result region.
- **Evidence disclosure** — `{components.evidence-disclosure}`. Claim, status, scope, review date, and evidence category; certification is never icon-only.
- **Fit stepper** — `{components.fit-stepper}`. Small connected status markers with text labels; vertical at narrow widths.
- **Choice card** — `{components.choice-card}`. One outlined selection surface; selected state changes border and tint, not size.
- **Fit Result panel** — `{components.fit-result-panel}`. Pale terracotta summary with one exact result heading and flat nested detail rows.
- **Price breakdown** — `{components.price-breakdown}`. Recurring, one-time, third-party, tax, and total rows remain separate; total uses tabular display type.
- **Eligibility gate** — `{components.eligibility-gate}`. Inline semantic panel adjacent to the action, never a detached footnote.
- **Status timeline** — `{components.status-timeline}`. Completed, current, blocked, and pending states use line, shape, icon, and text as well as color.
- **Organization/Location switcher** — `{components.organization-location-switcher}`. Compact searchable control at the top of Portal navigation.
- **Portal sidebar** — `{components.portal-sidebar}`. Flat white panel with role-scoped groups; narrow mode becomes a Shadcn `Sheet`.
- **Data table/list** — `{components.data-table-list}`. Bordered rows, visible caption, and no zebra striping; cards on mobile preserve labels.
- **Sensitive action dialog** — `{components.sensitive-action-dialog}`. Existing product-editor spacing, consequence-first copy, sand controls, no shadow.
- **Activation Grant reveal** — `{components.activation-grant-reveal}`. Monospace grant value inside a bordered one-time panel; expiry is equally prominent.
- **Diagnostic preview** — `{components.diagnostic-preview}`. Neutral grouped list with category, size, retention, and recipient metadata.
- **Inline alert** — `{components.inline-alert}`. Semantic tone varies by state; icon, heading, and action align without banner decoration.
- **Empty state** — `{components.empty-state}`. No illustration required; display heading, concise explanation, one primary action.
- **Pagination** — `{components.pagination}`. Compact square controls with visible current-page treatment and no pill container.

## Do's and Don'ts

| Do | Don't |
|---|---|
| Extend the existing terracotta/cream POS identity | Create a blue-purple generic SaaS brand |
| Put cost, status, scope, and limitations near the decision | Hide limitations in footnotes or accordions |
| Use real UI crops, diagrams, and evidence metadata | Use generic café stock photography as product proof |
| Keep Portal surfaces compact and flat | Add decorative shadows or oversized cards |
| Use one clear primary action per decision region | Repeat competing CTAs in every section |
| Distinguish verified, conditional, pilot-only, uncertified, and unsupported | Collapse all positive-looking states into “supported” |
| Pair semantic color with text and structure | Use green/red dots without labels |
| Preserve readable disabled controls | Reduce disabled controls to low-opacity text |
| Use EB Garamond as a restrained display accent | Set dense tables, forms, or metadata in serif type |
| Show VND totals with aligned tabular numerals | Abbreviate or animate commercial totals |
| Respect Shadcn component behavior and focus treatment | Rebuild native form controls or custom popup primitives |
