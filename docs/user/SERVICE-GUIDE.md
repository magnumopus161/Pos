# Service staff guide

**Applies to:** app 1.0.0, schema 1 · **Audience:** service staff (waiter) · **Owner:** Product Operations · **Last reviewed:** 2026-12-12

> Screen names and messages appear in Vietnamese because the application ships in Vietnamese. Configuration lives in
> [`../deployment/CONFIGURATION.md`](../deployment/CONFIGURATION.md).

## When to use it, and what rights you need

Service staff open table bills, record options and notes, send the kitchen ticket, track Ready/Served, move bills between
tables and use a paired mobile waiter. Typical minimum rights are `SalesAccess` and `WaiterAccess`; the manager grants them
per task, and you sign out and back in after a role change. A hidden action or **Không có quyền truy cập** is fail-closed
behaviour.

## The standard loop

1. Confirm the right user, shop, business date and shift. Never share an account.
2. Read the badge/state before acting: `Pending`, `Unknown`, `Hết món`, `Chưa cấu hình`, `Not certified`, `No-Go`.
3. Perform the action once, wait for the result, then check the UI **and** the related kitchen/bill data.
4. After a restart or network loss, reopen the existing bill; never create a replacement before you know the old state.
5. At handover, state which tables are open and which lines are already sent, with the bill code (PII masked).

## Adding lines and sending to the kitchen

- Choose the table, search or filter the menu, tap the product card, pick options and quantity, add a note, then add it to
  the bill.
- Only lines that have not been sent go out with **Gửi bếp**; a second ticket carries just the new lines. Never resend an old
  quantity to "refresh" the kitchen.
- When a guest changes an option on an open bill, use the per-line edit action (LAN Client registers show **Sửa lựa chọn**) so
  the revision stays consistent.

## Small screens

Below 768 px the app shows a bottom bar with the functions you are allowed to use, and **Chức năng** opens the rest grouped by
area (including your account/shift and **Đăng xuất**); there is no hamburger button. The 2026-10-10 typography change only
unified the title size — it did not change any bill, kitchen or payment step.

## Never do this

Never edit a bill that is currently being paid, never use a guest self-order token instead of your own sign-in, and never step
over a revision conflict. Never send the database, tokens, passwords, real phone/e-mail, internal endpoints or unredacted
screenshots outside the shop.

## Common errors and safe handling

- **Validation:** fix the flagged field; do not refresh repeatedly or test with real data.
- **Pending/Unknown:** look up the existing record; stop until the state is definitive.
- **Network or device loss:** check power/cable/Wi-Fi, retry once; the counter keeps selling.
- **Conflict or changed bill:** reload, compare the revision, reapply the intended change deliberately.
- **Access denied:** ask a manager; never borrow an account.

## Exercises and pass criteria

**Exercise:** open a table bill, send a kitchen ticket, handle one conflict, and hand over the exact state without duplicating
a line.

Pass when the trainee completes the flow unaided, explains the important badges, leaves unrelated data untouched, knows the
stop conditions and escalation path, and leaks no PII or secret. The trainer records the result in
[`TRAINING-AND-HANDOVER.md`](TRAINING-AND-HANDOVER.md).

## Offline, providers and devices

Local flows keep working when a cloud or provider is unavailable, except actions that inherently need the provider. A
preview or loopback test proves the software path only; production devices need their own sign-off. See
[`../deployment/CONFIGURATION.md`](../deployment/CONFIGURATION.md) and [`../support/RUNBOOKS.md`](../support/RUNBOOKS.md).
