# US-21 manual feature test — hardware support and diagnostics

**Capability:** US-21 · **App:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Deployment QA · **Last verified:** 2026-09-07

**Scope:** protected receipt/label/drawer/network tests, correlation logs, retention and redacted export. **Out of scope:** declaring any untested physical model certified or adding new drivers.

## Preconditions and test data

Use Windows with WebView runtime, a clean test database/profile, administrator and cashier accounts, an open test shift, approved test devices and non-production endpoints. Use only synthetic names and no real token, tax/customer contact or private screenshot.

## Tests

1. **Happy path:** as administrator, open **Kiểm tra thiết bị**. Test file-preview receipt and enabled file-preview label; verify marked output, success, duration and unique correlation IDs. For each onsite device, verify physical output/motion against `HARDWARE-COMPATIBILITY.md`.
2. **Invalid/boundary:** submit empty/invalid host and ports `0`, `65536`, and nonnumeric text. Expect a safe error, no endpoint in result/log and no order/payment change.
3. **Unavailable/retry:** disconnect each device or use a controlled unavailable endpoint. Expect failure/timeout within five seconds. Restore it and retry once; expect a new correlation ID and successful recovery where hardware supports it.
4. **Disabled/unsupported:** disable labels and use the unconfigured drawer adapter. Expect `Chưa cấu hình`, never false success.
5. **Permission denial:** sign in as cashier without `SettingsManage`; the navigation link is absent and direct `/hardware-support` navigation redirects to access denied. No artifact or device call occurs.
6. **Persistence:** produce results, restart the app, return to the page and verify retained correlation rows.
7. **Export/privacy:** seed synthetic sentinel values in seller phone, invoice secret and endpoint. Export the ZIP and inspect every entry; none may appear. Verify manifest hashes/lengths, version/schema, masked configuration and relevant correlation IDs.
8. **Retention:** exceed 256 KiB and five files or age files beyond 14 days in a test profile; run another probe and verify rotation/deletion while current evidence remains.
9. **Narrow viewport:** at 390 × 844 verify headings, labels, buttons, results and certification warning remain readable without horizontal clipping.
10. **Downstream effects/cleanup:** verify order/payment/report/cash/stock/loyalty/invoice counts are unchanged. Remove test output, exported ZIP and test profile after evidence is retained safely.

## Automated mapping

- `tests/Pos.Core.Tests/HardwareSupportTests.cs`: success/configuration failure, no financial mutation, timeout/retry/restart, rotation/export redaction, permission boundary.
- `tests/Pos.App.Tests/AccessibilityAuditTests.cs`: static accessibility and shared controls.
- `tests/Pos.E2E.Tests/WebViewHardwareSupportTests.cs`: real WebView actions, restart state, export and narrow layout.
- Command/evidence: focused tests listed in the implementation spec; latest TRX is `tests/Pos.E2E.Tests/TestResults/us21-hardware-support.trx` after execution.

## Manual/hardware evidence

Not yet executed on physical hardware. Tester/date/models/results: **Pending**. Until signed evidence is attached, all physical models remain `Not certified`; US-21 cannot be used as a physical-device GA sign-off.

## Operational impact

Receipt/label tests create marked preview/device output only. There is no order, payment, report, cash ledger, stock, loyalty, invoice, backup format or database schema mutation. Deployment gains a protected route and local redacted logs. Update/rollback and backup payload compatibility are unchanged.
