# US-06 — Customers

**Capability:** US-06 customer profiles and purchase history · **Route:** **Khách hàng** (`/customers`) with the sales screen ·
**Applies to:** current development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12
(not yet verified by an independent tester)

> Manual UAT for customer profiles, lookup, quick creation from a sale and the purchase-history view.

## How to use this checklist

1. Fill in the run header; use a dedicated UAT database/profile with synthetic people only.
2. Run `US06-01` onwards in order; a failure stops the dependent cases.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.
4. Record evidence on the case row; an automated pass does not replace manual UAT.

| App version/commit | Database/profile | Tester | Date/time |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Scope

Create, search, edit, archive/restore a customer, attach one to a sale, and read the masked identity plus purchase history.
Loyalty points are covered by US-07.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); separate, backed-up test
  profile/database.
- Three synthetic accounts: `CustomersManage`, `CustomersLookup` only, and neither. Open a shift.
- Customer module enabled in **Cài đặt → Tính năng tùy chọn**.
- Record app version, schema, commit and start time; never capture real contact details.

## Test data

| Item | Value |
|---|---|
| Customer | `Khách UAT-06` |
| Phone | `0900000006` |
| E-mail | `uat06@example.invalid` |
| Tier | `Thành viên` (default) |
| Tag | `UAT06` |

Record baseline customer, order and cash counts before starting.

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US06-01 | Happy path | Create the customer, search by name and phone, edit the phone, attach it to a sale, then open **Lịch sử**. | Saved once, found by both searches, edit updates in place, the order shows the masked name/phone, and history lists the order with masked identity. | RETEST REQUIRED | Automated coverage exists for directory, create and masked identity; manual pass pending. |
| US06-02 | Invalid/boundary | Try an empty name, an invalid phone format, a duplicate phone, a very long name, an invalid e-mail and an archived record edit. | Field-local errors; duplicate phone handled explicitly; nothing saved twice. | RETEST REQUIRED | — |
| US06-03 | Disabled/unavailable | Disable the customer module, save, then check the sidebar, the direct route and the sales-screen member action. | Navigation and member action hidden, `/customers` refuses writes, existing data kept. | RETEST REQUIRED | — |
| US06-04 | Permission denial | Sign in with `CustomersLookup` only, then with neither permission. | Lookup allowed without editing for the first account; the second is denied navigation and the direct route. | RETEST REQUIRED | — |
| US06-05 | Restart/offline | After creating a customer and a paid order, close the app completely, reopen with no network. | Customer, masked snapshot on the order and history restored; no duplicate record. | RETEST REQUIRED | — |
| US06-06 | Failure/retry/recovery | Double-click save on create, retry the same edit, then archive and restore the customer. | One record per attempt, edit applied once, archive hides it from search and restore brings it back with history intact. | RETEST REQUIRED | — |

## Related impact

- The order keeps a masked customer snapshot; renaming or archiving the customer later does not rewrite a paid order.
- Loyalty points, promotions and coupon limits read the customer identity; a duplicate phone must be resolved before a sale
  attaches it.
- Purchase history must never expose an unmasked phone or e-mail in a report or receipt.

## Cleanup

Archive the synthetic customer, restore the module toggle and the account permissions, and close the test shift.

## Automated test mapping

- Real app: customer coverage in `tests/Pos.E2E.Tests/Uno/*` (directory, create, masked identity), run with
  `POS_RUN_UNO_E2E=1`; a skipped test is **NOT RUN**.
- Core: `tests/Pos.Core.Tests` — customer store contracts, masking and duplicate handling.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No independent clean-machine dry-run. Cross-shop customer sync does not exist; data stays in the shop database.
