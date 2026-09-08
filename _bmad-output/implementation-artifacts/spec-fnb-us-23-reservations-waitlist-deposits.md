---
title: 'FnB US-23 reservations, waitlist, and deposits'
type: 'feature'
created: '2026-09-08'
status: 'completed'
review_loop_iteration: 1
baseline_commit: '370e472b9e1e24a30e64398d8253af4c0269b5a8'
context:
  - 'AGENTS.md'
  - '_bmad-output/specs/spec-fnb-market-gap-roadmap/stories.md'
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** Reception and management staff cannot schedule tables, manage walk-in demand, or account safely for customer deposits. This causes table conflicts, lost waitlist context, no-show risk, and deposit money being confused with sales revenue.

**Approach:** Add an offline-first reservation workspace with a daily timeline, waitlist, protected conflict overrides, check-in to the existing sales/table flow, and an immutable deposit-liability ledger that can be applied, refunded, or forfeited without changing sales revenue incorrectly.

## Boundaries & Constraints

**Always:** Persist booking, status, conflict-override, and deposit events locally and idempotently; store actor/time/reason references; mask phone numbers in list/search results; use explicit reservation permissions; use `PosDatePicker`, `PosCombobox`, and Shadcn form/dialog components; keep paid orders/payment and ledger history immutable; preserve deposits across restart and backup; run real focused WebView E2E and update the feature matrix.

**Ask First:** Any destructive schema migration, change to existing paid-order totals, deletion of financial history, or expansion into online booking, customer notifications, recurring bookings, multi-store synchronization, or payment-provider integrations.

**Never:** Count a received deposit as sales revenue; represent a deposit as a discount; permit overlapping-table override without permission and a reason; silently over-apply, double-refund, or double-forfeit a deposit; expose full phone numbers in timeline/search cards; mark US-23 Done with skipped E2E tests.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|--------------|---------------------------|----------------|
| Booking lifecycle | Valid interval, party, contact, optional area/table/source/note | Create/edit and transition through Booked, Confirmed, Arrived, Seated, Completed, Cancelled, or NoShow with audit | Reject invalid interval, party size, contact, or illegal transition without mutation |
| Table conflict | Active bookings overlap on the same table | Warn and block normally; authorized override requires a non-empty reason and is audited | Unauthorized/missing-reason override fails closed |
| Waitlist | Walk-in contact, party size, arrival time, optional area/note | Queue by arrival, support search and conversion to seated booking/bill | Preserve original waitlist and transition audit |
| Check-in | Arrived/confirmed guest and an available table | Attach reservation/customer/table context to the cart, occupy the table, and open the sales flow | Reject archived/unavailable table unless a separately authorized conflict override is recorded |
| Deposit lifecycle | Positive integer VND receipt by cash or manual electronic method | Create immutable liability entries; available balance equals receipts minus applications/refunds/forfeits | Idempotent retries do not duplicate entries; disallow amount above available balance |
| Deposit application | Checked-in reservation with available deposit and a paid checkout | Add deposit credit as a payment allocation and atomically apply only the used amount; order revenue remains full order value | Payment failure leaves liability available and order unpaid |
| Restart | Existing bookings, waitlist, audit, and deposit balances | Reload identical operational and financial state | Corrupt/invalid rows fail visibly rather than being guessed |

</frozen-after-approval>

## Code Map

- `src/Pos.Core/DiningTables.cs` -- existing area/table records, statuses, snapshots, and table-store contract reused by conflict checks and check-in.
- `src/Pos.Core/Payment.cs`, `src/Pos.Core/Cart.cs`, `src/Pos.Core/OpenBills.cs` -- extend snapshot/payment context so a checked-in reservation and deposit survive bill persistence and checkout recovery.
- `src/Pos.Core/Authentication.cs`, `src/Pos.Data/SqliteAuthenticationStore.cs` -- add reservation view/manage/override/deposit claims and idempotent role migration.
- `src/Pos.Data/SqliteOrderStore.cs` -- existing atomic paid-order transaction; reservation deposit application must join this transaction.
- `src/Pos.Core/CashManagement.cs`, `src/Pos.Data/SqliteCashManagementStore.cs` -- record cash deposit receipts/refunds in drawer expectations while keeping them outside sales revenue.
- `src/Pos.App/Components/Pages/OpenBills.razor`, `OrderScreen.razor`, `Checkout.razor` -- established table assignment, open-bill, payment recovery, and compact page patterns.
- `src/Pos.App/Components/Layout/NavMenu.razor`, `src/Pos.App/MauiProgram.cs` -- protected route discovery and SQLite/service registration.
- `tests/Pos.E2E.Tests/WebViewFeatureFixture.cs` -- real WebView helpers including `PickDate`, restart, login, table setup, and checkout flows.

## Tasks & Acceptance

**Execution:**
- [x] `src/Pos.Core/Reservations.cs` -- define validated reservation/waitlist models, legal status transitions, overlap rules, immutable audit/liability entries, balances, service contracts, and permission enforcement.
- [x] `src/Pos.Data/SqliteReservationStore.cs` -- implement indexed additive SQLite schema, idempotent writes, overlap queries, timeline/search, transitions, and deposit ledger operations.
- [x] `src/Pos.Core/{Authentication.cs,Cart.cs,OpenBills.cs,Payment.cs,CashManagement.cs}` and matching SQLite stores -- persist reservation context; add deposit-credit allocation and cash-liability movements; apply deposits atomically with paid checkout.
- [x] `src/Pos.App/Components/Pages/Reservations.razor` -- build responsive daily timeline, masked search, waitlist, editor/status/deposit dialogs, conflict warning/override, and check-in actions using the shared visual system.
- [x] `src/Pos.App/{MauiProgram.cs,Components/Layout/NavMenu.razor}` -- register authorized services and expose the permission-gated route.
- [x] `tests/Pos.Core.Tests/ReservationTests.cs` and relevant App contract tests -- cover validation, transitions, overlap authorization, idempotency, accounting, atomic checkout, masking, and restart persistence.
- [x] `tests/Pos.E2E.Tests/WebViewReservationTests.cs`, `COVERAGE.md`, `_bmad-output/feature-matrix.md` -- verify create/edit/search, conflict override, waitlist/check-in, deposit application/refund/forfeit, permission denial, restart, and narrow layout; record truthful evidence.

**Acceptance Criteria:**
- Given authorized staff, when they manage bookings or a walk-in queue, then all required fields, optional table/area context, statuses, masked lookup, timeline ordering, and audit history work offline and survive restart.
- Given an overlapping table interval, when a normal user saves it, then no mutation occurs; when an override-authorized user supplies a reason, then the booking and override audit are saved.
- Given a guest checks in, when a valid table is selected, then the app opens the sales flow with reservation/customer/table context and can persist an open bill.
- Given a deposit, when it is received, applied, refunded, or forfeited, then the immutable liability balance and cash drawer effect reconcile, sales revenue excludes receipt/forfeit, and retries are exactly once.
- Given a paid checkout using deposit credit, when any atomic commit step fails, then neither the order nor deposit application is committed.

## Spec Change Log

- 2026-09-08: Implemented US-23 and completed an adversarial review pass. Hardened reservation edit invariants, deposit idempotency payload matching, electronic-reference validation, deposit-application authorization, reserved order-code sequencing, non-destructive reasoned cancel/no-show UI, active-cart check-in protection, and checkout initialization stability.

## Design Notes

Treat deposits as liabilities with a dedicated ledger. `DepositCredit` may be a successful payment line for receipt/payment breakdown, but it never reduces the cart/order total. The paid-order SQLite transaction consumes the referenced available liability amount; cash receipt/refund movements affect expected drawer cash, while application/forfeit are non-cash and remain outside sales reporting.

## Verification

**Commands:**
- `dotnet test tests/Pos.Core.Tests/Pos.Core.Tests.csproj --no-restore --filter Reservation` -- all domain, SQLite, authorization, accounting, restart, and rollback tests pass.
- `dotnet test tests/Pos.App.Tests/Pos.App.Tests.csproj --no-restore` -- all component/design contracts pass.
- `dotnet build src/Pos.App/Pos.App.csproj -c Debug --no-restore` -- succeeds with zero warnings/errors.
- `POS_RUN_WEBVIEW_E2E=1 dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-restore --filter "FullyQualifiedName~WebViewReservationTests|FullyQualifiedName~Cashier_has_no_privileged_navigation_and_direct_route_is_denied&Name~reservations" --logger "trx;LogFileName=us23-focused-final.trx"` -- real functional and cashier-denial tests: 3 passed, 0 failed, 0 skipped.
- `POS_RUN_WEBVIEW_E2E=1 dotnet test tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj --no-restore --filter Name~Surface_reservations --logger "trx;LogFileName=us23-responsive-a11y.trx"` -- 320/390/1024/1440 responsive and accessibility audits: 4 passed, 0 failed, 0 skipped.
- Full Core suite: 245 passed, 0 failed, 0 skipped; full App suite: 77 passed, 0 failed, 0 skipped; Debug app build: 0 warnings/errors.
