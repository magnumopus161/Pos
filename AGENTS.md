# AGENTS.md

> **Start here:** read [`MEMORY.md`](MEMORY.md) before working in this repository. It holds the durable product
> direction, architecture invariants, licence/payment contracts, environment gotchas, tooling traps, the verified
> test baseline and the open items. Update it (in the same change) whenever one of those facts changes.

## Project rules

### UI component usage

- **Before starting any work, update the component library to its latest `main`:** `git -C vendor/Unpoly.Blazor.Shadcn fetch origin` then `pull --ff-only origin main` (check `git status` first; never discard local library changes or unpushed commits — report a conflict instead). Rebuild and rerun the affected component/design tests after the pull, because library behaviour (for example `Input`, `Combobox`) can change. Mention the new pointer in the handoff; do not commit the parent submodule pointer unless asked.
- Use components from `Unpoly.Blazor.Shadcn` whenever an equivalent component exists.
- Do not introduce native HTML controls in place of library components. Native elements are allowed only when the library has no equivalent or when required for hidden form state/accessibility.
- Entity and catalogue selectors (products, ingredients, suppliers, customers, tables, employees, and similar dynamic lists) must use the searchable shared `PosCombobox`/library `Combobox` pattern, not `Select` or a native `<select>`. Reserve `Select` for short static enumerations only.
- Date entry must use the shared `PosDatePicker`, which composes the library `Calendar`; do not use native `date`/`datetime-local` controls. Date-time fields must pair `PosDatePicker` with the library `Input type="time"`.
- Calendar selection must update Blazor state through an explicit callback and be covered by an interaction test that verifies downstream data or saved state. Do not rely on a bubbling `change` handler attached to the Calendar root.

### Design consistency

- Similar screens and components must use one shared visual system. Do not create a one-off style for a dialog, button, field, card, filter, header, page shell, or status control when an established pattern already exists.
- Every authenticated operational route must use the shared `PosPageHeader` and page-shell classes (`ui-page-shell`, `ui-page-scroll`, `ui-page-content`). The menu-management page is the visual reference: a flat white/card header with one bottom border, identical responsive horizontal/vertical padding, one title/description scale, aligned actions, and content beginning on the same spacing grid. Badges are optional metadata and must not change header geometry. Authentication, checkout, sales workspace, and empty-state routes are the only default exceptions because they use dedicated layouts.
- Do not place a page title/header inside the scrolling padded content area or recreate header background, padding, margin, title, or description utilities per page. Extend the shared component/theme when the pattern needs to change, and update all consuming routes together.
- Treat the product add/edit dialog as the reference for all editor dialogs: flat white dialog surface, consistent header/body/footer spacing, display-font title, compact typography, sand-tinted controls, borders, radii, and action sizing.
- Shared visual rules belong in theme styles or reusable components, not duplicated page-specific utility classes. Page-specific classes may control only layout constraints such as width, responsive columns, scrolling, and maximum height.
- Form validation must be field-local whenever one field can be identified: mark the library `Field` invalid, set `aria-invalid` on its control, and render `FieldError` immediately below that control. Do not place field-specific errors at the bottom of a form or dialog. Use a form-level alert/error only for cross-field rules, authentication failures, conflicts, network/storage failures, or other errors that cannot be attributed to one control.
- Before completing UI work, compare every related state and surface (create/edit, empty/populated, enabled/disabled, desktop/narrow viewport) and fix visible differences in typography, spacing, colors, dimensions, and interaction behavior.
- Preserve the app-wide compact density and flat design: no shadows and no isolated oversized controls.
- Use `FieldLabel` or `Label` from `Unpoly.Blazor.Shadcn` for every visible form label. Form-label typography and color are global (`0.75rem`, medium, foreground in compact density); pages must not scope, enlarge, recolor, or recreate it with native `<label>` markup.
- Card and item slots use one global semantic scale: title `0.875rem`/semibold, description `0.75rem`/regular, and card content `--control-text`. Card titles/content use card foreground and descriptions use muted foreground; items keep the same scale but may inherit an intentional semantic surface color (for example primary/selected). Pages may control card layout only; they must not override these sizes/weights, invent neutral colors, or add shadows. A card title acting as the dedicated setup/auth page heading may use the shared page-title scale.
- UI contract tests must scan all files under `Components/Pages`, not only previously reported call sites. Native form elements are forbidden when a library equivalent exists; hidden inputs required for component state/form submission are the only default exception.

### Test selection and anti-regression policy

- Every newly implemented feature must include complete feature-level E2E coverage in the designated `tests/Pos.E2E.Tests` folder, following its existing real-app/WebView patterns. Cover happy path, invalid/boundary input, permission and disabled/unavailable states, persistence/restart, failure/retry/recovery, concurrency/idempotency and downstream audit/report/state effects where applicable. Unit/component/API integration tests alone do not complete a feature. Run the affected E2E scenarios with the required opt-in and retain evidence; skipped or startup-blocked E2E keeps the feature incomplete. This requires the full scenario set for each affected feature, not an unrelated full-suite run by default.

- Do not run the full WebView E2E suite by default. It is slow and should be reserved for broad cross-cutting changes, release validation, or when explicitly requested.
- Before testing, identify impacted areas from changed files, routes, domain models, stores, permissions, migrations, and shared UI/layout/theme code.
- Always run fast targeted unit/component tests for changed domain/UI logic first. Then run only the focused E2E groups that cover affected user flows.
- If a change touches shared app shell, routing, authentication/session, order/payment lifecycle, SQLite migrations, design tokens, or test bootstrap, broaden the E2E selection to all affected downstream flows.
- If skipping the full E2E suite, state exactly which tests were run and why they are sufficient; also list deferred broader tests as recommended follow-up when risk remains.
- Treat skipped E2E tests as "not run", never as passing evidence. `POS_RUN_WEBVIEW_E2E=1` must be set for WebView E2E evidence.
- When any code, configuration, migration, permission, shared component, route, or behavior change affects a feature or manual test case previously recorded as `PASS`, immediately change that result to `RETEST REQUIRED`; update its guide/evidence with the impacted behavior and change date; and explicitly tell the user which cases must be tested again. A historical `PASS` must never be presented as current evidence after an impacting change, even when automated tests pass. Restore `PASS` only after the required manual retest is confirmed, except for cases explicitly designated and fully covered as automated-only.
- Prefer E2E filters by class/category/name, for example `FullyQualifiedName~WebViewPaymentTests`, `WebViewCartTests`, `WebViewOptionTests`, `WebViewComboTests`, `WebViewSettingsTests`, `WebViewUserTests`, `WebViewReportTests`, `WebViewHistoryTests`, or `TestCategory=WebView&TestCategory=Functional` only when the affected surface is broad.

### Documentation and deployment handoff policy

- Automated tests do not replace manual UAT, hardware testing, deployment rehearsal, or user training. Follow US-30 and `_bmad-output/specs/spec-fnb-market-gap-roadmap/documentation-plan.md`.
- A feature is not `Done` until applicable documentation is updated in the same change: manual feature-test guide, Vietnamese operator/trainer guide, canonical configuration reference, deployment/update/backup impact, support runbook and feature matrix. Explicitly document `No impact` where reviewed and true.
- Every environment variable, config key, installer property, UI setting, secret-store field, provider-portal setting, default and restart requirement introduced or changed in code must be recorded in `docs/deployment/CONFIGURATION.md`.
- Never place real credentials, tokens, tax/customer PII, internal endpoints or unredacted production screenshots in documentation, logs, examples or test artifacts.
- Installation/update work must document prerequisites, product/version identity, data paths and permissions, backup/preflight, migration, rollback compatibility, unattended options if supported, and uninstall data-retention behavior.
- Each manual test guide must cover applicable happy path, invalid/boundary input, disabled/unavailable state, permission denial, persistence/restart, failure/retry/recovery, downstream report/audit effects and cleanup—not merely successful clicks.
- Operational documentation must identify applicable app/schema version, owner, last verified date, evidence and known limitations. Before General Availability, a person other than the feature author must dry-run deployment and customer instructions on a clean machine/profile/database.
