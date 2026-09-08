# Manager guide — device checks

**Applies to:** development build after `7337bbc` · **Owner:** Product Operations · **Last reviewed:** 2026-09-07

Users with `SettingsManage` can open **Kiểm tra thiết bị** from navigation.

- **In thử hóa đơn / In thử tem:** produces clearly marked test output and never creates a sale.
- **Thử mở két:** requires an open shift. `Chưa cấu hình` means deployment action is required; it is not success.
- **Kiểm tra mạng:** enter the approved hostname/IP and port. The value is not saved or included in diagnostics. TCP success proves reachability only.
- Each result has a correlation ID. Give that ID—not customer data or credentials—to support.
- **Xuất gói chẩn đoán:** creates a redacted ZIP. Inspect it before transferring and delete the temporary copy when the case closes.

Retry a failed/timeout test once after checking power, media, cable and approved network settings. Do not repeat payments, repeatedly print uncertain jobs, change firewall rules, or force a drawer. Escalate after the controlled retry using `docs/support/RUNBOOKS.md`.

A software success or file preview does not certify hardware. Physical devices remain `Not certified` until the deployment checklist is signed.
