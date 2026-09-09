# Reservations, waitlist, and deposits

## Access

The **Đặt bàn** workspace is available only to accounts with `Reservations.View`. Separate permissions control booking/check-in changes (`Reservations.Manage`), overlap overrides (`Reservations.Override`), and deposit operations (`Reservations.Deposits`). The default cashier role has none of these permissions. An administrator can assign them under **Tài khoản → Vai trò & quyền**.

Phone numbers are masked on the daily timeline and in search results. Full contact details are visible only inside the protected editor.

## Booking and waitlist workflow

1. Open **Đặt bàn** and choose the operating date.
2. Use **Tạo booking** for a scheduled visit or **Thêm waitlist** for a walk-in.
3. Enter the time window, party size, customer name and phone. Source, note, area, and table are optional.
4. A table cannot have overlapping active bookings. An account with override permission may proceed only after entering a reason; the override and reason are immutable audit events.
5. Use the card actions to confirm arrival, seat the guest, complete the booking, cancel, or record a no-show. Invalid status jumps are rejected.
6. **Xếp bàn** occupies the selected available table, attaches the booking/customer/table snapshot to the current bill, and opens the sales screen.

All booking, status, check-in, and override events are stored locally and survive restart. Use **Lịch sử** on a card to inspect the audit trail.

## Deposit workflow and accounting

1. Open **Tiền cọc** on a booking or waitlist card.
2. Record an integer VND amount as cash, bank transfer, or card. A manual electronic receipt requires its external reference.
3. Refunds and forfeitures require a reason and cannot exceed the available balance.
4. At checkout, **Áp dụng tiền cọc** allocates up to the remaining order total. Pay any remainder by one supported tender and confirm normally.

A received deposit is a liability, not sales revenue and not a discount. The paid order retains its full value. Deposit application is committed atomically with the paid order; if checkout fails, the liability remains available. Cash deposit receipts increase expected drawer cash and cash refunds reduce it. Electronic deposits, applications, and forfeitures do not move drawer cash.

Every deposit operation is immutable and idempotent, and records actor, time, reason/reference, booking, and—when applied—the paid order code.

## Recovery and troubleshooting

- Restart the application, sign in, and reopen **Đặt bàn**; bookings, waitlist rows, balances, and audit events reload from the local database.
- If a table is unavailable, resolve its current bill/status or select another table. Do not override table state outside the booking workflow.
- If a deposit operation is rejected, verify available balance, amount, required reason/reference, open shift, and account permissions.
- Never re-enter a deposit merely because the screen response was interrupted. Reload the booking first; retries use idempotency protection, and support staff should inspect its audit trail and cash ledger before correcting anything.
