# US-33 — Sales, checkout, orders, history and receipts

**Capability:** US-33 counter sales, checkout, orders, history and receipt printing · **Routes:** `/`, `/checkout`, `/orders`,
`/history`, receipt preview/printer · **Applies to:** current development build (`src/Pos.Uno`) · **Schema:** 1 · **Owner:**
Product QA · **Last verified:** 2026-12-12

> The core selling guide. Every case re-runs after a change to checkout, payment, order storage, receipt printing or the shared
> page shell.

## How to use this checklist

1. Finish [US-00](US-00-STARTUP-AUTH-SESSION-SHIFT.md) and [US-32](US-32-MENU-CATALOG-OPTIONS-COMBOS-VAT.md) first.
2. Use cashier/manager/admin test accounts and open a shift with a valid opening cash.
3. Printer cases use the preview adapter, a `Tcp9100` loopback or an approved device (see
   [US-21](US-21-HARDWARE-SUPPORT.md)).
4. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.

| App version/commit | Database/profile | Tester | Date/time |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Scope

Build a cart (service mode, category filter, product search, options, note, quantity), apply an allowed discount and attach a
customer, take cash / card / PayOS QR / combined payment, recover an unknown payment session, then verify the order, history,
receipt and reprint. Immutability of a paid order is part of the test.

## Prerequisites

- Accounts per [`../TEST-ACCOUNTS.md`](../TEST-ACCOUNTS.md); an open shift with valid opening cash.
- Menu with at least one sellable product; printer/network cases only through preview, loopback or an approved device.
- Payment defaults on this build: cash on, card on, QR off, combined cash+QR off, auto-open drawer off.

## Test data

| Item | Value |
|---|---|
| Product | `UAT Bạc xỉu`, price recorded |
| Option | `Ít đá` |
| Note | a long Vietnamese note |
| Customer | synthetic profile (optional) |
| Amounts | small VND amounts only |
| Payment reference | `UAT-REF-<timestamp>` |

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US33-01 | Happy path | Build a `Mang đi` and a dine-in cart with the **Hình thức phục vụ**, **Danh mục món** and **Tìm món** controls; adjust a line, add a note, attach a customer; pay cash, then independent-EDC card, then PayOS test mode; open `/history` and print the receipt. | Every tender produces one paid order with correct total/change, history shows it with the right method, the receipt matches, and a reprint adds no ledger row. | RETEST REQUIRED | Cart actions and service mode changed on 2026-10-26/27. |
| US33-02 | Invalid/boundary | Submit an empty cart; a cash amount below the total; a card sale without the approval reference or without the confirmation checkbox; a QR payment with a mismatched amount/reference; a zero-quantity and a negative-quantity line. | Each attempt is refused with a field-local error or a clear alert; no order, ledger row or receipt is created. | RETEST REQUIRED | The card path needs `Mã duyệt / tham chiếu` plus the confirmation checkbox. |
| US33-03 | Disabled/unavailable | Turn QR off, leave PayOS credentials empty, stop the printer, and (when supported) make the network unavailable. | QR tenders disappear; a sale still completes; a printer failure keeps the sale and reports it; no order is lost. | RETEST REQUIRED | Verified on this machine: a missing queue or an unreachable printer keeps the sale. |
| US33-04 | Permission denial | Sign in with an account without `SalesCheckout`; check navigation, `/checkout` directly and a submit action. | Sales screen may open with `SalesAccess`, checkout is denied, no order is created. | RETEST REQUIRED | Read-only roles must not crash the sales screen. |
| US33-05 | Restart/offline | After a paid cash sale and a pending QR session, close the app, reopen with no network, revisit `/history` and the checkout. | Paid order, history and receipt restored; a pending QR is never marked paid; the same reference is reused, never a second QR. | RETEST REQUIRED | — |
| US33-06 | Failure/retry/recovery | Double-click **Xác nhận thanh toán**; retry after a safe failure; re-open a paid order and try to edit it. | One order and one ledger movement, idempotent retry, a paid order refuses edits. | RETEST REQUIRED | — |
| US33-07 | Receipt content | Print a receipt containing a long Vietnamese note, an option, a discount and a VAT line. | Diacritics correct, no clipped column at 80 mm, feed and cut, order code and timestamp present, price/charge/VAT/total lines separated. | RETEST REQUIRED | On the development printer jobs spool but paper stays blank — the physical check is open. |
| US33-08 | Cash drawer | With *Auto-open drawer* on, pay cash; then pay by card. | The drawer pulse is sent once for the cash sale and never for a card sale; a failed open only warns. | RETEST REQUIRED | Byte-level drawer pulse automated; physical kick manual. |
| US33-09 | Orders and history | Open `/orders` and `/history`, filter by date and method, open a paid order's detail and reprint from there. | Filters and totals match the paid orders; detail shows items, discounts, VAT, payments and the cashier; reprint is marked as a reprint. | RETEST REQUIRED | — |

## Downstream comparison

Total/change/payment/order status must agree; the receipt snapshot is immutable; a reprint creates no ledger row. Any mismatch in
receipt/report/audit/cash/stock/loyalty/invoice is a `FAIL` — keep redacted evidence and stop the remaining cases.

## Related impact

- Orders, history, receipt, cash-drawer events, cash ledger sale/change, reports, customer history, and stock/loyalty/coupon when
  those modules are on.
- Changing a setting (VAT mode, price book, printer) must not alter an already paid snapshot.
- The shared page shell and header appear on all of these routes, so a shell defect shows up here first.

## Cleanup

Never delete paid orders. Mark the evidence synthetic, close the shift if the run created transactions, and archive the test
catalogue records after reconciling.

## Automated test mapping

- Core: `PaymentTests`, `SqliteOrderStoreTests`, `ReceiptTests`, `ReceiptCompletionTests`, `CashDrawerEventStoreTests`,
  `DailyRevenueReportTests`.
- Real app (Uno): `UnoSalesCheckoutTests`, `UnoCartTests`, `UnoServiceModesAndTableBillsTests`, `UnoVatPolicyAndCheckoutEdgeTests`,
  `UnoReceiptPrinterEndpointTests`. Run with `POS_RUN_UNO_E2E=1`; a skipped test is **NOT RUN**.
- The receipt group (`UnoReceiptPrinterEndpointTests`) proves the ESC/POS byte stream, the real Windows queue path, the offline
  printer path, the drawer pulse and that a card sale never pulses the drawer — 7/7 on the current build.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No independent clean-machine dry-run. Physical receipt printing is unresolved on the development printer (jobs spool, paper is
blank), integrated EDC needs a deployment-provided terminal, live PayOS needs real merchant credentials, and Android checkout is
untested on hardware.

## Change history (condensed)

| Date | Change | Effect on this guide |
|---|---|---|
| 2026-10-27 | Licence/trial gating removed; `Tại chỗ` always available; VAT can be inclusive | Retest service mode, VAT lines and totals |
| 2026-10-26 | Cart actions in a compact two-column grid; member/label buttons follow toggles | Retest cart layout and toggles |
| 2026-10-01 | LAN add/remove saved lines, authoritative cash tender resolver, independent EDC/split checkout stores | LAN-only paths; automated evidence, no physical run |
| 2026-12-11 | Card tender needs reference + confirmation; receipt printing via the Windows queue adapter | Retest the card path and printing |
