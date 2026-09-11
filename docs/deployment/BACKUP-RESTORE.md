# Backup and restore

**Applies to:** current local-first development build · **Schema:** 1 · **Owner:** Deployment · **Last reviewed:** 2026-09-11

## Backup policy

Use **Sao lưu & khôi phục** with authorized `DataBackupManage` access. Create a backup before update, migration, restore, device deployment or high-risk configuration. Khi lịch backup được bật và có thư mục đích, ứng dụng cũng tạo backup sau khi kết ca thành công. Scheduled/manual/close-shift backups include the SQLite snapshot, allowed assets/config and organization/store/device identity metadata; support logs and diagnostic ZIPs are operational evidence, not business backup content.

Màn hình cảnh báo khi backup tự động đang tắt, chưa từng thành công, lần gần nhất thất bại hoặc quá hạn. Ngưỡng quá hạn hiện tại là giá trị lớn hơn giữa 24 giờ và hai lần chu kỳ đã cấu hình.

Store packages on an approved protected destination separate from the workstation: USB được quản lý, ổ đĩa phụ, NAS hoặc thư mục OneDrive/Google Drive do khách hàng sở hữu. Không chỉ lưu backup cùng ổ vật lý với database. Pos không upload package hoặc dữ liệu bán hàng lên vendor cloud. The product does not define contractual retention, RPO or RTO yet; record the shop-approved schedule and retention in the go-live evidence rather than inventing values.

## Create and verify

1. Confirm no payment is `AwaitingPayment`, `PartiallyPaid`, `Pending` or `Unknown` and sufficient destination/free disk exists.
2. Create the backup and record app/schema version, operator, UTC/local timestamp, path and package checksum.
3. Use the product verification action; require readable manifest, exact sizes/checksums and SQLite `integrity_check=ok`.
4. Copy to the protected destination and verify again. A copied file that was not verified is not a usable backup.
5. Periodically restore the package into a clean test profile and complete the post-restore checks below.

## Restore on same or new machine

1. Stop sales, preserve the current data directory and confirm the package schema is not newer than the app supports.
2. Launch under the intended Windows account; DPAPI-protected license/update state is account-bound and may require authorized re-provisioning.
3. Select the package and review the validation preview (created time, app/schema version and organization/store/device identity). Continue only when the expected branch matches. A package carrying a Device ID requires explicit confirmation that this is an intended replacement/clone; otherwise restore remains disabled. The app creates a safety backup and stages restore for startup.
4. Restart once. If restoring onto a different physical machine, immediately assign a distinct Device ID/name in **Cài đặt → Định danh cửa hàng local** before operation; do not run two active installations with the restored Device ID. If application fails, the restore coordinator rolls back database/assets to the safety backup; do not delete staged/safety files manually.
5. Verify administrator login, active/closed shifts, latest paid order/payment, customer masking, cash/report totals, inventory/loyalty ledgers, configured provider states and one safe device preview/probe.
6. Create and verify a fresh post-restore backup before reopening sales.

## Failure and disaster exercise

For checksum, compatibility, integrity, disk-full, interrupted staging or startup failure: stop, retain original/package/safety backup and redacted diagnostics, and follow [RUNBOOKS.md](../support/RUNBOOKS.md). Never edit SQLite, remove WAL/journal files, blind-downgrade schema, or repeatedly apply the same uncertain restore.

A non-author must rehearse backup/change/restore on a clean profile/database and record elapsed time; observed timing informs future RPO/RTO decisions but is not a guarantee.

## Evidence

| Tester | Date/time | App/schema/commit | Source/destination | Checksum/integrity | Restore profile | Post-check | Evidence |
|---|---|---|---|---|---|---|---|
| ____ | ____ | ____ | ____ | ____ | ____ | Pass / Fail / Blocked | ____ |

**Impact review:** License Portal uses a separate PostgreSQL-backed commercial database and Data Protection key ring; the desktop SQLite backup package does not include portal accounts, provider links, server sessions or OIDC token material. Portal backup/restore must be handled as a paired PostgreSQL/key-ring operation in `docs/deployment/COMMERCIAL-PLATFORM.md`. Existing protected data, update/license account binding and provider secrets still require their documented provisioning rules.
