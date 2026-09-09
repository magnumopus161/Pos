# Update and rollback

**Applies to:** development build after `7337bbc` · **Schema:** 1 · **Owner:** Deployment · **Last reviewed:** 2026-09-08

Before update: stop new sales, ensure no payment/print/invoice operation is in progress, confirm disk space, record app/schema version, and create plus validate a backup. Apply only a signed artifact from the approved channel.

US-21 introduces no database schema change. After update verify login, open shift, latest paid order/report, one file-preview device test, correlation persistence after restart, diagnostic export redaction and backup creation. Existing device profiles remain unchanged.

US-12 adds idempotent local outbox/settings tables and a separately deployed `Pos.Cloud` SQLite projection. Before desktop update, allow pending sync to finish when possible but never delay local sales solely for cloud. After update verify the default remains disabled for unconfigured shops, one local sale while cloud is unavailable, and one successful aggregate sync for enabled shops. Back up `POS_CLOUD_DATA_DIR` before cloud-service update. A desktop rollback must preserve `pos.db3`; old app versions ignore additive outbox tables. A cloud rollback must remain schema-1 compatible or restore the validated pre-update cloud database. Rotating HMAC or owner credentials requires coordinated environment updates and process restart; never copy values into tickets or logs.

Rollback only to an app version explicitly compatible with schema 1 and restore neither database nor app data blindly. If install or startup is interrupted, preserve app data and logs, stop sales, and escalate. The rollback decision owner and deadline must be recorded in the go-live checklist. Pilot/stable channel automation is not currently supported and remains a release limitation.
