# Beta smoke checklist (prioritised)

**Applies to:** ORKOI POS beta build `1.0.0` (Windows + Android) · **Owner:** Product QA · **Last verified:** not yet run

Too many features to know where to start? Work through the rounds **in order** and stop at the first round that fails.
Each round is a short, risk-ordered pass over one area. For the full case-by-case guides (invalid input, permissions,
restart, recovery) open the linked `US-xx` guide. Use synthetic data only. Record the result of every line as `PASS`,
`FAIL`, `BLOCKED` or `NOT RUN` (see [README](README.md#how-to-run-a-guide-and-track-progress)).

Tester: ________  Date: ________  Build: ________  Profile/DB: ________

| Round | Goal | Time | Gate |
|---|---|---|---|
| 1 | Install, start and sell | ~30 min | **Must pass before any customer install** |
| 2 | Money, receipts and hardware | ~30 min | **Must pass before any customer install** |
| 3 | Data safety (backup, restart, update) | ~30 min | **Must pass before any customer install** |
| 4 | Menu, stock and customers | ~45 min | Needed for a real shop |
| 5 | Service modes, tables, bills | ~45 min | Needed for dine-in shops |
| 6 | Multi-device (LAN, waiter, QR order) | ~45 min | Only if the shop uses several devices |
| 7 | Payments, e-invoice, corrections | ~45 min | Only if the shop enables them |
| 8 | Reports, staff, back office | ~30 min | Before go-live |
| 9 | Portal, downloads, web demo | ~15 min | Public website |

---

## Round 1 — Install, start and sell
Guides: [US-20](features/US-20-DISTRIBUTION-LICENSE.md), [US-00](features/US-00-STARTUP-AUTH-SESSION-SHIFT.md), [US-33](features/US-33-SALES-CHECKOUT-ORDERS-HISTORY-RECEIPTS.md)

- [ ] Install the Windows setup `.exe` on a clean profile; the app starts and the product name shown is **ORKOI**.
- [ ] First launch: create the administrator, sign in, sign out, sign in again.
- [ ] Wrong password is rejected with a clear message; the app does not crash.
- [ ] Open a shift with an opening cash amount.
- [ ] Sell one plain item for cash: add to cart, change quantity, remove a line, pay, see the order in history.
- [ ] Sell an item with options and toppings; the options and their price adjustments appear on the cart line.
- [ ] Apply a discount; the total and the receipt agree.
- [ ] Android: install the `.apk`, open it, sell one item (if Android is in scope).

## Round 2 — Money, receipts and hardware
Guides: [US-21](features/US-21-HARDWARE-SUPPORT.md), [US-04](features/US-04-CUP-LABELS.md), [US-32](features/US-32-MENU-CATALOG-OPTIONS-COMBOS-VAT.md), [Printer setup](../deployment/PRINTER-SETUP-WINDOWS.md)

- [ ] Settings → Printer: select the Windows raw queue and print the test bill.
- [ ] Printed receipt shows the **shop name** (not the app name), text is readable, Vietnamese diacritics are correct.
- [ ] Printed amounts show the currency unit (đ / VND).
- [ ] No large blank paper at the bottom of the receipt; the cut happens right after the last line.
- [ ] VAT **on**: receipt shows the VAT line and the total includes it.
- [ ] VAT **off**: the VAT line is hidden completely and the total is correct.
- [ ] Print a receipt for an order with a long product name and several options; nothing is cut off at the paper edge.
- [ ] Reprint a receipt from order history.
- [ ] Cash drawer opens on a cash payment (if a drawer is connected).
- [ ] Cup labels print for a cart with options (if a label printer is connected).
- [ ] Hardware failure: unplug or pause the printer, pay, and confirm the sale is saved and the error is shown, then reprint.
- [ ] Support → diagnostics: printer, drawer and network tests run and report a result.

## Round 3 — Data safety
Guides: [US-15](features/US-15-BACKUP-RESTORE.md), [US-18](features/US-18-CRASH-RECOVERY.md), [US-20](features/US-20-DISTRIBUTION-LICENSE.md), [Update and rollback](../deployment/UPDATE-ROLLBACK.md), [Backup and restore](../deployment/BACKUP-RESTORE.md)

- [ ] Create a backup file; the file exists and has a sensible size.
- [ ] Restore the backup on a second clean profile; menu, orders and users are present.
- [ ] Restore with a wrong or corrupted file is rejected and the current data is untouched.
- [ ] Open a bill, kill the app from Task Manager, start it again; the bill and cart are still there (no duplicate, no loss).
- [ ] Install a newer build **over** the existing one; all data (users, menu, orders, settings) is still present.
- [ ] Update from inside the app (Support → check for update → update now) and confirm data is kept.
- [ ] Roll back to the previous build and confirm the app still opens the data.
- [ ] Licence/grace: the app behaves as documented when the licence is missing or expired.
- [ ] Uninstall keeps the data folder as documented.

## Round 4 — Menu, stock and customers
Guides: [US-32](features/US-32-MENU-CATALOG-OPTIONS-COMBOS-VAT.md), [US-26](features/US-26-DATA-ONBOARDING.md), [US-08](features/US-08-INVENTORY.md), [US-10](features/US-10-PURCHASING-COSTING.md), [US-09](features/US-09-RECIPES.md), [US-11](features/US-11-STOCK-ALERTS.md), [US-06](features/US-06-CUSTOMERS.md), [US-07](features/US-07-LOYALTY.md)

- [ ] Create, edit, deactivate and delete a category and a product (with image and price).
- [ ] Create option groups: single choice, multiple choice, minimum and maximum; a combo.
- [ ] Per-product VAT rate is applied correctly.
- [ ] Import menu data from a file (valid file, then an invalid file).
- [ ] Ingredients: create, opening stock, units; a purchase receipt raises stock and updates cost.
- [ ] Recipe: selling a product deducts the correct ingredient quantities.
- [ ] Low-stock alert appears; an out-of-stock product is blocked or warned as configured.
- [ ] Customer: create, search, attach to an order.
- [ ] Loyalty: points are earned on payment; a tier change applies its benefit.

## Round 5 — Service modes, tables and bills
Guides: [US-01](features/US-01-DINING-TABLES.md), [US-02](features/US-02-BILL-OPERATIONS.md), [US-24](features/US-24-CONTEXTUAL-PRICING.md), [US-27](features/US-27-LIVE-PROMOTIONS.md), [US-23](features/US-23-RESERVATIONS.md)

- [ ] Create areas and tables; open a bill on a table; the table shows as occupied.
- [ ] Take-away and delivery modes produce the correct service label on the receipt.
- [ ] Transfer a bill to another table, merge two bills, split a bill; totals are preserved.
- [ ] Price book and service charge apply to the right mode and are on the receipt.
- [ ] Promotion or coupon: valid code applies, expired or invalid code is rejected.
- [ ] Reservation: create, seat, cancel; a deposit is carried into the bill.
- [ ] Kitchen screen shows new items and lets the kitchen mark them done.

## Round 6 — Multi-device (LAN, waiter, QR order)
Guides: [US-13](features/US-13-TABLE-QR-SELF-ORDER.md), [US-28](features/US-28-MOBILE-WAITER.md), [LAN pairing](LAN-PAIRING.md), [LAN handover](../deployment/LAN-HANDOVER.md), [Physical Android](LAN-PHYSICAL-ANDROID.md)

LAN device (Client) and waiter devices are **different** features: *Connect to server* is for a Client build, *Waiter devices*
is for the Server that pairs phones.

- [ ] Server: start the LAN host; the status page shows the address and that it is running.
- [ ] Client: pair with the server using the pairing code; a wrong code is rejected.
- [ ] Sell on the Client; the order appears on the Server and in reports.
- [ ] Take the Server offline; the Client shows a clear unavailable state and recovers when the Server returns.
- [ ] Waiter: open the waiter page on a phone, sign in, send an order for a table; it reaches the Server.
- [ ] **Guest QR order** (phone camera): scan the table QR, the page loads in the ORKOI style.
- [ ] Guest page: search for an item, switch category pills, open an item with options.
- [ ] Guest page: single-choice group enforces one choice; multiple-choice enforces min and max with a clear message.
- [ ] Guest page: add a note, change quantity with `-` and `+`, remove a line, the total is correct.
- [ ] Guest page: submit; the status moves from *waiting* to *accepted* or *rejected* after the cashier acts.
- [ ] Guest page: submit twice quickly or reload; no duplicate order is created.
- [ ] Guest page: a product name containing `<` or quotes is displayed as text, not interpreted as HTML.
- [ ] Revoke the QR token; the guest page stops working.
- [ ] Screens at 1024 px wide and on a phone: no double scrollbar and no clipped buttons.

## Round 7 — Payments, e-invoice and corrections
Guides: [US-25](features/US-25-PAYMENT-RECONCILIATION.md), [US-19](features/US-19-EINVOICE.md), [US-16](features/US-16-FINANCIAL-CORRECTIONS.md), [US-17](features/US-17-CASH-LEDGER.md), [US-14](features/US-14-ONLINE-ORDERS.md), [QR payment](LAN-QR-PAYMENT.md)

- [ ] Card and QR transfer payments: success, cancel and timeout are handled; no double charge.
- [ ] Reconciliation exceptions queue shows an unmatched payment and lets you resolve it.
- [ ] E-invoice: issue, fail, retry and correct an invoice (in the provider sandbox only).
- [ ] Cancel and refund a paid order; the reversal is chained and appears in reports and the cash ledger.
- [ ] Cash ledger: paid-in and paid-out entries; close-shift cash difference is computed correctly.
- [ ] Online or delivery order is received and mapped into the POS.

## Round 8 — Reports, staff and back office
Guides: [US-05](features/US-05-PERFORMANCE-REPORTS.md), [US-29](features/US-29-WORKFORCE.md), [US-31](features/US-31-USER-ROLE-ADMINISTRATION.md), [US-34](features/US-34-SETTINGS-NAVIGATION-UI-ACCESSIBILITY.md), [Branch reports](features/BRANCH-REPORTS-OFFLINE.md)

- [ ] Daily revenue, top items and payment mix match the orders you created in earlier rounds.
- [ ] Close the shift: counted cash, difference, and the shift report.
- [ ] Create users and roles; a user without a permission cannot open the page and sees a clear access-denied message.
- [ ] Attendance and schedule: clock in and out, the workforce report shows it.
- [ ] Every sidebar item opens a page; keyboard Tab order reaches the main controls.
- [ ] Switch between pages on a large screen (for example Settings tabs): the layout does not shift or jump.
- [ ] Narrow window (1024 px): tab rows wrap or scroll, nothing is clipped.

## Round 9 — Portal, downloads and web demo
Guides: [License portal](features/LICENSE-PORTAL-WEBSITE.md), [GitHub Pages](../deployment/GITHUB-PAGES.md)

- [ ] Home page loads; the **Try it on the web** link opens `/demo/`.
- [ ] Download page lists the Windows installer and both Android APKs with the right file names and sizes.
- [ ] Web demo loads with no console errors; all 8 product images appear (scroll the list).
- [ ] Web demo: pick an item with options, add to cart, pay cash with the keypad, see the 80 mm receipt.
- [ ] Web demo text is dark and readable when the browser is in dark mode.
- [ ] Web demo data is temporary: **Reset demo** restores the starting state.

---

## Result summary

| Round | Result | Failed case IDs / issue links | Notes |
|---|---|---|---|
| 1 |  |  |  |
| 2 |  |  |  |
| 3 |  |  |  |
| 4 |  |  |  |
| 5 |  |  |  |
| 6 |  |  |  |
| 7 |  |  |  |
| 8 |  |  |  |
| 9 |  |  |  |

Decision for a beta install: rounds 1–3 all `PASS`, and the rounds that match the shop's enabled features `PASS`.
This checklist is a fast triage. It does **not** replace the per-feature guides, manual hardware testing or the
release gate in [US-22](features/US-22-RELEASE-GATE.md).
