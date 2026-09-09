# AGENTS.md

## Project rules

### UI component usage

- Use components from `Unpoly.Blazor.Shadcn` whenever an equivalent component exists.
- Do not introduce native HTML controls in place of library components. Native elements are allowed only when the library has no equivalent or when required for hidden form state/accessibility.
- Entity and catalogue selectors (products, ingredients, suppliers, customers, tables, employees, and similar dynamic lists) must use the searchable shared `PosCombobox`/library `Combobox` pattern, not `Select` or a native `<select>`. Reserve `Select` for short static enumerations only.
- Date entry must use the shared `PosDatePicker`, which composes the library `Calendar`; do not use native `date`/`datetime-local` controls. Date-time fields must pair `PosDatePicker` with the library `Input type="time"`.
- Calendar selection must update Blazor state through an explicit callback and be covered by an interaction test that verifies downstream data or saved state. Do not rely on a bubbling `change` handler attached to the Calendar root.

### Design consistency

- Similar screens and components must use one shared visual system. Do not create a one-off style for a dialog, button, field, card, filter, or status control when an established pattern already exists.
- Treat the product add/edit dialog as the reference for all editor dialogs: flat white dialog surface, consistent header/body/footer spacing, display-font title, compact typography, sand-tinted controls, borders, radii, and action sizing.
- Shared visual rules belong in theme styles or reusable components, not duplicated page-specific utility classes. Page-specific classes may control only layout constraints such as width, responsive columns, scrolling, and maximum height.
- Before completing UI work, compare every related state and surface (create/edit, empty/populated, enabled/disabled, desktop/narrow viewport) and fix visible differences in typography, spacing, colors, dimensions, and interaction behavior.
- Preserve the app-wide compact density and flat design: no shadows and no isolated oversized controls.
- Use `FieldLabel` or `Label` from `Unpoly.Blazor.Shadcn` for every visible form label. Form-label typography is global (`0.75rem` in compact density); pages must not scope, enlarge, or recreate it with native `<label>` markup.
- UI contract tests must scan all files under `Components/Pages`, not only previously reported call sites. Native form elements are forbidden when a library equivalent exists; hidden inputs required for component state/form submission are the only default exception.

### Test selection and anti-regression policy

- Do not run the full WebView E2E suite by default. It is slow and should be reserved for broad cross-cutting changes, release validation, or when explicitly requested.
- Before testing, identify impacted areas from changed files, routes, domain models, stores, permissions, migrations, and shared UI/layout/theme code.
- Always run fast targeted unit/component tests for changed domain/UI logic first. Then run only the focused E2E groups that cover affected user flows.
- If a change touches shared app shell, routing, authentication/session, order/payment lifecycle, SQLite migrations, design tokens, or test bootstrap, broaden the E2E selection to all affected downstream flows.
- If skipping the full E2E suite, state exactly which tests were run and why they are sufficient; also list deferred broader tests as recommended follow-up when risk remains.
- Treat skipped E2E tests as "not run", never as passing evidence. `POS_RUN_WEBVIEW_E2E=1` must be set for WebView E2E evidence.
- Prefer E2E filters by class/category/name, for example `FullyQualifiedName~WebViewPaymentTests`, `WebViewCartTests`, `WebViewOptionTests`, `WebViewComboTests`, `WebViewSettingsTests`, `WebViewUserTests`, `WebViewReportTests`, `WebViewHistoryTests`, or `TestCategory=WebView&TestCategory=Functional` only when the affected surface is broad.

### Documentation and deployment handoff policy

- Automated tests do not replace manual UAT, hardware testing, deployment rehearsal, or user training. Follow US-30 and `_bmad-output/specs/spec-fnb-market-gap-roadmap/documentation-plan.md`.
- A feature is not `Done` until applicable documentation is updated in the same change: manual feature-test guide, Vietnamese operator/trainer guide, canonical configuration reference, deployment/update/backup impact, support runbook and feature matrix. Explicitly document `No impact` where reviewed and true.
- Every environment variable, config key, installer property, UI setting, secret-store field, provider-portal setting, default and restart requirement introduced or changed in code must be recorded in `docs/deployment/CONFIGURATION.md`.
- Never place real credentials, tokens, tax/customer PII, internal endpoints or unredacted production screenshots in documentation, logs, examples or test artifacts.
- Installation/update work must document prerequisites, product/version identity, data paths and permissions, backup/preflight, migration, rollback compatibility, unattended options if supported, and uninstall data-retention behavior.
- Each manual test guide must cover applicable happy path, invalid/boundary input, disabled/unavailable state, permission denial, persistence/restart, failure/retry/recovery, downstream report/audit effects and cleanup—not merely successful clicks.
- Operational documentation must identify applicable app/schema version, owner, last verified date, evidence and known limitations. Before General Availability, a person other than the feature author must dry-run deployment and customer instructions on a clean machine/profile/database.
