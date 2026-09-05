# AGENTS.md

## Project rules

### UI component usage

- Use components from `Unpoly.Blazor.Shadcn` whenever an equivalent component exists.
- Do not introduce native HTML controls in place of library components. Native elements are allowed only when the library has no equivalent or when required for hidden form state/accessibility.

### Design consistency

- Similar screens and components must use one shared visual system. Do not create a one-off style for a dialog, button, field, card, filter, or status control when an established pattern already exists.
- Treat the product add/edit dialog as the reference for all editor dialogs: flat white dialog surface, consistent header/body/footer spacing, display-font title, compact typography, sand-tinted controls, borders, radii, and action sizing.
- Shared visual rules belong in theme styles or reusable components, not duplicated page-specific utility classes. Page-specific classes may control only layout constraints such as width, responsive columns, scrolling, and maximum height.
- Before completing UI work, compare every related state and surface (create/edit, empty/populated, enabled/disabled, desktop/narrow viewport) and fix visible differences in typography, spacing, colors, dimensions, and interaction behavior.
- Preserve the app-wide compact density and flat design: no shadows and no isolated oversized controls.
