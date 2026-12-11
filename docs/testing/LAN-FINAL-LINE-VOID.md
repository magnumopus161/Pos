# LAN final-line void — implementation and acceptance guide

**Version:** Development/schema 1 · **Owner:** Development/Product QA · **Last automated verification:** 2026-10-01 · **Manual/independent verification:** NOT RUN.

## Supported boundary

Separate `LanVoidFinalLineCommand` observes bill revision, sole-line fingerprint, table ID and table revision. Ordinary remove-line retains its existing contract: never empty an Open bill. New authenticated bounded POST `/api/v1/bills/void-final-line` and `/receipt` require SalesAccess, open shift and Sales/Tables entitlement.

Eligible: table-bound Open bill with exactly one safe New line. Reject orders/payment sessions, kitchen tickets, reservation/deposit snapshots, combos, prepared lines, inventory/unit-price overrides, bill pricing adjustments, archived/lost-owner/reserved tables. This is not paid-order void/refund, kitchen cancellation or full bill parity.

One transaction preserves CartJson as history, advances bill to Voided, releases table to Available, clears order code, advances table revision, writes bill/table audits, actor/shift exact receipt and workspace events. Conflict returns current safe bill/table summaries. Identical replay writes nothing; changed payload/actor/shift cannot reuse the command ID. A missing active bill, free table or notification does not prove commit.

Client confirmation saves exclusive FinalLineVoid intent before POST under existing endpoint/pin-bound `pos.lan.client.bill-edit-intent.v1`. Unknown replies retain intent and block competing sales; receipt recovery or original-ID retry survives restart and an absent bill. Malformed/wrong-server storage requires support, not overwrite or operator clearing.

## Automated evidence

- Core **60/60**, `tests/Pos.Core.Tests/TestResults/lan-final-line-core-final.trx`: rollback on journal failure, historical snapshot, table and bill audits/tombstones, restart/replay, actor/shift/exact-payload receipts, concurrent stores, stale/unsafe/state/ownership/kitchen/reservation guards and expanded workspace writer inventory including partial store implementation.
- App **110/110**, `tests/Pos.Uno.Tests/TestResults/lan-final-line-app-final.trx`: real pinned HTTPS command/receipt/conflict/replay/module/revocation, actual ConfiguredLanClient serializer with injected in-memory ISecureStorage, explicit UI confirmation, save-before-POST/storage failure, same-ID retry and absent-bill receipt without repost. Final test Data DLL hash matches freshly compiled Data DLL. This does not test device encryption.
- Windows Local-role app build: 0 warnings/errors, before final Data-only guard/audit hardening. Final Data and App test assemblies rebuilt; no new role packages claimed. Initial diagnostic/narrower runs superseded by final artifacts. Existing unrelated compiler warnings remain in test projects. Impeccable detector `[]`, diff whitespace clean.

Self-review added kitchen/deposit/partial-reservation guards and table audit. Independent review, new role packaging, WebView/two-device void, desktop/narrow visual verification, Android, physical LAN, device encryption, signed packages/hardware and manual UAT NOT RUN. Focused tests cover changed bounded contracts; full WebView suite intentionally not run. Required follow-up: focused LAN void/restart/concurrent-client/table-visibility E2E and manual cases below. US-01/US-02/US-33 RETEST REQUIRED; no manual PASS restored.

## Operator/trainer procedure

Trong đơn đang mở chỉ còn một dòng món, chọn **Hủy đơn và trả bàn**. Đọc cảnh báo; **Giữ đơn** bỏ qua, hoặc xác nhận **Hủy đơn và trả bàn**. Toàn bộ số lượng của dòng bị hủy; lịch sử vẫn giữ. Bàn chỉ trở về trống khi máy chủ xác nhận. Không dùng để hoàn tiền, hủy món đã gửi chế biến hoặc đơn có đặt bàn/tiền cọc/giao dịch/điều chỉnh giá.

Mất phản hồi: chưa xác nhận, không coi là thành công. Chọn **Kiểm tra và thử lại sửa đơn**, giữ cùng profile/máy chủ/pin. Không xóa dữ liệu hoặc tạo yêu cầu khác trước đối soát. Xung đột: tải trạng thái máy chủ, kiểm chủ bàn/đơn rồi quyết định lại.

## Manual retest

Record app/schema/roles, tester/date and redacted evidence on isolated synthetic profiles. Person other than author must run acceptance.

1. One New line, quantity >1, options/note: cancel confirmation preserves bill/table. Confirm void: active bill disappears, history remains, table Available/no order code, one bill/table audit. Other client refreshes through workspace hints. Cash/order/stock/loyalty/invoice baseline unchanged.
2. Multi-line/prepared/combo/priced/reserved/deposit/kitchen/payment/paid state denied with no partial release. Archived area/table, lost owner and stale bill/table/fingerprint conflict; reload then explicit new decision.
3. Missing SalesAccess, closed shift, expired or Sales-only licence deny command and receipt. No local success.
4. Drop reply after commit; restart same client profile. Exact receipt clears original intent without repost. Reassign released table before recovery: old receipt must not release new owner. Two distinct same-revision commands yield one commit/one conflict.
5. Storage failure blocks POST; invalid/mixed/wrong-server or competing persisted intents support-block. Check keyboard labels, desktop/narrow confirmation, empty/populated and disabled states.
6. Verify audit/workspace and downstream financial baseline. Reconcile every pending intent before supported cleanup; never edit SQLite or delete SecureStorage to force PASS.

## Update, backup, rollback and support

No new env/config/secret/provider/installer option, port or default. Existing intent enum appends FinalLineVoid value 5. Matching Server/Client update and restart required. Back up server SQLite and reconcile pending commands before updating or rolling back. Lazy `lan_bill_final_line_void_commands` ledger is part of normal server backup; no pruning. Client intent remains device-bound SecureStorage, not server backup.

Older clients cannot recover new kind and fail closed: do not downgrade or erase unresolved state. Support checks exact CommandId/payload plus original actor/shift and endpoint/pin; restoring compatible session/profile is supervised. Do not infer outcome from table status or release it again after reassignment. Unavailable/malformed state must remain pending for escalation.

Installation prerequisites, immutable package role, paths/permissions, unattended and uninstall retention: No impact reviewed. Hardware/payment routing: No impact reviewed; this command refuses existing financial/preparation state. Signed deployment/update/rollback and clean-machine independent rehearsal remain NOT RUN.

Remaining fixed order: transfer, merge, split, other LAN workflows and acceptance gates. Whole spec remains incomplete.
