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

### Test selection and anti-regression policy

- Do not run the full WebView E2E suite by default. It is slow and should be reserved for broad cross-cutting changes, release validation, or when explicitly requested.
- Before testing, identify impacted areas from changed files, routes, domain models, stores, permissions, migrations, and shared UI/layout/theme code.
- Always run fast targeted unit/component tests for changed domain/UI logic first. Then run only the focused E2E groups that cover affected user flows.
- If a change touches shared app shell, routing, authentication/session, order/payment lifecycle, SQLite migrations, design tokens, or test bootstrap, broaden the E2E selection to all affected downstream flows.
- If skipping the full E2E suite, state exactly which tests were run and why they are sufficient; also list deferred broader tests as recommended follow-up when risk remains.
- Treat skipped E2E tests as "not run", never as passing evidence. `POS_RUN_WEBVIEW_E2E=1` must be set for WebView E2E evidence.
- Prefer E2E filters by class/category/name, for example `FullyQualifiedName~WebViewPaymentTests`, `WebViewCartTests`, `WebViewOptionTests`, `WebViewComboTests`, `WebViewSettingsTests`, `WebViewUserTests`, `WebViewReportTests`, `WebViewHistoryTests`, or `TestCategory=WebView&TestCategory=Functional` only when the affected surface is broad.
