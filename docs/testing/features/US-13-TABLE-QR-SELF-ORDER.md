# US-13 — Table QR self-ordering

**Capability:** US-13 guest self-ordering over the shop LAN · **Routes:** **QR tự gọi món** (`/self-orders`) for staff, and the
guest web page at `http(s)://<POS host or LAN IP>/order/<token>` · **Applies to:** current development build (`src/Pos.Uno`) ·
**Schema:** 1 · **Owner:** Product QA · **Last verified:** 2026-12-12

> The guest installs nothing: staff print a store QR that carries the LAN web URL, the guest opens it on a phone on the same
> Wi-Fi and submits a request; staff approve the request into a bill.

## How to use this checklist

1. Use a dedicated, backed-up UAT profile/database.
2. Run `US13-01` onwards in order.
3. One status per case: `PASS`, `FAIL`, `BLOCKED`, `NOT RUN` or `RETEST REQUIRED`.

| App version/commit | Database/profile | Tester | Date/time |
|---|---|---|---|
| ____ | ____ | ____ | ____ |

## Scope

- Staff: **Cài đặt → Tính năng tùy chọn → QR tự gọi món qua LAN** (enable), LAN URL (empty means the app detects the POS IP), then
  **QR tự gọi món → Tạo QR cửa hàng → Phát hành QR**, request list, approval into a bill, revocation.
- Guest: open the URL, pick area/table, search the menu, choose options and quantity, submit, and see the `QR-…` code.

## Prerequisites

- Windows build per [`../../deployment/INSTALL-WINDOWS.md`](../../deployment/INSTALL-WINDOWS.md); a phone and the POS on the same
  reachable private Wi-Fi with client isolation off.
- Two synthetic accounts: one with `SettingsManage`, one without. Open a shift if the sales screen requires it.
- Self-order enabled and the firewall allowing the configured port (`POS_SELF_ORDER_ENABLED`, `POS_SELF_ORDER_PORT`,
  `POS_SELF_ORDER_PUBLIC_URL`).

## Test data

| Item | Value |
|---|---|
| Table | `QR-UAT-13`, active |
| Product | `QR UAT-13` |
| Token | the publish step generates it; revoke it at the end |

Record the baseline of requests, orders and bills before starting.

## Cases

| ID | Group | Must do | Must see | Status | Evidence / issue |
|---|---|---|---|---|---|
| US13-01 | Happy path | Enable self-order, publish a store QR, open the link on a phone, pick `QR-UAT-13`, add `QR UAT-13`, submit. On the POS open **QR tự gọi món**, wait for the request, approve it into a bill, then pay that bill. | The guest sees a `QR-…` code; the POS shows the request without a manual refresh; approval creates one bill with Server prices; the sale completes and the request is marked **Đã vào bill**. | RETEST REQUIRED | Request/approval and pricing are automated only. |
| US13-02 | Invalid/boundary | Submit an empty cart; choose an archived/inactive table; submit a token from another store; submit with a quantity of `0` or above the stock; open an expired/revoked token. | Each attempt is refused with a clear guest message; no request reaches the POS. | RETEST REQUIRED | — |
| US13-03 | Disabled/unavailable | Disable the self-order toggle, save, then reopen the guest link and the staff page. | The guest link refuses to serve the menu; the staff page explains the module is off; existing bills are unaffected. | RETEST REQUIRED | — |
| US13-04 | Permission denial | Sign in without `SettingsManage`; check the staff route and the toggle. | Route denied and no publish action; the guest page is unaffected by POS permissions. | RETEST REQUIRED | — |
| US13-05 | Restart/offline | With a pending request, restart the POS; then take the POS off the network and try to submit from the phone. | The pending request survives the restart with the same token; with the POS unreachable the guest gets a clear error and no partial request. | RETEST REQUIRED | — |
| US13-06 | Failure/retry/recovery | Double-tap send on the phone, retry after a lost response, and revoke the QR while a request is pending. | The anti-duplicate code produces one request; a retry returns the original result; a revoked token blocks new requests and never corrupts an existing one. | RETEST REQUIRED | — |

## Mandatory execution details

- Prices are always recomputed on the POS; the guest page never carries an authoritative price and never takes payment.
- A QR token does not expire on a timer but belongs to one store; revoking it stops new menus immediately.
- One request maps to at most one bill; approving twice must not create two bills.
- Evidence: guest screen with the `QR-…` code, POS request list before/after approval, the resulting bill and receipt.

## Related impact

- The bill created from a request behaves like any table bill (transfer, merge, split, payment); stock and promotions apply at
  checkout, not at request time.
- Kitchen/bar dispatch follows the bill, not the request.
- A revoked token affects only guest ordering; open bills continue normally.

## Cleanup

Revoke the published QR, archive the UAT table and product, clear the feature toggle, and reconcile any bill created during the
run (pay or cancel it through the normal lifecycle).

## Automated test mapping

- Real app: the self-order group in `tests/Pos.E2E.Tests/Uno/*`, run with `POS_RUN_UNO_E2E=1`; a skipped test is **NOT RUN**.
- Core: request/approval contracts, token revocation and reprice-on-approval in `tests/Pos.Core.Tests`.
- A real phone pass is manual: it depends on the Wi-Fi network, not on the software alone.

## Manual evidence

| Independent tester | Date/time | App/schema/commit | OS/profile | Result | Redacted evidence |
|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

## Known limitations

No physical phone/browser matrix (Safari, Chrome, in-app browsers) has been recorded, and no offline or multi-store run exists.
