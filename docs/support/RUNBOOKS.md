# Support runbooks

## Collect diagnostics

1. Sign in with `Support.Diagnostics` permission and open **Hỗ trợ**.
2. Reproduce only with a `TEST-*` job; do not create a customer order to probe hardware.
3. Copy the short correlation ID shown by the test.
4. Export the diagnostic bundle and attach it to the support case through the approved channel.
5. Do not attach `pos.db3`, backup files or raw customer exports unless the data owner explicitly authorizes the transfer.

The bundle contains app/runtime/OS version, database schema and integrity status, redacted device configuration and rotated support events. It excludes the database, credentials, provider tokens and full customer data.

## Printer/label result is Failed

- Verify power, paper, driver/profile, host and port.
- For TCP, run network endpoint test before another print.
- A failed result may be retried at most once by the diagnostic action.
- If state is **Unknown**, inspect the physical output before retrying to prevent duplicate receipts/labels.
- Never replay payment to repair printing. Use the persisted print/reprint job flow.

## Cash drawer failure

- Drawer test requires an authenticated user, open shift and support/settings permission.
- Verify the drawer is connected through the certified printer/adapter.
- Never create or replay a cash payment to test the drawer.
- An unconfigured adapter must return a safe failure; it is not a successful hardware test.

## Network endpoint failure

- Enter only `host:port`, `tcp://`, `http://` or `https://` endpoints. Never include user info, token or password.
- The test opens TCP only and sends no sale/customer payload.
- Check DNS/routing/firewall/VLAN locally. Escalate after two bounded failures with the correlation ID.

## Diagnostic/log storage

Support logs are JSONL, redacted before write/export, rotate at 2 MiB and retain seven rotated files. If the support directory grows unexpectedly, preserve one bundle, stop the app, archive the folder securely and investigate before deletion.

## Escalation minimum

Include location, app version, Windows build, device model/firmware/driver, connection, timestamp, correlation ID, expected/actual result and redacted bundle. Never paste passwords, API keys, full phone numbers, customer email or raw database content into a ticket.
