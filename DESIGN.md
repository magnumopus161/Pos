# DESIGN.md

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

## Accessibility constraints

- Treat the Blazor WebView as the primary WCAG surface. Static component tests must enforce accessible names, labels, dialog names, duplicate ids, and broken aria references; Playwright + axe-core should be the next CI layer for browser-rendered WCAG rules such as color contrast.
- Treat native MAUI shells/dialogs as a separate layer. New native controls must use MAUI semantic properties (`SemanticProperties.Description`, `Hint`, and `HeadingLevel` where applicable) and should be checked with platform scanners.
- Colors must come from tokens in `src/Pos.App/wwwroot/brand.css`; do not introduce arbitrary hex colors in Razor or page CSS. Add/adjust token pairs instead.
- Token pairs used for normal text must meet WCAG contrast at least 4.5:1. Important UI/icon states should meet at least 3:1 against adjacent colors.
