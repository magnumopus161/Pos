# Diagnostic bundle

**Applies to:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Support · **Last verified:** 2026-09-07

## Create and inspect

1. Sign in with `SettingsManage` and open **Kiểm tra thiết bị**.
2. Reproduce one bounded test and copy its 12-character correlation ID.
3. Select **Xuất gói chẩn đoán** and save the ZIP to an approved temporary location.
4. Before sending, inspect `manifest.json`, `system.json`, `configuration.json`, `recent-probes.json` and `logs/`.
5. Confirm it contains build/schema/OS, masked adapter configuration, correlated results and retained logs only.
6. Delete the transmitted local copy after the support case closes according to shop policy.

## Redaction contract

The exporter uses an allowlist; it does not serialize settings objects or exceptions. It excludes database contents, orders, payments, customer identity/contact, seller address/tax/phone, invoice secret references, QR accounts, usernames, device hostnames/IPs and raw endpoints. Configured endpoints appear only as `***:<port>`.

Logs retain at most five files, rotate at 256 KiB and expire after 14 days during the next append. Each line is one JSON probe result with kind, safe status/message, correlation ID, start time and duration.

If inspection finds restricted data, **do not send the bundle**. Delete it, preserve only the correlation ID, and escalate as a privacy incident.
