# Mobile waiter over the trusted LAN (US-28)

**Applies to:** app 1.0.0, schema 1 · **Owner:** Product Operations · **Last reviewed:** 2026-12-12

## Purpose

Authorised floor staff can use a phone or tablet on the shop LAN to see tables and the current sellable menu and to update an
unpaid table bill. Counter sales keep working locally when the waiter network is down; the waiter surface is an add-on, never
a replacement for the till.

The 2026-10-10 change only made the strict draft JSON reject unsupported fields; cashier/waiter screens, supported
product/option choices, permissions and operator steps are unchanged, and there is no new configuration key.

## Connect on the internal network

The staff device surface is enabled automatically; there is no separate LAN switch in **Cài đặt**:

1. Open **Thiết bị phục vụ** (`/waiter-devices`); the guest self-order module does not need to be on.

> The two LAN entries are split by role: **Thiết bị phục vụ** exists on the machine that hosts the shop data
> (Local or LanServer) and pairs waiter phones; **Kết nối máy chủ LAN** exists only on a Client build, which is what a
> device uses to join the shop. Opening the wrong one shows a message saying which machine it belongs to.
2. On a phone joined to the same private network, open the HTTP address shown on that page.
3. If you need a different port or address, an administrator sets it per
   [`../deployment/CONFIGURATION.md`](../deployment/CONFIGURATION.md) (`POS_WAITER_ENABLED`, `POS_SELF_ORDER_PORT`,
   `POS_SELF_ORDER_PUBLIC_URL`) and restarts the app.

Only allow inbound TCP from the trusted private LAN and never port-forward the waiter port to the internet.
`POS_WAITER_ENABLED` set to a false value is a forced-off switch for deployment/testing policy only; when the module is off,
the waiter routes refuse access instead of silently degrading.

## Roles and pairing

1. In **Tài khoản**, grant both **Truy cập bán hàng** and **Thiết bị phục vụ LAN** to the role that will pair devices.
2. In **Thiết bị phục vụ** (`/waiter-devices`) choose **Ghép thiết bị** and **Phát hành QR**.
3. On the phone on the same LAN, scan the QR code, give the device a recognisable name and press **Ghép thiết bị này**. You do
   not type an eight-character code, an account or a password into the phone.
4. The QR/pairing code does not expire by time but pairs a single device. A paired device keeps working until a manager presses
   **Thu hồi**.

## Operation and recovery

Pick a table, search or filter the menu and tap the product card exactly as on the guest self-order screen. In the dialog
choose options, quantity and note, then press **Thêm vào bill** / **Lưu bill**.

If Wi-Fi drops while saving, the screen reports that the outcome is unknown. Reuse the same **Lưu bill** action once the
connection returns: the client keeps the pending idempotency key, so the POS returns the original result instead of creating a
second line.

To remove access immediately, press **Thu hồi** next to the device in **Thiết bị phục vụ**, or deactivate the employee/role and
remove one of the two required permissions. Device, employee and bill-revision checks all fail closed.

## Boundaries

- The waiter surface never exposes payment, refunds, settings, reports or user administration.
- Bills that are locked for payment cannot be edited from a phone.
- Never share an account, and never pair a device on an untrusted network.
- Evidence for this feature is automated; a physical multi-device run over a real Wi-Fi network is still recommended.
