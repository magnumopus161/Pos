---
status: done
feature: End-of-day revenue report
source:
  - _bmad-output/specs/spec-end-of-day-revenue-report/SPEC.md
  - _bmad-output/specs/spec-end-of-day-revenue-report/stories.md
completed: 2026-09-05
---

# End-of-day revenue report

## Outcome

Implemented a protected local end-of-day revenue dashboard at `/reports/daily` using the existing `Reports.Orders` permission and compact Unpoly.Blazor.Shadcn components.

## Delivered

- Deterministic core aggregation for paid orders only.
- Net/gross revenue, order count, average order value, and tax totals.
- Product ranking from immutable order-item snapshots.
- Employee/work-session/shift aggregation with `Không xác định` fallback.
- Successful payment-line breakdown, including split tenders and legacy-detail markers.
- Date, shift, and cashier filters with manual refresh.
- CSV export using the same filtered report and including export actor/time.
- Explicit local-only/mobile-sync notice.
- Honest `Chưa bật tồn kho` state; no fabricated inventory values.
- Route, sidebar, and service-layer authorization.
- Empty, loading, retry, and partial-capability states.

## Validation

- `Pos.Core.Tests`: 113 passed.
- `Pos.App.Tests`: 34 passed.
- Windows app build succeeded with zero compile errors.
- The only build warnings were `NU1900` because the NuGet vulnerability feed timed out; no product warning was emitted.

## Known scope boundary

Remote mobile/multi-branch reporting and inventory figures remain unavailable until secure synchronization and inventory/BOM modules are implemented. The dashboard states these limitations instead of inventing data.
