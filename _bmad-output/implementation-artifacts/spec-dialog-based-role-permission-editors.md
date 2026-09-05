---
title: 'Dialog-based role and permission editors'
type: 'feature'
created: '2026-09-05'
status: 'done'
review_loop_iteration: 0
baseline_commit: '4fdf6bd6438dd63d347b8e8bbfa081f4d6e418f7'
context:
  - `{project-root}/AGENTS.md`
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** The account, role, and permission management page currently opens editors as right-side inline panels, making it visually inconsistent with the product/menu administration page. Typography, font sizing, spacing, and component scale in this area also feel larger and less polished than the established compact product editor system.

**Approach:** Convert user and role editing on `/users` to modal dialogs that use the same flat, compact visual language as the product editor dialogs. Keep the existing administration behaviors and validation intact while aligning headers, lists, action buttons, form controls, permission rows, and dialog surfaces with the menu management page.

## Boundaries & Constraints

**Always:** Use `Unpoly.Blazor.Shadcn` components where equivalents exist; preserve the compact density, flat no-shadow design, and product editor dialog style. Keep current authorization checks, save/delete flows, role claim preview logic, self-account active toggle disablement, and access-reduction confirmation behavior. Dialog sizing may differ from product editor only to fit long permission content.

**Ask First:** Ask before changing authentication/authorization semantics, persistence models, route structure, or adding a new third-party UI library.

**Never:** Do not edit `src/Pos.App/MauiProgram.cs`; it contains pre-existing user work. Do not replace library controls with native inputs except hidden combobox state already required by the component. Do not introduce one-off page-specific visual styles when theme-level compact dialog rules already exist.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|--------------|---------------------------|----------------|
| Edit account | User clicks edit or add account on `/users` | A centered compact dialog opens; fields and permission controls are visible in a scrollable body; save/cancel close through existing methods | Existing validation messages remain inside the dialog and do not lose form state |
| Edit role and permissions | User clicks add/edit role from the roles tab | A centered compact dialog opens with role fields, grouped permissions, active switch, warning text, and compact footer actions | Existing save errors, including access-reduction confirmation, remain visible and actionable |
| Permissions-only access | User has `RolesManage` but not `UsersManage` | Roles tab still works and role editor opens as a dialog; account controls remain unavailable | No unauthorized account-management UI appears |
| Long permission list | Many permission claims exist or narrow viewport is used | Dialog body scrolls within viewport without pushing footer/actions off screen | Header and footer stay usable; content remains readable at compact sizes |

</frozen-after-approval>

## Code Map

- `src/Pos.App/Components/Pages/UserManagement.razor` -- primary target. It renders `/users`, tabs for accounts and roles, inline right-column user editor card controlled by `_editingUser`, inline right-column role editor card controlled by `_editingRole`, and all existing save/cancel/delete state methods.
- `src/Pos.App/Components/Pages/MenuManagement.razor` -- golden UI reference. Product and related editors use `Dialog`, `DialogTrigger`, `DialogHeader`, `DialogTitle`, `DialogDescription`, `ScrollArea`, `DialogFooter`, `DialogClose`, compact `Size="sm"` actions, rounded flat `bg-card` surface, and `data-density="compact"`.
- `src/Pos.App/wwwroot/compact.css` -- shared compact dialog theme. It already normalizes `[data-slot="dialog-content"]`, headers, title font, field labels, descriptions, controls, nested cards, and footer for `html[data-density="compact"]`; prefer using these classes/attributes instead of adding duplicated page CSS.
- `AGENTS.md` -- project rules requiring Shadcn components, shared visual system, product add/edit dialog as reference, compact density, and no shadows.
- `src/Pos.Core/Authentication.cs` -- read-only behavioral context for `UserAdministration` and `RoleAdministration`; do not change for this UI-only request.
- `src/Pos.App/MauiProgram.cs` -- pre-existing dirty file; explicitly avoid editing.

## Tasks & Acceptance

**Execution:**
- [x] `src/Pos.App/Components/Pages/UserManagement.razor` -- replace inline account editor column with a Shadcn dialog launched by add/edit actions -- make account editing match product/menu editor interaction instead of occupying the right side.
- [x] `src/Pos.App/Components/Pages/UserManagement.razor` -- replace inline role editor column with a Shadcn dialog launched by add/edit actions -- make role and permission editing modal, scrollable, and compact.
- [x] `src/Pos.App/Components/Pages/UserManagement.razor` -- align page header, tab content, cards/items, role badges, permission rows, form fields, switch rows, and action buttons with `MenuManagement.razor` sizing and typography -- achieve consistency without new one-off styles.
- [x] `src/Pos.App/Components/Pages/UserManagement.razor` -- preserve all existing state and save/cancel/delete methods, adding only dialog IDs and trigger/close wiring needed by the component library -- avoid behavior regressions.

**Acceptance Criteria:**
- Given an administrator with `UsersManage`, when they click `Thêm tài khoản` or `Sửa`, then account editing opens in a centered compact dialog rather than an inline right-side panel.
- Given an administrator with `RolesManage`, when they click `Thêm vai trò` or role `Sửa`, then role/permission editing opens in a centered compact dialog rather than an inline right-side panel.
- Given an editor dialog is open on a narrow viewport or with a long permission list, when content exceeds the available height, then the dialog body scrolls and the header/footer actions remain usable.
- Given existing validation failures or access-reduction confirmation, when save is attempted, then the same Vietnamese error/confirmation messages remain visible in the dialog and the dialog does not unexpectedly close.
- Given the `/users` page is compared to `/menu-management`, when reviewing typography, spacing, component sizes, borders, radii, and flat surfaces, then the role/permission UI follows the same compact visual system.

## Spec Change Log

## Design Notes

Use the product dialog structure as the default pattern:

```razor
<Dialog Id="..." Class="max-h-[90vh] gap-0 overflow-hidden rounded-xl border-border bg-card p-0 shadow-none ..." data-density="compact">
    <DialogHeader Class="px-5 pb-3 pt-5 pe-14">...</DialogHeader>
    <ScrollArea Class="flex-1 px-5 py-4">...</ScrollArea>
    <DialogFooter Class="border-t border-border gap-2 px-5 pb-5 pt-3">...</DialogFooter>
</Dialog>
```

Prefer compact `Item Size="sm"`, `Card Size="sm"`, `Button Size="sm"`, `Switch Size="sm"`, and `text-xs`/`text-sm` utility usage consistent with `MenuManagement.razor`.

## Verification

**Commands:**
- `dotnet build` -- expected: succeeds without compile errors and without touching `src/Pos.App/MauiProgram.cs`.

**Manual checks (if no running app is available):**
- Inspect `/users` at desktop and narrow widths: add/edit account and add/edit role open dialogs, no right-side editor column remains, and long permission content scrolls within the modal.

## Suggested Review Order

**Dialog entry points**

- Header actions now open compact modal editors instead of side panels.
  [`UserManagement.razor:18`](../../src/Pos.App/Components/Pages/UserManagement.razor#L18)

- Row actions hydrate state and launch the account editor dialog.
  [`UserManagement.razor:51`](../../src/Pos.App/Components/Pages/UserManagement.razor#L51)

- Role edit actions hydrate state and launch the permission dialog.
  [`UserManagement.razor:87`](../../src/Pos.App/Components/Pages/UserManagement.razor#L87)

**Editor surfaces**

- Account editor follows the product dialog compact surface and scrolling body.
  [`UserManagement.razor:98`](../../src/Pos.App/Components/Pages/UserManagement.razor#L98)

- Role and permission editor uses a wider compact scrollable dialog.
  [`UserManagement.razor:170`](../../src/Pos.App/Components/Pages/UserManagement.razor#L170)

**State and identifiers**

- Stable dialog IDs centralize trigger-to-dialog wiring.
  [`UserManagement.razor:214`](../../src/Pos.App/Components/Pages/UserManagement.razor#L214)
