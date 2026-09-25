# DESIGN.md

## ORKOI public Portal (2026-09-25)

The customer-facing website alone uses ORKOI, superseding ZANA on public Portal routes. The Windows POS design rules below remain independent; existing desktop/MSIX identity and signed licence codes are not rebranded by website CSS. The owner's 2026-09-26 Hanken Grotesk HTML sample supersedes direction C for the home: a compact white/blue split hero, clear pricing and Store-search actions, and a bordered order illustration explicitly labeled as sample data. At narrow widths the columns stack in reading order and all four nav links remain visible. All Portal surfaces use locally hosted Hanken Grotesk (Vietnamese + Latin), flat borders and visible blue focus. No invented product version, encrypted-database claim, fake download, drop shadow, repeated pricing grid or newsletter-like marketing sections. Portal-only implementation/tokens are in `src/Pos.Portal.Web/wwwroot/portal-site.css`; route contract and outstanding UAT are in `docs/design/PORTAL-UI.md`.

## Visual consistency rules

- Use one shared visual system across all application pages. Do not create one-off typography, spacing, shadows, cards, dialogs, fields, or action styles for a single page.
- Authenticated operational routes use `PosPageHeader` plus `ui-page-shell`, `ui-page-scroll`, and `ui-page-content`. This provides the menu-management reference pattern everywhere: a full-width flat white/card header, `font-display text-2xl font-bold tracking-tight sm:text-3xl` title, compact muted helper text, one bottom border, and responsive `px-4 py-5 sm:px-6` spacing.
- Page bodies use the shared `ui-page-content` spacing and maximum-width grid. Page-specific classes may change only constraints such as maximum width and grid columns; they must not recreate header/body padding or isolated oversized vertical rhythm.
- Field-specific validation belongs inside its library `Field`: set `Invalid`, set `aria-invalid` on the control, and place `FieldError` directly after it. Reserve a form-level alert for cross-field, authentication, conflict, network, or persistence failures that cannot be assigned to one control.
- Use `Unpoly.Blazor.Shadcn` components whenever an equivalent exists. Native HTML controls are allowed only for hidden state or when the component library has no equivalent.
- Preserve the flat design: cards, dialogs, buttons, avatars, product tiles, and form sections must use `shadow-none`. Interaction should rely on borders, background tint, and text color rather than drop shadows.
- Editor dialogs should follow the product add/edit dialog reference: flat white/card surface, compact header/body/footer spacing, display-font title, sand-tinted controls, rounded borders, and compact actions.
- Shared rules belong in theme/design documentation or reusable components. Page-specific classes should only control layout constraints such as grid columns, widths, scrolling, and max height.
- Before finishing UI work, compare related states and surfaces: create/edit, empty/populated, enabled/disabled, desktop/narrow viewport, long text, and error/success states.

## Action and button consistency contract

Consistency takes priority over page-level preference. The same semantic action must use the same component, variant, size, icon, label order, and interaction pattern on every page and in every state.

### Canonical action matrix

| Action | Component and variant | Canonical icon | Rules |
|---|---|---|---|
| Add/create | `Button`, primary/default | `plus` | Use a clear noun in the label when context is not obvious. |
| Save/confirm form | `Button`, primary/default | `check` | Use `Lưu` or a specific label such as `Lưu ca`; icon always precedes text. |
| Edit | `Button`/`DialogTrigger`, `Variant="ghost"`, compact `Size="sm"` in item actions | `pencil` | Every visible text button labeled `Sửa` must include this icon. Icon-only edit actions require an accessible `aria-label`. |
| Cancel | `DialogClose`/`AlertDialogCancel`, `Variant="secondary"` | none | Use `Hủy`; do not mix outline/ghost/default variants for equivalent dialog cancellation. |
| Archive | `Button`, `Variant="destructive"` | `folder` | Use `Lưu trữ`; archive is destructive and must never appear as ghost/outline. |
| Restore | `Button`, `Variant="outline"` | `rotate-ccw` | Use `Khôi phục`; all restore buttons include the icon. |
| Permanently delete | `Button`/`AlertDialogTrigger`, `Variant="destructive"` | `trash-2` | Use `Xóa`; require confirmation for persisted entities. Do not emulate destructive styling with `Class="text-destructive"`. |
| Move/reorder | `Button`, `Variant="ghost"`, `Size="icon-sm"` | `chevron-up` / `chevron-down` | Icon-only; provide an entity-specific accessible label and disable at boundaries. |
| Clear filters | `Button`, `Variant="outline"` | optional `x` | Must reset search, every select/combobox filter, and page number to the documented defaults; visible component state and backing state must agree immediately. |
| Close dialog | library dialog X/close mechanism | `x` | Dialogs do not close on backdrop click or Escape; only explicit X/Hủy actions close them. |

### Enforcement rules

- Never create two visual forms of the same semantic action. If one `Sửa`, `Lưu trữ`, `Khôi phục`, or `Xóa` action gains an icon or changes variant, audit and update all files under `src/Pos.App/Components/Pages` in the same change.
- Use icons from `Unpoly.Blazor.Shadcn`; place icons before button text. Do not use emoji, text glyphs, or page-specific SVGs as substitutes.
- Item-row actions use `Size="sm"`. Related actions must be grouped and use the same gap/alignment. Do not mix normal-size and compact buttons within one action group.
- A destructive outcome uses the destructive variant, not a red-text ghost button. Outline means neutral/reversible; ghost means low-emphasis non-destructive; primary means the single main forward action.
- Hidden/icon-only controls must retain an explicit accessible name. Visible-label controls should also receive entity-specific `aria-label` text when duplicate labels appear in lists and tests need unambiguous targets.
- Success feedback uses `toast.success`; non-field operational/persistence failures use `toast.error`. Field-identifiable validation stays immediately below the invalid control with `FieldError` and red invalid state. Do not render these errors in a page-top alert.
- Tests and UI contract scans must cover all page files, not a hand-picked list. A button audit is incomplete until create/edit, active/archived, enabled/disabled, desktop/narrow, dialog, and list-row states are compared.

## Filter and reset contract

- Search updates after debounce without requiring Enter.
- `Xóa bộ lọc` resets the search term, every static `Select`, every searchable `PosCombobox`, and pagination to page 1.
- Reset methods must force visual controls to synchronize when a component keeps internal state; use the established reset-token/`@key` pattern rather than changing only backing fields.
- Each filter group has one documented default: normally active/current records for status and `Tất cả ...` for category/type/entity filters. The reset action must restore exactly those defaults.
- Clearing filters must cancel pending debounced publications so stale text cannot reappear.

## UI change completion checklist

Before reporting UI work complete:

1. Search all `Components/Pages` for equivalent action labels and semantic variants.
2. Compare icon, variant, size, ordering, accessible name, disabled state, and confirmation behavior.
3. Verify filter reset visibly resets every control and page index.
4. Run design-system/component contract tests, then focused WebView E2E for changed flows.
5. Mark previously passing manual cases `RETEST REQUIRED` whenever their visible or interactive contract changed.
6. State which focused tests ran and which broader E2E tests remain deferred.

## Accessibility constraints

- Treat the Blazor WebView as the primary WCAG surface. Static component tests must enforce accessible names, labels, dialog names, duplicate ids, and broken aria references; Playwright + axe-core should be the next CI layer for browser-rendered WCAG rules such as color contrast.
- Treat native MAUI shells/dialogs as a separate layer. New native controls must use MAUI semantic properties (`SemanticProperties.Description`, `Hint`, and `HeadingLevel` where applicable) and should be checked with platform scanners.
- Colors must come from tokens in `src/Pos.App/wwwroot/brand.css`; do not introduce arbitrary hex colors in Razor or page CSS. Add/adjust token pairs instead.
- Token pairs used for normal text must meet WCAG contrast at least 4.5:1. Important UI/icon states should meet at least 3:1 against adjacent colors.
