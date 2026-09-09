# Mobile waiter over secure LAN (US-28)

## Purpose

Authorized floor staff can use a phone or tablet on the shop LAN to view tables and the current sellable menu, update an unpaid table bill, and send only new changes to bar/kitchen. Counter sales continue locally when the waiter network is unavailable.

## Secure deployment

The feature is disabled by default. Configure the POS process before startup:

- `POS_WAITER_ENABLED=1`
- `POS_SELF_ORDER_PORT=<LAN port>`
- `POS_SELF_ORDER_PUBLIC_URL=https://<POS host>:<port>`
- `POS_WAITER_CERT_PATH=<path to a trusted PFX>`
- `POS_WAITER_CERT_PASSWORD=<certificate password>`

Allow the selected inbound TCP port only from the trusted shop LAN. Do not expose it through Internet port forwarding. Install the issuing CA on managed waiter devices when an internal certificate is used. Production builds reject plaintext waiter routes. `POS_WAITER_ALLOW_INSECURE_LOOPBACK=1` is compiled for DEBUG-only loopback E2E use and must not be deployed.

## Roles and pairing

1. In **Tài khoản**, grant both **Truy cập bán hàng** and **Thiết bị phục vụ LAN** only to the intended waiter role.
2. In **QR tự gọi món**, select **Ghép thiết bị** and issue the one-time eight-digit code.
3. On the phone, open the displayed HTTPS `/waiter` address and enter the code, employee username/password and a recognizable device name.
4. The code expires after ten minutes and is consumed once. The device session expires after eight hours. Pairing and bearer secrets are stored only as hashes by POS; the bearer token stays in browser session storage.

## Operation and recovery

Select a table, change item quantities/options, and save. Prices, options, promotions, service charge, VAT, availability, account state and bill revision are checked again by POS. A stale or payment-locked bill is never overwritten; reload, review and submit a new intent.

If Wi-Fi drops, the screen reports that the outcome is unknown. Use the same **Lưu bill** action after connectivity returns: the client retains the pending idempotency key so POS returns the original result instead of creating a second revision. Never assume success while the offline warning is visible.

To remove access immediately, use **Thu hồi** beside the device in **QR tự gọi món**, or deactivate the employee/role/remove either required permission. Device, employee, bill revision and kitchen-send actions remain in the local waiter audit. Rotate the TLS certificate and review firewall scope according to the shop security procedure.
