# Shop owner guide

**Applies to:** app 1.0.0, schema 1 · **Audience:** shop owner · **Owner:** Product Operations · **Last reviewed:** 2026-12-12

> Screen names and messages appear in Vietnamese because the application ships in Vietnamese.

## When to use it, and what rights you need

The owner reads revenue, cost, shifts, channels, customers/loyalty and the aggregate dashboard, approves policy, and decides
go-live. Typical minimum rights are reporting access plus the settings you really need (`ReportsAccess`, `SettingsManage` by
least privilege); grant per task, and sign out and back in after a role change. A hidden action is fail-closed behaviour, not
something to work around.

## The standard loop

1. Confirm the right user, shop, business date and shift. Never share an account.
2. Read the badge/state before acting: `Pending`, `Unknown`, `Hết món`, `Chưa cấu hình`, `Not certified`, `No-Go`.
3. Perform the action once, wait for the result, then check the UI **and** the data/report/audit.
4. After a restart or network loss, reopen the existing record; never create a replacement first.
5. At handover, state what is unfinished and pass the reference with PII masked.

## What to check each period

- Revenue against the cash ledger and the close-shift figures; a difference needs an explained correction, not an edit.
- Cost and gross margin per product, driven by purchase receipts and recipes; a zero cost without a receipt is a warning, not
  a result.
- Channel mix (counter, takeaway, table, online), discount summary and payment mix.
- Customer and loyalty movement, including any manual adjustment and its reason.
- Backup status: the last successful `.bbbackup`, its location and whether the cloud client uploaded it.
- Known limitations before promising anything to a customer (see [`../release/KNOWN-ISSUES.md`](../release/KNOWN-ISSUES.md)).

## Never do this

Never treat a sandbox invoice or payment as production evidence, and never widen a permission just to get a task done. Never
send the database, tokens, passwords, real phone/e-mail, internal endpoints or unredacted screenshots outside the shop, and
never delete ledger history to hide a difference.

## Common errors and safe handling

- **Validation:** fix the flagged field; do not refresh repeatedly.
- **Pending/Unknown:** look up the existing payment record; stop selling until definitive.
- **Network or device loss:** check power/cable/media, retry once; local counter work continues.
- **Conflict or changed record:** reload, compare the revision, reapply deliberately.
- **Access denied:** ask a manager or support; never borrow an account.

## Exercises and pass criteria

**Exercise:** read one day of revenue, explain a difference or correction, verify the backup, and make a go/no-go decision with
reasons.

Pass when the owner can do this unaided, explains the important badges, understands the stop conditions and escalation path,
and leaks no PII or secret. The trainer records the result in [`TRAINING-AND-HANDOVER.md`](TRAINING-AND-HANDOVER.md).

## Offline, providers and devices

Local flows keep working without a cloud or provider, except actions that inherently need one. Preview/loopback tests prove
software only; production devices and providers need their own sign-off. See
[`../deployment/CONFIGURATION.md`](../deployment/CONFIGURATION.md), [`../release/RELEASE-CHECKLIST.md`](../release/RELEASE-CHECKLIST.md)
and [`../deployment/GO-LIVE-CHECKLIST.md`](../deployment/GO-LIVE-CHECKLIST.md).
