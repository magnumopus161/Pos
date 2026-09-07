---
status: done
story: US-16
updated: 2026-09-07
---

# US-16 — Void và hoàn tiền

## Implemented

- Dedicated immutable full/partial refund and void records linked to the original paid order.
- Reason, actor, work session, permission/manager approval and idempotency key are mandatory.
- Cumulative amount and per-line quantity guards prevent over-refund; partial amounts use the original paid total allocation, including discount/tax effects.
- One SQLite transaction persists the correction, cash refund, stock reversal, loyalty reversal, coupon reversal, discount audit and e-invoice legal-correction queue.
- Original order/payment snapshots are never rewritten or deleted.
- `/financial-corrections` supports order lookup, line/quantity selection, refund method and approval.
- Daily report, close-shift report, transaction history and order/receipt detail expose gross sale, adjustment and net sale separately.

## Evidence

- `CommercialSafetyTests.Partial_refund_is_idempotent_bounded_and_updates_cash_and_reports` covers retry deduplication, cumulative quantity limits, cash, stock, loyalty, coupon, daily-report and close-shift net effects.
- `WebViewCommercialSafetyTests.Paid_order_can_be_partially_refunded_and_cash_ledger_explains_the_reversal`
- `tests/Pos.E2E.Tests/TestResults/us15-us17-latest-final.trx`: commercial correction flow passed 2/2 with backup flow.
- `tests/Pos.E2E.Tests/TestResults/us16-report-history-final.trx`: related report/history flows passed 17/17.
- The broader payment selection passed 12/13; one existing US-18 recovery-banner assertion remains failing although the same checkout code/session is recovered.
