# US-08 — Ingredient inventory

**Capability:** US-08 ingredient inventory · **Route:** **Quản lý món → Kho** (`/inventory`) · **Applies to:** current
development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12 (not yet verified
by an independent tester)

> Mark `PASS` only after executing the steps and recording evidence. Use a dedicated UAT database/profile, never real shop
> data.

## How to use this checklist

Execute the rows in order, record commit/profile/tester and redacted evidence. Use `PASS` only after an independent retest,
or where a case is explicitly designated automated-only; otherwise use `RETEST REQUIRED`.

## Scope

- **Happy path:** create/edit an ingredient, adjust/issue/stock-count, groups, suppliers, recipes and paging.
- **Invalid/boundary:** empty or wrong values, negative stock, date ranges and duplicate recipes.
- **Disabled/unavailable:** module off, dependent features off, controls disabled.
- **Permission denial:** an account without `SettingsManage` cannot open the page or act.
- **Restart/offline:** SQLite data, module state, stock and ledger survive restart; no network is needed.
- **Failure/retry/recovery:** repeated presses, refresh, retry and entity restore never duplicate data.

| App version/commit | Database/profile | Tester | Date/time |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Prerequisites

1. Sign in with an account holding `SettingsManage`, and open a shift if required.
2. **Cài đặt → Tính năng tùy chọn**.
3. Enable **Bật kho nguyên liệu (US-8)**, leave "allow manager-approved oversell" off, then **Lưu tính năng**.
4. Open **Quản lý món → Kho**.
5. If `Sữa tươi UAT-US08` already exists, use another UAT profile or a different suffix and record the real name.

## Test data

| Item | Value |
|---|---|
| Ingredient | `Sữa tươi UAT-US08` |
| Unit | `ml` |
| Group | `Sữa` |
| Minimum stock | `200` |
| Opening adjustment | adjust `1000`, reason `Khởi tạo UAT-US08` |
| Issue document | issue `250`, reason `Pha chế thử UAT-US08` |
| Expected stock | `750 ml` |

## Terms in one line each

- **Tồn tối thiểu** is only a "running low" warning threshold, not a quantity. Changing `200` → `300` does **not** move stock.
- **Điều chỉnh** adds or removes a known delta: `1000` adds 1000, `-50` removes 50. Used for opening balances and explained
  corrections.
- **Xuất** removes stock for waste or trials; entering `250` records a `-250` delta.
- **Kiểm kê** takes the **counted physical quantity**, not a delta: if the system holds 750 and you count 800, it records
  `+50` to reach 800.
- **Sổ biến động** is the immutable ledger of every increase/decrease; current stock is the sum of its deltas.

## Layout change to retest: ingredient groups and the single-column page

The inventory page is now **one column**. A group is its own entity with a name, sort order, archive/restore state and a
conditional delete. Legacy string-based group values are migrated, so an old ingredient may show its old text until it is
edited once.

## Cases

| ID | Purpose | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US08-01 | Create an ingredient | On card **Nguyên liệu (US-8)** enter `Sữa tươi UAT-US08`, unit `ml`, group `Sữa`, minimum `200`, press **Thêm**. | Notice **Đã lưu nguyên liệu.**, one row, no duplicate controls, empty form afterwards. | RETEST REQUIRED | The standalone X icons in the group/ingredient create-edit toolbars were removed; visual retest pending. |
| US08-02 | Edit name/threshold | **Sửa** → group `Sữa UAT`, minimum `300` → **Lưu**; reopen. | Values persisted, stock unchanged. | RETEST REQUIRED | Same visual change as US08-01. |
| US08-03 | Opening stock by adjustment | Document form: ingredient, type **Điều chỉnh**, quantity `1000`, reason `Khởi tạo UAT-US08`, **Lưu phiếu**. | **Đã lưu phiếu kho.**; stock `1000 ml`; one ledger row. | RETEST REQUIRED | — |
| US08-04 | Issue stock | Type **Xuất**, quantity `250`, reason `Pha chế thử UAT-US08`, save. | Stock `750 ml`; ledger row with a `-250` delta. | RETEST REQUIRED | — |
| US08-05 | Stock count | Type **Kiểm kê**, counted quantity `800`, reason `Kiểm kê UAT-US08`, save. | **Đã lưu phiếu kiểm kê và chênh lệch.**; stock `800 ml`; ledger shows `+50`. | RETEST REQUIRED | — |
| US08-06 | Ingredient validation | Try empty name, empty unit, minimum `abc`, minimum `-1`. | Field-local errors; nothing saved; stock and ledger unchanged. | RETEST REQUIRED | — |
| US08-07 | Document validation and oversell block | Try: no reason; issue `-1`; issue `10000` with oversell off. | Each attempt refused with a clear message; stock unchanged. | RETEST REQUIRED | — |
| US08-08 | Module off | Disable **Bật kho nguyên liệu (US-8)**, save, watch the sidebar, open `/inventory` directly, restart and repeat. | Navigation entry disappears immediately and survives restart; direct route denied. | RETEST REQUIRED | — |
| US08-09 | Permission denial | Sign in without `SettingsManage`, check the sidebar and the direct route. | No inventory navigation; direct route denied with no data leak. | RETEST REQUIRED | — |
| US08-10 | Restart persistence | Record stock and two/three ledger rows; restart completely; reopen. | One ingredient record, same stock, same ledger rows. | RETEST REQUIRED | — |
| US08-11 | Retry without duplication | Simulate repeated **Lưu phiếu** presses (automated), refresh, compare stock with the ledger. | Exactly one movement; stock never counted twice. | RETEST REQUIRED | Automated idempotency coverage exists; not an independent run. |
| US08-12 | Archive/restore an ingredient | **Lưu trữ** the ingredient, filter **Đã lưu trữ**, **Khôi phục**, back to **Đang dùng**. | Destructive-looking **Lưu trữ** button, history preserved, restores into the active filter. | RETEST REQUIRED | — |
| US08-13 | Search, filter, paging | Create at least 11 ingredients in two groups; type a partial name without pressing Enter; filter by group, low-stock and archived; page forward/back; clear. | Search is debounced and correct, filters combine, paging keeps the filter, clear resets. | RETEST REQUIRED | — |

## Related impact

- Purchasing (US-10) writes the receipts that raise stock and move the average cost; recipes (US-09) consume it.
- Stock alerts (US-11) and the sales screen read the same stock figure and the same low-stock threshold.
- Reports and the movement ledger must agree: current stock equals the sum of its deltas.

## Cleanup

Archive the UAT ingredient and group on the disposable profile, delete the UAT documents and their ledger rows only through
an approved correction (never by editing SQLite), restore the toggles and close the shift.

## Automated test mapping

- Real app: `tests/Pos.E2E.Tests/Uno/UnoInventoryAndStockDeductionTests.cs` (and `UnoProductOptionsAndCombosTests` for
  recipe/variant effects), run with `POS_RUN_UNO_E2E=1`; a skipped test is **NOT RUN**.
- Core: `tests/Pos.Core.Tests/InventoryTests.cs` — adjustments, issues, counts, oversell blocking and idempotency.
- The LAN path preflights recipe/stock policy when a draft is prepared and records the movement atomically at settlement;
  that path is automated only and has no physical two-device run.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No independent clean-machine dry-run. Cross-unit conversion is unsupported, stock is local to the shop database, and
physical printer/scanner behaviour is out of scope for this guide.
