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
| Opening cash input and validation | `_bmad-output/planning-artifacts/epics.md` Story 2.2; `_bmad-output/specs/spec-role-based-login/SPEC.md` | `_bmad-output/implementation-artifacts/spec-2-2-opening-cash-input-and-validation.md` | Done | Shift opening now accepts only exact nonnegative integer VND amounts and rejects malformed, decimal, scientific, mixed-text, and out-of-range values without saving a work session. |
| Configurable automatic shift selection | `_bmad-output/specs/spec-configurable-auto-shift-selection/SPEC.md`; `stories.md` | `_bmad-output/implementation-artifacts/spec-configurable-auto-shift-selection.md`; `src/Pos.Core/Authentication.cs`; `src/Pos.Data/SqliteCatalogStore.cs`; `src/Pos.App/Components/Pages/OpenShift.razor`; `src/Pos.App/Components/Pages/Settings.razor`; `tests/Pos.Core.Tests/WorkShiftSchedulerTests.cs` | In progress | Implemented local foundation: configured shift templates in settings, default shifts, current-time auto-selection on opening-shift screen, no-match messaging, active overlap validation, overnight business-date calculation, settings UI edit/save/reset, and focused scheduler tests. Remaining: richer work-session shift snapshot fields and arbitrary add/remove shift rows in UI. |
| Role-based login, permissions, account administration, and work shifts | `_bmad-output/specs/spec-role-based-login/SPEC.md`; `_bmad-output/planning-artifacts/epics.md` | Done artifacts for Stories 1.1–1.5 and 2.1–2.2; UI artifact for role/permission editors | Partial | Core login/session, shift gate, and strict opening-cash validation are done. Some broader planned epic items may not have dedicated done artifacts in this matrix. |
| Dialog-based role and permission editors | `AGENTS.md` UI consistency rules; user-management UI work | `_bmad-output/implementation-artifacts/spec-dialog-based-role-permission-editors.md` | Done | Converts account/role permission editors to compact Shadcn dialogs. |
| Transaction-history calendar/date filtering | Transaction history implementation artifact | `_bmad-output/implementation-artifacts/spec-fix-transaction-history-calendar-filter.md` | Done | Calendar and date filter fix marked done; review artifacts also exist. |
| Configurable VAT and menu management | `_bmad-output/specs/spec-vat-menu-management/SPEC.md` | `_bmad-output/implementation-artifacts/spec-vat-menu-management.md` | Done | Reviewed and approved: persisted 0–100% VAT, immutable VAT snapshots, SQLite product catalog, one-time seed, owner menu management, availability/archive behavior, and focused tests passed. |
| Redesign menu management, checkout, and order details | UI redesign implementation artifact | `_bmad-output/implementation-artifacts/spec-redesign-menu-checkout-order-dialog.md` | Done | Completed responsive menu discovery/editing, redesigned checkout payment desk/summary rail, and shared order detail dialog for Orders and Transaction History. |
| Configurable menu, product options, and combos | `_bmad-output/specs/spec-configurable-menu/SPEC.md`; `stories.md` | `_bmad-output/implementation-artifacts/spec-configurable-menu.md` | Done | Reusable categories/options, product assignments, product configurator, per-line notes, immutable configured order snapshots, and combo setup/sales are implemented. |
| Receipt printing and e-invoice completion | `_bmad-output/specs/spec-receipt-printing-and-einvoice/SPEC.md`; `stories.md` | `_bmad-output/implementation-artifacts/spec-receipt-printing-and-einvoice.md`; `_bmad-output/implementation-artifacts/review-summary-receipt-printing-and-einvoice.md` | Done | Durable receipt snapshot, print jobs, reprint/e-invoice workflow, settings, checkout/history/detail wiring, and tests are implemented. |
| Multi-method payment | `_bmad-output/specs/spec-multi-method-payment/SPEC.md`; `stories.md` | `_bmad-output/implementation-artifacts/spec-multi-method-payment.md`; `src/Pos.Core/Payment.cs`; `src/Pos.Core/Order.cs`; `src/Pos.Data/SqliteOrderStore.cs`; `src/Pos.App/Components/Pages/Checkout.razor`; `src/Pos.App/Components/Pages/Settings.razor`; `tests/Pos.Core.Tests/PaymentTests.cs`; `tests/Pos.Core.Tests/SqliteOrderStoreTests.cs` | Partial | Implemented offline/manual v1 plus local dynamic VietQR attempt flow: cash tender/change, manual QR/card/e-wallet with reference, cash+QR split, dynamic QR for split remainder, payment sessions/lines/attempts, safe QR payload metadata, pending/unknown status handling, same-attempt manual resolution, stale split QR amount rejection, idempotency/concurrency persistence, configurable enabled methods, save-before-print checkout, receipt/history payment-line snapshots, and cash-drawer-after-save hook. Remaining: verifiable provider polling/callbacks, MoMo/ZaloPay/VNPay adapters, integrated EDC adapters, provider secrets, durable drawer audit log, and reconciliation UI. |
| Discounts, coupons, promotions, and loyalty | `_bmad-output/specs/spec-discounts-coupons-promotions/SPEC.md`; `stories.md` | `_bmad-output/implementation-artifacts/spec-discounts-coupons-promotions.md`; `src/Pos.Core/Discounts.cs`; `src/Pos.Core/Cart.cs`; `src/Pos.Core/Order.cs`; `src/Pos.Data/SqliteDiscountStore.cs`; `src/Pos.App/Components/Pages/OrderScreen.razor`; `src/Pos.App/Components/Pages/Checkout.razor`; `tests/Pos.Core.Tests/DiscountsTests.cs` | In progress | Local foundation continued: manual percentage/fixed discounts, permission claims, deterministic allocation, net-before-VAT totals, payment snapshot invalidation, paid-order/SQLite/receipt/order-detail snapshots, compact discount dialog, coupon validate/reserve/release/consume lifecycle primitives, permission-gated member lookup with phone masking, immutable/idempotent loyalty ledger reserve/commit/release primitives, durable SQLite customer/coupon/loyalty/promotion/audit stores, cashier-facing member lookup attach/detach UI with points display, deterministic automatic promotion evaluation, atomic paid-order coupon consumption/loyalty commit/earn rollback semantics, and protected promotion configuration UI. Credential-based manager approval and source-specific daily reporting are implemented. Remaining: cashier coupon/redemption checkout wiring, automatic promotion application to the live cart, complete lifecycle/approval audit emission, and non-skipped E2E acceptance. Local review hardened SQLite loyalty reservation completion against double release and post-release paid-save. |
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
| `_bmad-output/implementation-artifacts/spec-2-2-opening-cash-input-and-validation.md` | Done | Story 2.2: Opening Cash Input and Validation |
| `_bmad-output/implementation-artifacts/spec-configurable-auto-shift-selection.md` | In progress | Configurable automatic shift selection foundation |
| `_bmad-output/implementation-artifacts/spec-dialog-based-role-permission-editors.md` | Done | Dialog-based role and permission editors |
| `_bmad-output/implementation-artifacts/spec-fix-transaction-history-calendar-filter.md` | Done | Fix transaction history calendar and date filtering |
| `_bmad-output/implementation-artifacts/spec-vat-menu-management.md` | Done | Configurable VAT and menu management |
| `_bmad-output/implementation-artifacts/spec-redesign-menu-checkout-order-dialog.md` | Done | Redesign menu management, checkout, and order details |
| `_bmad-output/implementation-artifacts/spec-configurable-menu.md` | Done | Configurable menu, product options, and combos |
| `_bmad-output/implementation-artifacts/spec-receipt-printing-and-einvoice.md` | Done | Receipt printing and e-invoice completion flow |
| `_bmad-output/implementation-artifacts/spec-multi-method-payment.md` | In progress | Multi-method payment provider-attempt foundation |
| `_bmad-output/implementation-artifacts/spec-discounts-coupons-promotions.md` | In progress | Discounts, coupons lifecycle, promotions, loyalty, customer lookup and ledger foundation |
| `_bmad-output/implementation-artifacts/spec-close-shift-revenue-report.md` | Done | Close shift and shift revenue report |
| `_bmad-output/implementation-artifacts/spec-end-of-day-revenue-report.md` | Done | Protected daily revenue dashboard, breakdowns, filters and CSV export |

## Spec inventory

| Spec | Product area | Implementation status |
|---|---|---|
| `_bmad-output/specs/spec-role-based-login/SPEC.md` | Authentication, roles, permissions, account administration, work shifts | Partial / multiple done artifacts |
| `_bmad-output/specs/spec-configurable-auto-shift-selection/SPEC.md` | Configurable shift templates and automatic shift selection by current local time | In progress |
| `_bmad-output/specs/spec-vat-menu-management/SPEC.md` | VAT settings and menu/product management | Done |
| `_bmad-output/specs/spec-configurable-menu/SPEC.md` | Menu configuration, options, combos | Done |
| `_bmad-output/specs/spec-receipt-printing-and-einvoice/SPEC.md` | Receipt printing and e-invoice | Done |
| `_bmad-output/specs/spec-multi-method-payment/SPEC.md` | Cash, QR/e-wallet, EDC/card, split payment | Partial / in progress |
| `_bmad-output/specs/spec-discounts-coupons-promotions/SPEC.md` | Percentage/fixed discounts, coupons, promotions, member lookup and loyalty points | In progress |
| `_bmad-output/specs/spec-close-shift-revenue-report/SPEC.md` | Close shift and shift revenue report | Done |
| `_bmad-output/specs/spec-end-of-day-revenue-report/SPEC.md` | End-of-day revenue report | Done |
