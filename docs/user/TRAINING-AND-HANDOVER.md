# Training and shop handover

**Applies to:** app 1.0.0, schema 1 · **Audience:** trainers and the deployment team · **Owner:** Training lead · **Last
reviewed:** 2026-12-12

## Preparation

Use a synthetic machine/profile/database and confirm version/schema, permissions, feature toggles, backup and the test
devices/providers. Trainers never use production credentials or PII. Pick the role guide that matches the audience:
[`CASHIER-GUIDE.md`](CASHIER-GUIDE.md), [`SERVICE-GUIDE.md`](SERVICE-GUIDE.md), [`MANAGER-GUIDE.md`](MANAGER-GUIDE.md),
[`OWNER-GUIDE.md`](OWNER-GUIDE.md).

## Windows window controls

The app draws its own title bar instead of the default Windows caption. Drag the window by the icon/name area, double-click
that area to maximise or restore, and use the app's own minimise/maximise/close buttons and right-click system menu. Resizing
uses the native border. Rehearse these on real hardware at the DPI settings the shop uses.

## Demo script by role

1. **Cashier:** sign in and open a shift → create an order → customer/table/eligible discount → cash and a small approved PayOS
   transaction (or the classroom simulator) → reprint a receipt that is marked as a reprint → close the shift.
2. **Service:** open a table bill → options and note → edit against the current revision → transfer/merge/split → revoke a
   paired mobile waiter device.
3. **Manager:** menu/permissions/promotions/inventory/reservations → a correction with a reason → report/cash/audit →
   backup and diagnostic bundle. Only a **Quản trị viên hệ thống** account may approve a price override or oversell.
4. **Owner:** read revenue/margin/channel/workforce → check known issues and evidence → make the go/no-go decision.

Every demo must include the happy path, a validation error, permission denial, an unavailable state, a restart/offline step
and a recovery step, and must verify the persisted/report effect rather than just a click.

## Exercises and competence criteria

Each trainee runs the exercise in their role guide unaided. **Pass** when they complete it without help, explain the badges
and the risks, never duplicate a payment or an order, use the right escalation, and keep PII/secrets out of screenshots and
chats.

## Operational handover checklist

- [ ] Accounts and minimum permissions confirmed; no shared passwords.
- [ ] Each role completed both the exercise and a recovery scenario.
- [ ] Custom title bar drag/resize, double-click maximise/restore, minimise/maximise/close and the system menu rehearsed at the
      shop's real DPI.
- [ ] Backup/restore, update/rollback, PayOS credential entry with administrator confirmation, PayOS Pending/Unknown
      reconciliation by payment-link reference, a hardware failure and a support escalation rehearsed.
- [ ] On a suitable build, the cashier cross-checks a LAN register: Server re-price/service charge/promotion/coupon/loyalty,
      coupon reserve-release-consume, inventory preflight and settlement, and the resulting receipt and audit.
- [ ] Known limitations, support contact, stop conditions and the rollback decision owner repeated back by the shop.
- [ ] Offline copies of the guides carry the matching app version and link to the
      [go-live checklist](../deployment/GO-LIVE-CHECKLIST.md).

| Role | Trainee | Result | Date | App/schema | Trainer | Signature |
|---|---|---|---|---|---|---|
| Cashier | ____ | Pass / Retry | ____ | ____ | ____ | ____ |
| Service | ____ | Pass / Retry | ____ | ____ | ____ | ____ |
| Manager | ____ | Pass / Retry | ____ | ____ | ____ | ____ |
| Owner | ____ | Pass / Retry | ____ | ____ | ____ | ____ |

## Escalation

Stop when a payment or invoice state is not definitive, when an integrity/migration/restore check fails, when data is lost,
when a secret or PII leaks, or when a device may be unsafe. Keep the redacted evidence, keep the shop selling on a supported
path where possible, and hand over to the deployment owner with the correlation id, timestamps, app/schema version and the
exact steps taken.
