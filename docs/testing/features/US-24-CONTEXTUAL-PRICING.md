# US-24 — Price books and service charges

**Capability:** US-24 price books and service charges · **Applies to:** current development build (`src/Pos.Uno`) ·
**Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12 (not yet verified by an independent tester)

> Manual UAT for the real screens **Bảng giá** (`/pricing`), the sales screen, `/history` and the printed receipt. There is
> no independent manual confirmation yet; automated coverage proves only the software slice named in the evidence column.

## How to use this checklist

1. Use a dedicated UAT database/profile and no real data.
2. Run `US24-01` … `US24-13` in order. If a case fails, stop the dependent cases and file the issue.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.
4. Record evidence on the case row. An automated pass does not replace manual UAT.

| App version/commit | Database/profile | Tester | Date/time |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Scope

Configure **price books** and **service charges** on **Bảng giá**, sell on the sales screen, then reconcile `/history` and the
receipt. It verifies:

- price books by sales channel, branch `*`, validity date and time window, priority and version;
- percentage or fixed service charges, minimum order, taxable/non-taxable, conflict groups and stacking;
- the fixed calculation order: **list price → price book → discount → service charge → VAT**;
- a paid order keeps its price/charge/override snapshot, so later rule edits never rewrite it;
- permission denial, validation, local restart/offline and retry/recovery.

Out of scope: real tax law configuration, production payment or e-invoice providers, multi-branch pricing beyond
`BranchId = *`, and any GA claim. Configuration reference:
[`../../deployment/CONFIGURATION.md`](../../deployment/CONFIGURATION.md).

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md) with a separate, backed-up
  test profile/database.
- A manager account with `PricingManage`, `SalesAccess`, `OrdersView` and — for the override case — `PriceOverride`.
- A cashier account **without** `PricingManage` for the denial case.
- Related modules enabled; open a shift if the sales screen requires one; at least one active product exists.
- Record app version, schema, commit and start time. Never capture secrets, real contact details or internal endpoints.

## Test data

| Item | Value |
|---|---|
| Product | `Trà pricebook UAT-US24` |
| List price | `100.000 ₫` |
| Price book 1 | code `PB-US24-LOW`, name `Bảng giá US24 thấp`, product price `80.000 ₫`, priority `10`, channel `Mang đi`, branch `*`, time zone default |
| Price book 2 | code `PB-US24-HIGH`, name `Bảng giá US24 ưu tiên`, product price `70.000 ₫`, priority `20`, same scope as book 1 |
| Percentage charge | code `SC-US24-10`, name `Phí phục vụ US24 10%`, type `Phần trăm`, value `10`, VAT `Taxable`, minimum order `0`, priority `10`, group `service`, no stacking |
| Fixed charge | code `SC-US24-5000`, name `Phí hộp US24`, type `VND cố định`, value `5000`, VAT `Non-taxable`, minimum order `0`, priority `5`, group `packaging`, stacking allowed |
| Change reason | `UAT US24` |
| Order evidence | order code, totals, and the price/charge/tax lines from the receipt or history |

Reference arithmetic for one item with no discount (VAT from the current shop policy):

- Only `PB-US24-LOW` + `SC-US24-10`: subtotal `80.000 ₫`, taxable service charge `8.000 ₫`, VAT on `80.000 + 8.000`.
- Add `PB-US24-HIGH` in the same scope: priority `20` wins, subtotal `70.000 ₫`.
- Add `SC-US24-5000` in another group with stacking on: charges = percentage after discount + `5.000 ₫`, and the `5.000 ₫`
  never enters the VAT base.

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US24-01 | Happy path — draft price book | On **Bảng giá** press **Bảng giá**, enter `PB-US24-LOW`, name, branch `*`, check the time-zone combo box defaults to the machine zone, add the product at `80.000 ₫`, save. | Draft rule saved with version, dates and priority; no publish yet. | RETEST REQUIRED | The date/time and charge inputs now use two-column rows with the shared combo-box spacing (2026-12-11 layout change). |
| US24-02 | Happy path — preview and publish | Reopen `PB-US24-LOW`, press **Xem xung đột**, do not edit a field after the preview, press **Phát hành**. | With no conflicting rule the publish succeeds and the rule shows as published with an audit row (actor, reason `UAT US24`). | RETEST REQUIRED | — |
| US24-03 | Happy path — percentage charge | Press **Phụ thu**, enter `SC-US24-10` as described, save. | Charge saved with type, VAT mode, minimum order, priority and group. | RETEST REQUIRED | — |
| US24-04 | Rules apply and snapshot into the order | Sell one product on channel `Mang đi`, read the cart, pay cash, reopen `/history` and the receipt. | Subtotal `80.000 ₫`, service charge `8.000 ₫` taxable, VAT on `88.000 ₫`, and the order keeps this snapshot. | RETEST REQUIRED | — |
| US24-05 | Priority and conflict | Create and publish `PB-US24-HIGH` (`70.000 ₫`, priority `20`) in the same scope, preview the conflict, then sell. | Higher priority wins; the conflict preview listed the overlap before publishing. | RETEST REQUIRED | Publishing is refused when the audit reason is empty; the error is field-local. |
| US24-06 | Fixed charge, taxable vs non-taxable, stacking | Create `SC-US24-5000` as non-taxable, group `packaging`, stacking on, then sell. | Charges = `8.000 ₫` + `5.000 ₫`; only the taxable part enters the VAT base. | RETEST REQUIRED | — |
| US24-07 | Discount and price override | Override the line price with reason `UAT US24 override` as a manager holding `PriceOverride`; repeat as a cashier. | Manager override applies after the price book and before the charge; cashier is denied with a clear message. | RETEST REQUIRED | — |
| US24-08 | Invalid/boundary | Try empty code/name, no channel, no product in the book, negative or fractional price, invalid time window, stale version. | Each attempt is refused with a field-local error and nothing is saved or published. | RETEST REQUIRED | — |
| US24-09 | Disabled/unavailable by scope | Create a rule valid only for `Tại bàn` or a different time window, then sell `Mang đi` now. | The rule does not apply; the list price is used; no partial charge is added. | RETEST REQUIRED | — |
| US24-10 | Permission denial | Sign in as the cashier, check navigation, open `/pricing` directly, try a publish. | No pricing navigation, direct route denied, no mutation or audit row. | RETEST REQUIRED | — |
| US24-11 | Restart/offline | Close the app completely after a published rule and a paid order, reopen with no network, check `/pricing`, the sales screen and `/history`. | Rules, versions and the paid snapshot are unchanged; no duplicate revenue. | RETEST REQUIRED | — |
| US24-12 | Failure/retry/recovery | Preview a conflict, edit a field before publishing, then publish again; retry a failed publish. | The stale preview is rejected and a fresh preview is required; a retry never double-publishes a version. | RETEST REQUIRED | — |
| US24-13 | LAN draft uses published rules | From a LAN Client, save a bill while a Server price book and service charge are published; compare line price, charge, VAT, total and audit with the Server; change the rule on the Server and retry. | The Client shows the Server-computed values; a changed rule forces a re-quote instead of silently repricing. | RETEST REQUIRED | Automated two-process coverage only. |

## Related impact

- **Receipt/history:** must separate list price, applied price book, discount/override, service charge, VAT and total.
- **Report and cash:** revenue, cash received/change and the tax/charge summary must match the paid order; retries never
  duplicate revenue.
- **Stock/recipes:** a sale deducts stock once, per paid order; pricing never changes the recipe quantity.
- **Loyalty:** points follow the enabled policy and the correct total/line count; a failed validation writes no points.
- **Audit and immutability:** create/update/publish rows keep actor, reason and a safe summary; publishing a new version
  never edits a paid order.

## Cleanup

Archive the UAT rules and product on the disposable profile, restore the previous published rule set by publishing a new
version (never by editing SQLite), and close the test shift.

## Automated test mapping

- Real app: pricing coverage in `tests/Pos.E2E.Tests/Uno/` (settings/pricing and checkout groups), run with
  `POS_RUN_UNO_E2E=1`; a skipped test is **NOT RUN**.
- Core: `tests/Pos.Core.Tests/PricingTests.cs` — price-book resolution, priority, charge order, VAT base and snapshots.
- The 2026-09-25 run was 7/8 with one obsolete assertion expecting a dialog alert where the reason error is field-local.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No independent clean-machine dry-run, no production provider and no legal tax review. Multi-branch pricing beyond
`BranchId = *` is not covered, and the LAN path has automated evidence only.
