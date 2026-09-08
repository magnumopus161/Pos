# Backup and restore

**Applies to:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Deployment · **Last reviewed:** 2026-09-07

Use **Sao lưu dữ liệu** with the required permission. Create backups before updates or device deployment, validate package checksum/readability, protect the destination, and periodically restore into a clean test profile. Never overwrite live data without the confirmation workflow and a safety backup.

US-21 does not change the database or backup format. Support logs and exported diagnostic ZIPs are operational artifacts, not business backup content; retain or delete them under support/privacy policy. After restore verify app/schema compatibility, administrator login, latest order/payment/report, one device probe and a fresh backup. RPO/RTO are not yet contractually defined and must be agreed before GA.
