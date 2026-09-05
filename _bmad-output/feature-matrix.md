# Feature Matrix — Planned vs Implemented

_Last updated: 2026-09-05_

## Status legend

- **Done** — implementation artifact is marked `status: done`.
- **Review** — implementation artifact is marked `status: review`; treated as implemented but awaiting/under review.
- **In progress** — implementation artifact is marked `status: in-progress`.
- **Specified** — BMAD SPEC exists, but no matching implementation artifact is marked done/review/in-progress.
- **Partial** — parent capability exists, but only a subset has done implementation artifacts.

## Product feature matrix

| Feature / capability | Requirement source | Implementation evidence | Status | Notes |
|---|---|---|---|---|
| First-run administrator setup | `_bmad-output/planning-artifacts/epics.md` Story 1.1; `_bmad-output/specs/spec-role-based-login/SPEC.md` | `_bmad-output/implementation-artifacts/spec-1-1-first-run-administrator-setup.md` | Done | Fresh database setup gate, initial admin creation, password rules, atomic first-user protection. |
| Offline local login | `_bmad-output/planning-artifacts/epics.md` Story 1.2; `_bmad-output/specs/spec-role-based-login/SPEC.md` | `_bmad-output/implementation-artifacts/spec-1-2-local-login-with-secure-credential-verification.md` | Done | Username/password validation, generic failures, secure hash verification and rehash. |
| Failed-login throttling | `_bmad-output/planning-artifacts/epics.md` Story 1.3; `_bmad-output/specs/spec-role-based-login/SPEC.md` | `_bmad-output/implementation-artifacts/spec-1-3-failed-login-throttling.md` | Done | Local throttle/lockout for repeated invalid login attempts. |
| Authenticated session and logout | `_bmad-output/planning-artifacts/epics.md` Story 1.4; `_bmad-output/specs/spec-role-based-login/SPEC.md` | `_bmad-output/implementation-artifacts/spec-1-4-authenticated-application-session-and-logout.md` | Done | In-process identity/session context and logout cleanup. |
| Deactivated-account rejection | `_bmad-output/planning-artifacts/epics.md` Story 1.5; `_bmad-output/specs/spec-role-based-login/SPEC.md` | `_bmad-output/implementation-artifacts/spec-1-5-deactivated-account-login-rejection.md` | Done | Blocks inactive accounts from login and active-session access. |
| Required shift opening gate | `_bmad-output/planning-artifacts/epics.md` Story 2.1; `_bmad-output/specs/spec-role-based-login/SPEC.md` | `_bmad-output/implementation-artifacts/spec-2-1-required-shift-opening-gate.md` | Done | Authenticated users must choose a shift before protected routes. |
| Role-based login, permissions, account administration, and work shifts | `_bmad-output/specs/spec-role-based-login/SPEC.md`; `_bmad-output/planning-artifacts/epics.md` | Done artifacts for Stories 1.1–1.5 and 2.1; UI artifact for role/permission editors | Partial | Core login/session and shift gate are done. Some broader planned epic items may not have dedicated done artifacts in this matrix. |
| Dialog-based role and permission editors | `AGENTS.md` UI consistency rules; user-management UI work | `_bmad-output/implementation-artifacts/spec-dialog-based-role-permission-editors.md` | Done | Converts account/role permission editors to compact Shadcn dialogs. |
| Transaction-history calendar/date filtering | Transaction history implementation artifact | `_bmad-output/implementation-artifacts/spec-fix-transaction-history-calendar-filter.md` | Done | Calendar and date filter fix marked done; review artifacts also exist. |
| Configurable VAT and menu management | `_bmad-output/specs/spec-vat-menu-management/SPEC.md` | `_bmad-output/implementation-artifacts/spec-vat-menu-management.md` | Done | Reviewed and approved: persisted 0–100% VAT, immutable VAT snapshots, SQLite product catalog, one-time seed, owner menu management, availability/archive behavior, and focused tests passed. |
| Redesign menu management, checkout, and order details | UI redesign implementation artifact | `_bmad-output/implementation-artifacts/spec-redesign-menu-checkout-order-dialog.md` | Done | Completed responsive menu discovery/editing, redesigned checkout payment desk/summary rail, and shared order detail dialog for Orders and Transaction History. |
| Configurable menu, product options, and combos | `_bmad-output/specs/spec-configurable-menu/SPEC.md`; `stories.md` | `_bmad-output/implementation-artifacts/spec-configurable-menu.md` | Done | Reusable categories/options, product assignments, product configurator, per-line notes, immutable configured order snapshots, and combo setup/sales are implemented. |
| Receipt printing and e-invoice completion | `_bmad-output/specs/spec-receipt-printing-and-einvoice/SPEC.md`; `stories.md` | `_bmad-output/implementation-artifacts/spec-receipt-printing-and-einvoice.md`; `_bmad-output/implementation-artifacts/review-summary-receipt-printing-and-einvoice.md` | Done | Durable receipt snapshot, print jobs, reprint/e-invoice workflow, settings, checkout/history/detail wiring, and tests are implemented. |
| Multi-method payment | `_bmad-output/specs/spec-multi-method-payment/SPEC.md`; `stories.md` | `src/Pos.Core/Payment.cs`; `src/Pos.Core/Order.cs`; `src/Pos.Data/SqliteOrderStore.cs`; `src/Pos.App/Components/Pages/Checkout.razor`; `src/Pos.App/Components/Pages/Settings.razor`; `tests/Pos.Core.Tests/PaymentTests.cs`; `tests/Pos.Core.Tests/SqliteOrderStoreTests.cs` | Partial | Implemented offline/manual v1: cash tender/change, manual QR/card/e-wallet with reference, cash+QR split, payment sessions/lines/attempts, idempotency/concurrency persistence, configurable enabled methods, save-before-print checkout, receipt/history payment-line snapshots, and cash-drawer-after-save hook. Remaining: real dynamic QR/provider/EDC adapters, callback/polling UI, provider secrets, and durable drawer audit log. |
| Discounts, coupons, promotions, and loyalty | `_bmad-output/specs/spec-discounts-coupons-promotions/SPEC.md`; `stories.md` | `_bmad-output/implementation-artifacts/spec-discounts-coupons-promotions.md`; `src/Pos.Core/Discounts.cs`; `src/Pos.Core/Cart.cs`; `src/Pos.Core/Order.cs`; `src/Pos.App/Components/Pages/OrderScreen.razor`; `src/Pos.App/Components/Pages/Checkout.razor`; `tests/Pos.Core.Tests/DiscountsTests.cs` | In progress | First local foundation implemented: manual percentage/fixed discounts, permission claims, deterministic allocation, net-before-VAT totals, payment snapshot invalidation, paid-order/SQLite/receipt/order-detail snapshots, and compact discount dialog. Remaining: durable coupon lifecycle, automatic campaign management/evaluation, member lookup store, loyalty transactions, manager credential approval, audit store, and source-specific reporting. |
| Close shift and shift revenue report | `_bmad-output/specs/spec-close-shift-revenue-report/SPEC.md`; `stories.md` | `_bmad-output/implementation-artifacts/spec-close-shift-revenue-report.md` | Done | Current-shift close flow, system/actual cash comparison, immutable shift report history/export, and tests are implemented. |
| End-of-day revenue report | `_bmad-output/specs/spec-end-of-day-revenue-report/SPEC.md`; `stories.md` | `_bmad-output/implementation-artifacts/spec-end-of-day-revenue-report.md` | Done | Protected local dashboard with daily totals, product/employee/shift/payment breakdowns, filters, refresh, CSV export, explicit local-only status, and truthful inventory-unavailable state. |

## Implementation artifact summary

| Artifact | Status | Feature |
|---|---:|---|
| `_bmad-output/implementation-artifacts/spec-1-1-first-run-administrator-setup.md` | Done | Story 1.1: First-Run Administrator Setup |
| `_bmad-output/implementation-artifacts/spec-1-2-local-login-with-secure-credential-verification.md` | Done | Story 1.2: Local Login with Secure Credential Verification |
| `_bmad-output/implementation-artifacts/spec-1-3-failed-login-throttling.md` | Done | Story 1.3: Failed Login Throttling |
| `_bmad-output/implementation-artifacts/spec-1-4-authenticated-application-session-and-logout.md` | Done | Story 1.4: Authenticated Application Session and Logout |
| `_bmad-output/implementation-artifacts/spec-1-5-deactivated-account-login-rejection.md` | Done | Story 1.5: Deactivated Account Login Rejection |
| `_bmad-output/implementation-artifacts/spec-2-1-required-shift-opening-gate.md` | Done | Story 2.1: Required Shift Opening Gate |
| `_bmad-output/implementation-artifacts/spec-dialog-based-role-permission-editors.md` | Done | Dialog-based role and permission editors |
| `_bmad-output/implementation-artifacts/spec-fix-transaction-history-calendar-filter.md` | Done | Fix transaction history calendar and date filtering |
| `_bmad-output/implementation-artifacts/spec-vat-menu-management.md` | Done | Configurable VAT and menu management |
| `_bmad-output/implementation-artifacts/spec-redesign-menu-checkout-order-dialog.md` | Done | Redesign menu management, checkout, and order details |
| `_bmad-output/implementation-artifacts/spec-configurable-menu.md` | Done | Configurable menu, product options, and combos |
| `_bmad-output/implementation-artifacts/spec-receipt-printing-and-einvoice.md` | Done | Receipt printing and e-invoice completion flow |
| `_bmad-output/implementation-artifacts/spec-discounts-coupons-promotions.md` | In progress | Discounts, coupons, promotions, and loyalty foundation |
| `_bmad-output/implementation-artifacts/spec-close-shift-revenue-report.md` | Done | Close shift and shift revenue report |
| `_bmad-output/implementation-artifacts/spec-end-of-day-revenue-report.md` | Done | Protected daily revenue dashboard, breakdowns, filters and CSV export |

## Spec inventory

| Spec | Product area | Implementation status |
|---|---|---|
| `_bmad-output/specs/spec-role-based-login/SPEC.md` | Authentication, roles, permissions, account administration, work shifts | Partial / multiple done artifacts |
| `_bmad-output/specs/spec-vat-menu-management/SPEC.md` | VAT settings and menu/product management | Done |
| `_bmad-output/specs/spec-configurable-menu/SPEC.md` | Menu configuration, options, combos | Done |
| `_bmad-output/specs/spec-receipt-printing-and-einvoice/SPEC.md` | Receipt printing and e-invoice | Done |
| `_bmad-output/specs/spec-multi-method-payment/SPEC.md` | Cash, QR/e-wallet, EDC/card, split payment | Partial |
| `_bmad-output/specs/spec-discounts-coupons-promotions/SPEC.md` | Percentage/fixed discounts, coupons, promotions, member lookup and loyalty points | In progress |
| `_bmad-output/specs/spec-close-shift-revenue-report/SPEC.md` | Close shift and shift revenue report | Done |
| `_bmad-output/specs/spec-end-of-day-revenue-report/SPEC.md` | End-of-day revenue report | Done |
