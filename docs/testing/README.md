# Manual feature testing

**Applies to:** current development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA · **Last verified:** not yet dry-run by a non-author

The [`features`](features/) folder holds the UAT guides for the capabilities that currently exist in the product. They
cover the roadmap features plus the platform guides that used to be missing from the manual list: US-00, US-31, US-32,
US-33 and US-34. Every guide uses synthetic data and checks the happy path, invalid/boundary input, disabled or
unavailable states, permission denial, restart/offline behaviour, failure/retry/recovery, persisted report or audit
effects, and cleanup. Sample accounts and roles for preparing a UAT database are listed in
[`TEST-ACCOUNTS.md`](TEST-ACCOUNTS.md), and the current automated evidence is summarised in
[`UNO-E2E-STATUS.md`](UNO-E2E-STATUS.md).

**Not sure where to start?** Run the short, risk-ordered [beta smoke checklist](BETA-SMOKE-CHECKLIST.md) first; it
links into the detailed guides below.

## Static analysis and property tests

Two local tools back the UI contracts, so a layout or encoding rule can be checked without a manual pass:

- `slopwatch analyze` (local tool, `.config/dotnet-tools.json`, baseline `.slopwatch/baseline.json`) fails on newly
  introduced LLM-style slop: empty catch blocks, disabled tests, suppressed warnings, suspicious test delays and
  project-file churn. Run `slopwatch init --force` only when the current state is deliberately accepted.
- Property tests with CsCheck (`tests/Pos.Core.Tests/ReceiptLayoutPropertyTests.cs`) generate inputs instead of one
  example: receipt lines must fit the paper, CP1258 output must stay re-encodable, and an incapable code page must
  fall back to ASCII.

Page scrolling is contractual: `UnoLayoutScrollContractTests` scans every `*Page.xaml` and fails a page scroller that
allows horizontal scrolling or an unbounded nested scroller, `UnoLayoutScrollTests` checks the real shell at
terminal widths, and `UnoLanNavigationRoleTests` keeps the two LAN entries on their own role (a Client joins a server,
a Server pairs waiter devices).

## Guide order for a full manual regression

The order below follows the app from first start to release gate. Use it on a clean profile and database: install and
start, configure the platform, run sales, check the back office, then close out offline reconciliation, distribution and
the quality gates.

| Order | Feature | When to test it in the start-up/operational flow |
|---:|---|---|
| 1 | [US-20 — Installer, update, rollback and licence](features/US-20-DISTRIBUTION-LICENSE.md) | Before opening the app: installation, identity, data path, licence/grace. |
| 2 | [US-30 — Documentation, UAT, training and deployment](features/US-30-DOCUMENTATION.md) | Prepare test accounts, configuration, backup/runbook and the dry-run checklist. |
| 3 | [US-00 — Start-up, setup, sign-in, session and open shift](features/US-00-STARTUP-AUTH-SESSION-SHIFT.md) | First launch: administrator setup, sign-in/sign-out, route gating, open shift. |
| 4 | [US-31 — Users, roles and permissions](features/US-31-USER-ROLE-ADMINISTRATION.md) | Create the UAT roles/accounts before testing permission denial. |
| 5 | [US-34 — Settings, navigation, UI contract and accessibility](features/US-34-SETTINGS-NAVIGATION-UI-ACCESSIBILITY.md) | Navigation/settings/shared-UI smoke before going deeper into the domain. |
| 6 | [US-15 — Backup, restore and data export](features/US-15-BACKUP-RESTORE.md) | Confirm the backup/restore baseline before importing or changing large data sets. |
| 7 | [US-26 — Data import and onboarding](features/US-26-DATA-ONBOARDING.md) | Load sample or go-live data when it is not entered by hand. |
| 8 | [US-32 — Menu, catalogue, VAT, options and combos](features/US-32-MENU-CATALOG-OPTIONS-COMBOS-VAT.md) | Create the base catalogue before selling. |
| 9 | [US-01 — Tables and areas](features/US-01-DINING-TABLES.md) | Configure the first areas/tables after setup and sign-in. |
| 10 | [US-21 — Hardware and support diagnostics](features/US-21-HARDWARE-SUPPORT.md) | Configure and check printer, label, cash drawer and the support bundle. |
| 11 | [US-08 — Ingredient inventory](features/US-08-INVENTORY.md) | Create ingredients, opening stock and units. |
| 12 | [US-10 — Suppliers, purchasing and cost](features/US-10-PURCHASING-COSTING.md) | Create suppliers and purchase receipts so stock and cost exist. |
| 13 | [US-09 — Recipes and automatic stock deduction](features/US-09-RECIPES.md) | Attach recipes to products/options before selling. |
| 14 | [US-11 — Stock alerts and blocking](features/US-11-STOCK-ALERTS.md) | Check low/out-of-stock handling before checkout. |
| 15 | [US-06 — Customers](features/US-06-CUSTOMERS.md) | Create and search a customer before attaching one to an order. |
| 16 | [US-07 — Loyalty and membership tiers](features/US-07-LOYALTY.md) | Configure points and tiers once customers exist. |
| 17 | [US-24 — Price books and service charges](features/US-24-CONTEXTUAL-PRICING.md) | Set prices and surcharges before creating orders. |
| 18 | [US-27 — Promotions, coupons and live loyalty](features/US-27-LIVE-PROMOTIONS.md) | Create live coupons/promotions before checkout. |
| 19 | [US-23 — Reservations, waitlist and deposits](features/US-23-RESERVATIONS.md) | Create a reservation/deposit before opening a bill at that table. |
| 20 | [US-33 — Sales, checkout, orders, history and receipts](features/US-33-SALES-CHECKOUT-ORDERS-HISTORY-RECEIPTS.md) | Verify baseline counter sales before advanced bill/payment flows. |
| 21 | [US-02 — Bill transfer, merge and split](features/US-02-BILL-OPERATIONS.md) | Operate open bills: transfer, merge and split before payment. |
| 22 | [US-04 — Cup labels](features/US-04-CUP-LABELS.md) | Print labels for lines/cart after choosing products and options. |
| 23 | [US-13 — Table QR self-ordering](features/US-13-TABLE-QR-SELF-ORDER.md) | A guest orders from the table; staff approve it into a bill. |
| 24 | [US-28 — LAN mobile waiter](features/US-28-MOBILE-WAITER.md) | Staff order at the table from a secondary device. |
| 25 | [US-14 — Delivery/online orders](features/US-14-ONLINE-ORDERS.md) | Receive and map external-channel orders into the POS. |
| 26 | [US-25 — Integrated payments and reconciliation](features/US-25-PAYMENT-RECONCILIATION.md) | Provider payments, callback/polling and the exception queue. |
| 27 | [US-19 — Production e-invoice](features/US-19-EINVOICE.md) | Issue, retry and correct invoices after a paid order. |
| 28 | [US-16 — Cancellation and refund](features/US-16-FINANCIAL-CORRECTIONS.md) | Correct a paid order and check the chained reversal. |
| 29 | [US-17 — Cash ledger and paid in/out](features/US-17-CASH-LEDGER.md) | Paid-in/out, refund/change entries and close-shift reconciliation. |
| 30 | [US-05 — Item, option and shift reports](features/US-05-PERFORMANCE-REPORTS.md) | Compare revenue, top items and payment mix once sales data exists. |
| 31 | [US-18 — Crash recovery and idempotency](features/US-18-CRASH-RECOVERY.md) | Restart and fault injection once cart/bill/payment/ledger data exists. |
| 32 | [US-29 — Attendance, scheduling and workforce reports](features/US-29-WORKFORCE.md) | Check workforce once users, shifts and basic operations are stable. |
| 33 | [US-22 — Release quality and security gate](features/US-22-RELEASE-GATE.md) | Run last, to collect evidence, waivers and the release decision. |

Beyond US-01→US-30 there are two extra guides: the [licence portal website](features/LICENSE-PORTAL-WEBSITE.md) and
[branch reports offline](features/BRANCH-REPORTS-OFFLINE.md). The [Commercial account registration](features/COMMERCIAL-ACCOUNT-REGISTRATION.md)
guide was **retired on 2026-09-11** together with the Commercial platform: every case in it is `BLOCKED` and it is not
evidence of anything.

## How to run a guide and track progress

Every current feature guide follows the same execution checklist:

1. Open the guide in the order given above and fill in `App version/commit`, `Database/profile`, `Tester` and
   `Date/time`.
2. Check the prerequisites and prepared synthetic data. Never use real customer data.
3. Run every line that has an ID (`US00-01`, `US01-01`, …) in order and set exactly one status immediately:
   - `PASS` — executed by hand on the recorded build/profile and it worked;
   - `FAIL` — wrong result; record an issue and evidence;
   - `BLOCKED` — cannot run because of a missing dependency/config/hardware; record the blocker;
   - `NOT RUN` — not executed;
   - `RETEST REQUIRED` — the old `PASS` is no longer valid because related code, configuration, permission or shared UI changed.
4. Put redacted screenshots/logs or the issue reference in the case's **Evidence / Issue** cell, not only in a summary at
   the end of the feature.
5. For automation, run the focused Uno E2E group with `POS_RUN_UNO_E2E=1` (see
   [`UNO-E2E-STATUS.md`](UNO-E2E-STATUS.md)). A skipped test counts as "not run", and an automated pass never turns a
   manual case into `PASS` on its own.
6. Finish the affected cases and the cleanup before moving to the next guide.
7. A person who is not the feature author dry-runs the guide on a clean profile/database. Do not mark a feature `Done` or
   the release `GO` while signatures, provider/hardware evidence or clean-machine evidence are still missing.

## Drift control

Run `powershell -File scripts/test-documentation.ps1`. The gate requires all 30 mandatory roadmap guides, accepts extra
platform guides, and checks metadata/sections/scenarios, a **per-case progress table with ID + status + evidence**,
valid local links, a complete literal environment-key catalogue, and the absence of suspicious secret assignments.
Results are written under `artifacts/documentation-gate/`, and the release gate collects them as mandatory evidence.

Automated coverage and the exact commands live in
[`tests/Pos.E2E.Tests/COVERAGE.md`](../../tests/Pos.E2E.Tests/COVERAGE.md). Manual UAT does not replace unit/component/E2E
tests, and automated tests do not replace manual UAT, training or external certification.
