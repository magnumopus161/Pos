---
status: done
story: US-15
updated: 2026-09-07
---

# US-15 — Sao lưu, khôi phục và xuất dữ liệu

## Implemented

- SQLite online snapshot backup packaged with manifest, format/schema version, file lengths and SHA-256 checksums.
- Atomic `.partial` publication, manual backup, persisted scheduled backup and app-lifetime scheduler.
- Backup includes database, local backup configuration and `user-assets`.
- Admin-only restore with explicit `KHÔI PHỤC`, full package validation, SQLite integrity check, safety backup and restart-time replacement with rollback files.
- Pending restore is applied before stores are constructed; restored old schemas run normal SQLite migrations on startup.
- Portable UTF-8 ZIP/CSV export for orders, customers, inventory movements, cash ledger and financial corrections.
- User-facing `/data-protection` page and dedicated permission.

## Evidence

- `CommercialSafetyTests.Backup_restore_roundtrip_is_verified_and_old_order_schema_migrates`
- `CommercialSafetyTests.Corrupt_backup_is_rejected_without_touching_live_database`
- `WebViewCommercialSafetyTests.Backup_change_restore_roundtrip_recovers_database_and_assets`
- Focused WebView TRX: `tests/Pos.E2E.Tests/TestResults/us15-us17-latest-final.trx`
