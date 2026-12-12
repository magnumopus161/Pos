# Manager guide

**Applies to:** app 1.0.0, schema 1 · **Audience:** shift manager / back-office manager · **Owner:** Product Operations ·
**Last reviewed:** 2026-12-12

> Written for the real Windows POS. Every screen name is the on-screen Vietnamese label, because the application ships in
> Vietnamese. Configuration details live in [`../deployment/CONFIGURATION.md`](../deployment/CONFIGURATION.md); incident
> procedures live in [`../support/RUNBOOKS.md`](../support/RUNBOOKS.md).

## When to use it, and what rights you need

The manager runs the day: menu, users, shifts, promotions, inventory, reservations, overrides and corrections, reports,
backup and diagnostics. Typical minimum rights are `SettingsManage` plus the specific approval permissions; grant by task
and ask the user to sign out and back in after a role change. A hidden action or **Không có quyền truy cập** is
fail-closed behaviour, not a bug to work around.

## The standard loop

1. Confirm the right user, shop, business date and shift. Never share an account.
2. Read the badge/state before acting. `Pending`, `Unknown`, `Hết món`, `Chưa cấu hình`, `Not certified` and `No-Go` all
   mean something.
3. Perform the action once, wait for the result, then verify both the UI and the downstream data/report/audit.
4. After a restart or network loss, reopen the existing record; do not create a replacement before you know the old state.
5. At handover, state what is unfinished and pass the correlation/order/reference with PII masked.

## Tables and areas

- An area name is unique across the shop after trimming and case folding; a table name is unique inside its area by the same
  rule (the same table name in two areas is fine).
- If legacy data already contains duplicates, rename the existing records before adding more. Do not edit SQLite directly:
  back up, then use **Bàn** or escalate if two records cannot be told apart.
- Table/bill/order snapshots already stored stay as they are.

## Menu, options and combos

- Pagination buttons (**Trước** / **Sau**) carry the arrow inside the button; the first page disables **Trước** and the
  last page disables **Sau**, and changing a filter returns to page one. An arrow sitting outside a button means you are
  running an older build.
- Category, product, option-group and combo names are unique — including against archived items. If the name collides with
  an archived record, restore it or delete it permanently first; never invent a variant name to bypass the check.
- When many products share options, use **Áp tùy chọn hàng loạt** → **Thêm**/**Gỡ** → group and products (you can add every
  product of a category at once), then verify the option badge on each product.
- **Lưu trữ** keeps an item for restore. **Xóa** exists only for archived items and needs confirmation; back up before a
  bulk delete or before touching customer data.
- Archiving an option group removes its assignment from products. Paid orders keep their snapshot; never edit the catalogue
  to change history. A red-bordered field with a message below it is field-local: fix it and save again — **Hủy** discards,
  and a conflict can be corrected and retried without creating a duplicate.

## Local data safety

- Open **Sao lưu dữ liệu** and pick **OneDrive**, **Google Drive** or **USB / NAS / thư mục khác**, then enable the backup
  schedule. The POS detects common cloud clients; if none is found, install/sign in to the provider app and use **Chọn thư
  mục**.
- Run **Sao lưu ngay** at the top of the page (or **Sao lưu thủ công** in the status card) and confirm the "no backup yet"
  warning disappears. A success message means a complete `.bbbackup` exists on the machine; wait for the cloud client to
  upload it before relying on it.
- With a schedule configured, closing a shift also creates a backup. If the shift closes but the backup fails, keep the
  shift result, note the message, fix the folder/permissions and run a manual backup — do not close the shift again.
- Before a restore, check that the preview names the right organisation/branch/device and a compatible app/schema. Never
  choose the live database file as a backup destination. A corrupt or hash-mismatched package must be refused without
  touching live data; after a failed restore, restart the app and re-check before trying again.
- After a restore and restart, verify orders/shifts/reports and user assets (product photos, for example), then make a fresh
  backup before selling.
- Backup files belong to the shop and are never uploaded anywhere by the POS.

## Shop setup and first data import

- After the first administrator is created, sign in and open a shift: the app opens `/store-setup`. The eight-step wizard
  saves progress locally; you can press **Vào bán hàng** and come back through **Nhập dữ liệu → Hướng dẫn thiết lập** —
  integrations do not have to be finished first.
- Use **Nhập dữ liệu** with the CSV templates the app provides for categories, products, options, customers, ingredients,
  opening stock and suppliers. CSV v1 is the canonical format; XLSX is not supported. Preview every error before commit.
- Choose the duplicate policy explicitly: **Từ chối** (fail safe), **Bỏ qua** (keep the existing record) or **Cập nhật**
  (replace by stable key). Do not change it between preview and commit.
- Import in dependency order and roll back the newest batch first. If the app reports a newer dependent batch, roll back the
  dependency or keep the data and escalate — never edit SQLite.

## Recipes, stock and cost

- Declare one canonical unit per ingredient and use it in opening stock, receipts and recipes. This version does not convert
  `kg↔g` or `l↔ml`; normalise the data before importing.
- A variant recipe replaces the product's default recipe. In a combo, each component uses its own product/variant recipe;
  test stock before selling.
- Do not archive an ingredient that a sellable product still uses: an inactive ingredient blocks the whole sale movement to
  avoid a partial deduction. Update the recipe or reactivate the ingredient, then retry.
- A cost of `0` counts as known only when a valid zero-price receipt exists (a gift, for example). Stock created by a count
  without a cost keeps warning about the missing cost; never enter a fake receipt to make a report look complete.
- Partial/full refunds and cancellations write the matching reversal movement and keep the original. Never adjust or delete
  ledger rows in SQLite; reconcile by order code, actor, shift and reason.

## One-off approval for price changes and oversell

- A cashier can open the request but cannot approve it. The manager types their own account/password in the dialog; the
  password is cleared after the attempt and never stored on the order or in the audit.
- **Đổi giá:** check the product, old/new price and reason before approving. An empty reason or an invalid price must be
  fixed in the field that flags it; never approve without a reason. The order audit keeps requester and approver separately.
- **Bán vượt tồn:** approve only after checking the shortfall and the replacement reason. The approval covers the product/
  combo and quantity shown; a larger quantity needs a new approval.
- Never read a password to a cashier, never share accounts, and never approve a vague reason. After payment, verify the stock
  movement, the order code and the requester/approver audit.

## Branch reports (small chains, no cloud)

- Each branch keeps its own database. At period end open **Báo cáo chi nhánh**, pick the right period and save the
  `.posreport` file to the folder you send to head office.
- The file carries a SHA-256 checksum, so accidental edits are rejected on aggregation. It is not a digital signature: only
  accept files over an approved internal channel, and never edit them by hand.
- In the date picker, press the day inside the calendar and read the date shown on the button before exporting (especially
  across a month boundary). Invalid, empty or over-8-MB JSON files are listed with their name and reason while the valid
  files still aggregate.
- At head office the import needs `Data.ImportManage`. Duplicate export ids or a re-export of the same branch/period are
  skipped; overlapping periods for one branch and files from another organisation are refused.
- There is no realtime sync and no import history: each aggregation needs the full file set for the period, your own check
  that every branch is present, and every warning read before using the numbers.
- After exporting/importing, compare today's revenue, order history and the cash ledger **in each branch**. Importing a report
  never creates orders or ledger entries. Before restoring from a `.bbbackup`, close any tool outside the POS that has the
  SQLite file open.

## Never do this

Never share secrets, never force a restore while a payment is unresolved, and never treat a preview or loopback test as
device certification. Never send the database, tokens, passwords, real phone/e-mail, internal endpoints or unredacted
screenshots outside the shop. Never delete ledger history to hide a discrepancy.

## Common errors and safe handling

- **Validation:** fix the field that is flagged; do not refresh repeatedly or test with real data.
- **Pending/Unknown:** look up the existing provider record; stop selling or issuing until the state is definitive.
- **Network or device loss:** check power/cable/media and the approved configuration, retry once, and keep using the parts of
  the counter that do not depend on the provider.
- **Conflict or changed record:** reload, compare the revision/state, then reapply the intended change deliberately.
- **Access denied:** ask a manager; never borrow an account. Send support the correlation id and a redacted diagnostic
  bundle when asked.

## Exercises and pass criteria

**Exercise:** configure one flow, refuse an action that lacks a reason, reconcile report/cash/audit, and export a redacted
diagnostic bundle.

Pass when the trainee completes the flow unaided, explains the important badges, leaves unrelated data untouched, knows the
stop conditions and escalation path, and leaks no PII or secret. The trainer records the result in
[`TRAINING-AND-HANDOVER.md`](TRAINING-AND-HANDOVER.md).

## Offline, providers and devices

Local flows keep working when a cloud or provider is unavailable, except actions that inherently need the provider. A
preview/loopback test proves the software path only; production devices and providers need their own sign-off. See
[`../deployment/CONFIGURATION.md`](../deployment/CONFIGURATION.md) for configuration and
[`../support/RUNBOOKS.md`](../support/RUNBOOKS.md) for troubleshooting.

## Recent changes that alter manager habits

| Date | Change | What the manager does differently |
|---|---|---|
| 2026-09-27/28 | Table status after payment, occupancy conflicts on checkout, bill transfer rejections | Reload the table/bill and compare the order code before retrying; never erase a payment code from a paid table |
| 2026-12-11 | Receipt printer profile gains the `WindowsRaw` adapter (queue name in the device field) | Configure the queue name exactly as in Windows; a card sale never opens the drawer |
| 2026-12-12 | Component-library submodule removed; licence portal rewritten as plain HTML | Nothing to do in the shops; the portal is a separate website |
