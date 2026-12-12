# US-34 — Settings, navigation, UI contract and accessibility

**Capability:** US-34 application shell, settings and UI quality · **Routes:** `/settings` plus every operational route ·
**Applies to:** current development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12

> Manual UAT for the app shell, sidebar and small-screen navigation, the shared page header, `/settings` (payment, VAT,
> receipt/printer), the date picker, the combo box, file input, and the visual/accessibility contract.

## How to use this checklist

1. Prepare admin, manager and cashier accounts per [`../TEST-ACCOUNTS.md`](../TEST-ACCOUNTS.md).
2. Keep baseline screenshots when a visual review is part of the run.
3. Use preview/loopback adapters for printer and network cases; never type real secrets.
4. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.

| App version/commit | Database/profile | Tester | Date/time |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Scope

- App shell: shared `PosPageHeader` and page shell on every authenticated operational route, one flat header with a single
  bottom border, consistent padding and title scale.
- Sidebar and small-screen navigation, including the bottom bar and the **Chức năng** page.
- `/settings` sections: **Chung**, **Thanh toán**, **Máy in & HĐĐT**, **Ca & khách**, **Tính năng tùy chọn**.
- Controls: date picker (shared `PosDatePicker`), searchable combo box, file input, dialogs.
- Accessibility and layout: keyboard-only operation, focus order, `aria` labels, 320/390/1024/1440 widths, 200% text scale.

## Prerequisites

- Accounts per [`../TEST-ACCOUNTS.md`](../TEST-ACCOUNTS.md); open a shift when a screen requires one.
- Baseline screenshots if you intend to file visual defects.
- Printer/network cases use the preview, `Tcp9100` loopback or a test queue only.

## Test data

| Item | Value |
|---|---|
| VAT rates | `0`, `8`, `10`, `100` percent |
| Seller name / address | synthetic placeholders |
| Receipt adapter | `FilePreview`, plus `WindowsRaw` with a test queue when hardware exists |
| Payment methods | toggle each of cash, card, QR and split cash+QR |
| Shift template | `Ca UAT` |

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US34-01 | Happy path | Walk every navigation entry on a desktop and a narrow viewport, open each `/settings` section, save and reopen. | Shared header on every operational route with one bottom border, equal padding, one title scale; each saved value persists; navigation never shows a route the account cannot open. | RETEST REQUIRED | Header/typography contract was re-normalised in December; visual retest pending. |
| US34-02 | Invalid/boundary | Submit empty/invalid values in settings and dialogs; check 320/390/1024/1440 widths. | Field-local errors, no partial save, no clipped controls, no horizontal scroll at 320 px. | RETEST REQUIRED | — |
| US34-03 | Disabled/unavailable | Turn an optional module off, restart, check the navigation entry, the direct route and the sales baseline. | Module hidden and fail-closed, the setting persists, sales keeps working. | RETEST REQUIRED | — |
| US34-04 | Permission denial | Sign in as an account without the settings permission; check navigation, `/settings` directly and a submit action. | No settings entry, direct route redirected to access denied, no mutation. | RETEST REQUIRED | — |
| US34-05 | Restart/offline | Save settings and toggles, close the app, reopen the same profile. | Settings restored; navigation and direct routes match the stored state. | RETEST REQUIRED | — |
| US34-06 | Failure/retry/recovery | Save a feature toggle twice, restart, and check the disabled route plus the sales baseline. | Save is idempotent, disabled features stay closed, no data is deleted. | RETEST REQUIRED | — |
| US34-07 | Keyboard and focus | Operate the whole flow with the keyboard only: Tab/Shift+Tab, Enter/Space, Escape in dialogs, arrows in the calendar and combo box. | Focus is always visible, never trapped, dialogs return focus to the invoking control, calendar selection updates state through the control's callback. | RETEST REQUIRED | Interaction tests exist for the calendar callback; manual keyboard pass pending. |
| US34-08 | Screen-reader smoke | With NVDA: read the header, navigation, a settings form and a dialog. | Controls expose names, the invalid field announces its error, tables and lists read in order. | NOT RUN | Requires a screen reader on real hardware. |
| US34-09 | VAT pricing mode | Change the rate and the pricing mode, confirm the mandatory **Xác nhận đổi cách tính** panel, restart and read the sales screen and a receipt. | Mode change requires confirmation, persists across restart, and the sales screen and totals reflect inclusive/exclusive pricing. | RETEST REQUIRED | Automated end to end; the wording and visual result still need a human look. |
| US34-10 | Payment and receipt settings | Configure PayOS keys, the printer adapter and the queue name, save with the administrator password, then run **In thử bill** and one cash sale. | Saved state shows the configured badge, a test bill is produced, a sale prints, and no secret is displayed again. | RETEST REQUIRED | On this machine every job reaches the spooler yet paper comes out blank, so the physical print check is still open. |

## Mandatory execution details

- **Screens:** `/settings` and every navigation entry; the shared page header appears on each operational route.
- **Title bar:** drag by the icon/title area, double-click to maximise/restore, use the app's minimise/maximise/close and the
  right-click system menu; resize through the native border.
- **Contract points to verify:** shared header geometry, flat dialogs (no shadow), card title `0.875rem`/semibold, description
  `0.75rem`, label typography `0.75rem` medium, compact density, field-local errors, `aria-invalid` on the control.
- **Forbidden:** native `<select>`/`<input type="date">`-style controls where a shared control exists; per-page duplicates of
  shared header or design tokens.

## Related impact

Every operational route shares the header, shell, label typography, dialog style and density, so a defect here affects all
screens: re-check the sales screen, bill/checkout, reports and a back-office list after any change.

## Cleanup

Restore settings to their baseline, delete temporary previews/logs when they are not needed as evidence, and keep only redacted
screenshots.

## Automated test mapping

- `DesignSystemContractTests`, `AccessibilityAuditTests`, `StartupReadinessMarkerTests`, settings assertions in
  `RedesignedSurfacesTests` (app/component level).
- Real app: `UnoRoleMatrixTests` (navigation per permission bundle), `UnoNarrowWindowTests` (1024×640 operability),
  `UnoVatPolicyAndCheckoutEdgeTests` (VAT mode + restart), `UnoReceiptPrinterEndpointTests` (adapter + queue). Run with
  `POS_RUN_UNO_E2E=1`; a skipped test is **NOT RUN**.
- Core: `VatSettingsTests`, `WorkShiftSchedulerTests`, `HardwareSupportTests`, `SupportDiagnosticsTests`,
  `VietnameseEncodingTests`.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No independent clean-machine visual pass, no screen-reader sign-off on real hardware, and no 200% DPI review. Physical receipt
printing is unresolved on the development printer (jobs spool successfully, paper stays blank), so US34-10's paper check is
open.
