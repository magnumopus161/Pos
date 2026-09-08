# Canonical configuration catalog

**Applies to:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Deployment · **Last verified:** 2026-09-07

This is the canonical source for runtime configuration. Never place production credentials in tickets, logs, screenshots, or diagnostic bundles.

| Key/name | Source | Purpose | Type / allowed values | Default | Required when | Scope | Sensitive | Restart required | Safe example | Validation / error | Introduced |
|---|---|---|---|---|---|---|---|---|---|---|---|
| Receipt printer adapter | UI: Cài đặt | Receipt transport | `FilePreview`, `WindowsRaw`, `Tcp9100`, `UsbCom` where implemented | `FilePreview` | Printing receipts | Machine | No | No | `FilePreview` | Unsupported adapters must not report success | Existing |
| Receipt paper width | UI: Cài đặt | ESC/POS layout | `58` or `80` | `58` | Receipt printing | Shop | No | No | `58` | Rejected outside supported widths | Existing |
| Label enabled | UI: Cài đặt | Enable cup labels | Boolean | `false` | Label printing | Shop | No | No | `false` | Disabled probe reports `Chưa cấu hình` | Existing |
| Label transport | UI: Cài đặt | Label output | `FilePreview`, `TsplTcp` | `FilePreview` | Label enabled | Machine | No | No | `FilePreview` | Invalid enum rejected | Existing |
| Label host / port | UI: Cài đặt | TSPL TCP destination | Hostname/IP; port `1..65535` | host empty; port `9100` | `TsplTcp` | Machine | Endpoint is restricted | No | `printer.example.test:9100` | Invalid address/port rejected; host masked in diagnostics | Existing |
| Support network host / port | UI: Kiểm tra thiết bị | One-time TCP reachability probe | Hostname/IP; port `1..65535` | host empty; port `9100` | Manual endpoint test | User action | Endpoint is restricted | No; not persisted | `device.example.test:9100` | Invalid input returns safe failure; value is never logged | US-21 |
| Support probe timeout | Code constant | Bound hardware calls | 5 seconds | 5 seconds | Every probe | App | No | App update | `5 seconds` | Timeout returns a retryable safe result | US-21 |
| Support log retention | Code policy | Bound diagnostic logs | 5 files, 256 KiB/file, 14 days | As listed | Support probes | Machine | Logs are redacted | App update | N/A | Old files are deleted during append | US-21 |
| `--e2e-data` | Command line, DEBUG only | Isolated automated-test data | Directory path | unset | WebView E2E | Test process | Treat as restricted | Process start | `--e2e-data=C:\temp\pos-e2e` | Ignored outside DEBUG | Existing |
| `POS_RUN_WEBVIEW_E2E` | Environment, test only | Permit real WebView tests | `1` to run | unset | WebView evidence | Test process | No | Test process | `1` | Unset tests are skipped and not passing evidence | Existing |

No new secret-store field, installer property, production environment variable, provider portal setting, or firewall rule is introduced by US-21.
