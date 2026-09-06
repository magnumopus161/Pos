# User Stories — Báo cáo doanh thu cuối ngày

## US-1 — Mở dashboard báo cáo theo quyền

**As a manager/store owner,** I want to open a protected `Báo cáo` dashboard after login, **so that** only authorized users can view revenue information.

### Acceptance criteria

- Sidebar shows `Báo cáo` only for users with report permission.
- Direct route access without permission returns/access-denied behavior consistent with the rest of the app.
- Service/store layer enforces authorization, not only UI visibility.
- All UI text is Vietnamese.

## US-2 — View daily revenue summary

**As a manager/store owner,** I want to see total revenue, order count and average revenue per order for a selected day, **so that** I can assess end-of-day performance quickly.

### Acceptance criteria

- Default filter is today/business date.
- Metrics include total revenue, order count, average order value and VAT/tax when available.
- Only completed paid orders are counted.
- Tendered cash and change are not counted as revenue.
- Empty day shows zero values and a helpful empty state.

## US-3 — View top-selling products

**As a manager/store owner,** I want to see top products by quantity and revenue, **so that** I can adjust menu focus and ingredient preparation.

### Acceptance criteria

- Rows show product snapshot name, quantity sold, revenue and percentage of total revenue.
- Ranking sorts by quantity descending, with deterministic tie-breakers.
- Historical product names/prices come from order snapshots, not current catalog state.
- Configured items/combos remain readable even after catalog edits.

## US-4 — View revenue by employee and shift

**As a manager/store owner,** I want to compare sales by employee and shift, **so that** I know who sold the most during the day.

### Acceptance criteria

- Rows show employee display name snapshot, shift/work session when available, order count, total revenue and average order value.
- Filters can narrow by employee and shift.
- Orders missing cashier/session data are grouped under `Không xác định`.
- Totals across employee rows match the selected report total.

## US-5 — View payment method breakdown

**As a manager/store owner,** I want to see cash/QR/card/e-wallet amounts and percentages, **so that** I can prepare cash change and reconcile payments.

### Acceptance criteria

- Breakdown shows amount and percentage for each used payment method.
- Percentages are based on successful paid amounts and sum to 100% except rounding display differences.
- Split-payment orders allocate by payment line where available.
- Legacy combined or single-method orders remain reportable and are marked when detail is limited.

## US-6 — Show inventory section only when trustworthy

**As a manager/store owner,** I want inventory information when the system tracks it, **so that** I can prepare ingredients for tomorrow without relying on fake numbers.

### Acceptance criteria

- If inventory module/data is unavailable, show `Chưa bật tồn kho`.
- If inventory is available, rows show item, unit, opening, consumed, closing and low-stock warning.
- Revenue reporting continues even if inventory loading fails.
- No zero-stock values are fabricated for untracked ingredients.

## US-7 — Refresh and export the report

**As a manager/store owner,** I want to refresh, print or export the report, **so that** I can share end-of-day results.

### Acceptance criteria

- Manual refresh reloads all sections using the same filters.
- Optional auto-refresh updates newly completed orders without duplicating rows.
- Export/print uses exactly the screen's selected filters and totals.
- Export includes generated time and exporting user.
- Export failure is retryable and does not change report data.

## US-8 — Support future mobile and multi-branch reporting safely

**As a store owner,** I want to understand whether I can view real-time reports on my phone or across branches, **so that** I do not mistake local-only data for cloud data.

### Acceptance criteria

- Local desktop report indicates last refreshed time.
- If remote sync is not configured, mobile/multi-branch status clearly says it is unavailable or local-only.
- If remote sync is configured in a future implementation, report shows selected branch scope and last-sync status.
- No MISA CukCuk integration is implied without a separate integration spec.
