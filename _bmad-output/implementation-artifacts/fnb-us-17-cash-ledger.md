---
status: done
story: US-17
updated: 2026-09-07
---

# US-17 — Sổ quỹ

## Implemented

- Immutable per-shift ledger types for opening cash, cash sale, change, paid-in, paid-out, cash refund, closing count and reversal.
- Opening cash and successful cash payment/change are recorded automatically; refund integrates atomically with US-16; close shift records closing count.
- Paid-in/out require amount, category, reason, actor and open work session; sensitive values require approval unless the actor already has reverse authority.
- Committed rows cannot be edited/deleted; reversal creates an idempotent linked compensating row.
- Close shift derives expected cash from ledger components, with a compatibility fallback for shifts started before ledger migration.
- `/cash-ledger` provides current reconciliation, date history, create/reverse actions and UTF-8 CSV export under separate view/create/reverse permissions.

## Evidence

- `CommercialSafetyTests.Cash_ledger_reverses_instead_of_editing_and_expected_cash_reconciles`
- `CommercialSafetyTests.Partial_refund_is_idempotent_bounded_and_updates_cash_and_reports`
- `WebViewCommercialSafetyTests.Paid_order_can_be_partially_refunded_and_cash_ledger_explains_the_reversal`
- Focused WebView TRX: `tests/Pos.E2E.Tests/TestResults/us15-us17-latest-final.trx`
