# Cashier guide

**Applies to:** app 1.0.0, schema 1 · **Audience:** cashier · **Owner:** Product Operations · **Automated evidence:** Uno E2E
(see [`../testing/UNO-E2E-STATUS.md`](../testing/UNO-E2E-STATUS.md)) · **Independent manual dry-run:** NOT RUN · **Last
reviewed:** 2026-12-12

> Screen names and messages appear in Vietnamese because the application ships in Vietnamese. Configuration details live in
> [`../deployment/CONFIGURATION.md`](../deployment/CONFIGURATION.md).

## When to use it, and what rights you need

The cashier sells, takes payment, prints and closes the shift. Typical minimum rights are `SalesAccess` and `SalesCheckout`;
the manager grants them per task, and the user signs out and back in after a role change. A hidden action or **Không có quyền
truy cập** is fail-closed behaviour, not something to bypass.

## The standard loop

1. Confirm the right user, shop, business date and shift. Never share an account.
2. Read the badge/state before acting: `Pending`, `Unknown`, `Hết món`, `Chưa cấu hình`, `Not certified`, `No-Go`.
3. Perform the action once, wait for the result, then verify the UI **and** the related data/report/receipt.
4. After a restart or network loss, reopen the existing record; never create a replacement before you know the old state.
5. At handover, state what is unfinished and pass the correlation/order/reference with PII masked.

## Service mode, VAT and licence

- **Hình thức phục vụ** sits on the sales screen: `Mang đi`, `Tại chỗ` (guest sits in the shop without a table) or a specific
  table. `Tại chỗ` is always offered, even when the shop has no areas or tables configured.
- **VAT**: the manager chooses *Chưa gồm VAT* (tax added on top, as before) or *Đã gồm VAT* (the entered price is what the
  guest pays: `25.000 ₫` at 10% means `2.273 ₫` tax inside the `25.000 ₫`). At 0% the VAT line is hidden on screen and on the
  receipt.
- **Licence**: the app no longer blocks selling or features by licence or trial; the support page only displays the licence.
  Manager-driven manual UAT for this change is **RETEST REQUIRED**.

## Actions under the cart

- Secondary buttons sit in a two-column grid; **Hoàn tất** always spans the full row.
- **Thành viên** appears only when the customer module, the feature toggle and your lookup permission are all present; once a
  customer is attached the button shows the name.
- **In tem ly** and the print/reprint buttons follow the label-printer setting.
- **Giảm giá** (manual discount) and **Bill đang mở** are baseline: disabling promotions or coupons does not disable an
  allowed manual discount. A greyed button can simply mean an empty cart or a busy screen, which is different from a feature
  that is switched off.

## Payment and recovery

- **Cash:** enter the received amount, check the change, press confirm once. The drawer opens only when *Auto-open drawer* is
  on, and it never opens for a card sale.
- **Card (manual):** choose **Thẻ**, type the approval reference (`Mã duyệt / tham chiếu`), tick the "terminal/application
  reported success" checkbox, then confirm.
- **QR (PayOS):** the POS creates the QR once. A full-amount verified result commits the order by itself; cash, card and
  combined cash+QR still need an explicit confirmation. While the screen says pending/unknown, do **not** ask the guest to
  pay again: check the provider/bank, then use **Kiểm tra lại** with the same reference.
- **Combined cash + QR** only exists when the shop enabled split cash+QR.
- If the checkout reports that the table already has another bill or that the table changed, stop, reload the table/bill and
  compare the order code before retrying. Never erase a payment code from a paid table.

## Small screens

Below 768 px the app shows a bottom bar with the functions you are allowed to use, and **Chức năng** opens the rest grouped by
area; there is no hamburger button. A hidden function cannot be reached by typing a URL. The number of tabs depends on your
permissions, the licence and the enabled features.

## LAN bills (Client register only)

- An open bill has **Sửa lựa chọn** next to each line; the searchable list lets you add options one at a time and **Bỏ**
  removes one.
- If the bill page reports **"Chưa rõ kết quả lưu bill"**, keep the cart and the app profile as they are. Do not press
  **Bill mới**, switch bills or create a second bill: reopen the recovery action (`Kiểm tra và thử lại sửa đơn`) so the same
  intent is resolved.

## Never do this

Never take payment again while a QR/provider result is pending or unknown. Never void, refund or override without the right
permission. Never send the database, tokens, passwords, real phone/e-mail, internal endpoints or unredacted screenshots
outside the shop. Never delete ledger history to hide a difference.

## Common errors and safe handling

- **Validation:** fix the flagged field; do not refresh repeatedly or test with real data.
- **Pending/Unknown:** look up the existing provider record; stop selling until the state is definitive.
- **Network or device loss:** check power/cable/media and the approved configuration, retry once; unrelated counter work can
  continue.
- **Conflict or changed record:** reload, compare the revision/state, then reapply the intended change deliberately.
- **Access denied:** ask a manager; never borrow an account. Send support the correlation id and a redacted diagnostic bundle
  when asked.

## Exercises and pass criteria

**Exercise:** complete one cash sale and one sandbox QR sale, then handle a validation error and a recovery case with the
amount, receipt and report agreeing.

Pass when the trainee completes the flow unaided, explains the important badges, leaves unrelated data untouched, knows the
stop conditions and escalation path, and leaks no PII or secret. The trainer records the result in
[`TRAINING-AND-HANDOVER.md`](TRAINING-AND-HANDOVER.md).

## Offline, providers and devices

Local flows keep working when a cloud or provider is unavailable, except actions that inherently need the provider. A
preview/loopback test proves the software path only; production devices and providers need their own sign-off. See
[`../deployment/CONFIGURATION.md`](../deployment/CONFIGURATION.md) and [`../support/RUNBOOKS.md`](../support/RUNBOOKS.md).

## Recent changes that alter cashier habits

| Date | Change | What the cashier does differently |
|---|---|---|
| 2026-10-27 | Service mode `Tại chỗ` always available; VAT can be inclusive; licence no longer blocks selling | Pick the service mode explicitly; read the VAT line as the manager configured it |
| 2026-10-26 | Secondary buttons in a two-column grid; member/label buttons follow feature toggles | A missing button usually means a toggle or permission, not a broken screen |
| 2026-12-11 | Card tender needs the approval reference plus the confirmation checkbox | Never confirm a card sale without the terminal result |
| 2026-12-11 | Receipt printing moved to the real Windows queue adapter | If a receipt does not appear, check paper/printer before reprinting; a reprint is marked |
