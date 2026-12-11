# LAN saved-bill merge — restricted development slice

**Version:** Development/schema 1 · **Owner:** Development/Product QA · **Last automated verification:** 2026-10-01 · **Independent/manual verification:** NOT RUN.

## Command and boundary

Merge one table-bound Open source into one different table-bound Open target. Observe both bill revisions and both table IDs/revisions. Server requires SalesAccess, open shift and Sales/Tables entitlement on POST `/api/v1/bills/merge` and `/receipt`, including replay. Price, actor and totals are never accepted from client.

Both bills must own active tables without reservation ownership; neither may have committed order/payment session or attached reservation/deposit. VAT, full customer snapshot, order source, channel and branch must match. Reject adjustments (including discounts/coupon/loyalty), applied price rules and service charges; these need explicit server workflow. Maximum merged line count 1000. This is not multi-source/takeaway/full-parity merge.

Server concatenates exact captured lines without coalescing or catalog repricing. Notes/options, preparation and line price/override provenance remain serialized. Existing local BillOperations.Merge copies fewer line fields, so new command does not use that copier. Combined authoritative total must equal original total sum; VAT rounding drift rejects merge rather than silently altering money.

One transaction increments both bill and table revisions, marks source Merged, releases source table, retains target ownership, writes bill/table audit, exact actor/shift/payload receipt, workspace hints and existing kitchen routing baseline/notice. Original kitchen ticket/progress is retained; routing is not a New preparation resend. Receipt is checked before current-state guards; replay cannot release a reassigned source. 409 returns safe current bill and table summaries; no automatic rebase.

Client uses shared Dialog/searchable PosCombobox. Observations freeze on source open/target selection. Existing endpoint/pin-bound `pos.lan.client.bill-edit-intent.v1` appends exclusive Merge kind 7 and saves before POST. Unknown reply blocks new commands, checks exact receipt, retries original command ID and survives restart/absent source. Modal exposes error/recovery; closing is not cancellation. Authoritative rejection invalidates old selection; explicitly reopen/select before new intent. Invalid/mixed/wrong-server storage remains support-blocked.

## Evidence and limitations

- Core **59/59**, `tests/Pos.Core.Tests/TestResults/lan-merge-core-final.trx`: exact line/total preservation, source terminal state/table release, both-table revision bumps and hints, actor/shift/changed-payload receipt, replay after reassignment, rollback, two-source concurrency, stale revisions/ownership/archive/reservation/payment/order denial, metadata/discount/capacity/VAT-rounding policy, kitchen routing without resend, plus transfer/workspace/bill-operation/intent regressions. Initial 52/52 superseded.
- App **119/119**, `tests/Pos.Uno.Tests/TestResults/lan-merge-app-final.trx`: real pinned-host merge/replay/exact receipt/conflict/tombstone and Tables/revocation denial; actual ConfiguredLanClient serializer with injected in-memory SecureStorage; page target validation, both observed bill/table revisions, persistence failure/pre-POST save, original-ID modal retry and restart/absent-bill receipt without repost; deployment/design regressions.
- Windows Local-role build 0 warnings/errors. App test build completed with existing CS0067 only. Combined build/test command timed out after successful test build/discovery, with no PASS; separate fresh `--no-build` run above provides evidence. Impeccable detector `[]`.

Self-review performed, independent review NOT RUN. No new role-package, focused merge WebView/two-device, desktop/narrow visual/keyboard, Android, physical LAN, device encryption, printer, signed update/deployment or manual UAT evidence. Full WebView deliberately not run; targeted suites cover changed transactional/API/storage/UI boundaries, not hardware/deployment acceptance. Recommended next verification: focused LAN merge/restart/concurrent-client/visibility WebView with fresh role binaries, then independent real-device cases. US-01/US-02/US-33 RETEST REQUIRED; never restore manual PASS from automation.

## Vietnamese operator/trainer

Chọn **Gộp đơn** trên đơn nguồn → tìm **Đơn đích** đang mở trên bàn khác → **Xác nhận gộp đơn**. Đọc kỹ nguồn/đích: nguồn sẽ đóng và trả bàn; món chuyển vào đích, không gửi bếp làm lại.

Mất phản hồi: chưa xác nhận. Dùng **Kiểm tra và thử lại gộp đơn** trong hộp thoại, hoặc **Kiểm tra và thử lại sửa đơn** sau khi đóng/khởi động lại. **Đóng** không hủy yêu cầu đang đối soát. Không tạo yêu cầu mới, xóa dữ liệu, đổi máy chủ/pin hay thu tiền trên đơn liên quan khi chưa rõ kết quả. Xung đột: đóng, kiểm trạng thái tải lại, chọn lại và xác nhận quyết định mới. Khác khách/VAT/kênh/chi nhánh, discount/service charge/đặt bàn/tiền cọc hoặc giao dịch đang tồn tại cần xử lý ở máy chủ; không tự bỏ dữ liệu để ép gộp.

## Manual acceptance cases

Record matching app/schema/role versions, independent tester/date, synthetic profile and redacted evidence; capture baseline order/cash/inventory/loyalty/invoice/report/audit.

1. Notes/options and prepared lines: confirm source Merged, source Available/no code, target same order/table with exact lines and sum total, both revisions increment, audit and two-client refresh/tombstone. Cancel before submission leaves everything unchanged.
2. Original kitchen tickets/progress/print count unchanged, routing notice only at target, replay adds nothing; verify real printer separately.
3. Either bill/table changes, ownership replaced, archived/reserved table, payment/order/locked bill, different customer/VAT/source/channel/branch, discounts/service charges and >1000 lines: reject without partial write. VAT rounding drift also rejects. Explicit fresh selection required after 409.
4. Missing SalesAccess, closed shift, revoked user and expired/missing Sales/Tables licence deny mutation/receipt. Empty target choices, invalid selection, disabled/recovery states, desktop/narrow and keyboard/modal focus behave correctly.
5. Two sources race same observed target: one commit, other source remains Open/owned. Drop reply after commit, reuse source table for another order, restart: exact receipt clears intent without new merge or releasing reassigned source.
6. Storage save failure, malformed/mixed/unknown/wrong-server state support-blocks POST; no destructive reset. Recovery still works for absent source via original actor/shift/session.
7. Only bill/table/kitchen routing audit changes; cash/stock/loyalty/invoice/order-report counts remain baseline. Cleanup synthetic data using supported workflow only after reconciliation.

## Deployment, backup, rollback and support

No new env/config/provider/secret/installer option, port or default. Append kind 7 to existing client key; matching Server/Client update and restart required. Old client fails closed on unknown kind; old server may not support endpoint. Do not mix versions or downgrade/erase unresolved intent.

Lazy `lan_bill_merge_commands` belongs to normal server SQLite backup; receipts must not be pruned. Client intent remains device-bound SecureStorage, not server backup. Reconcile before profile/role/endpoint/pin change or downgrade. Support preserves original actor/shift/payload/command/server/pin and queries exact receipt; current location, free table, notification or Merged state alone is not receipt proof. Escalate unavailable original identity/shift rather than editing ledger/storage.

Installation prerequisites/version identity/data paths/permissions/unattended/uninstall retention, backup format and payment-provider configuration: No impact reviewed. Existing kitchen routing mechanism is used, but hardware UAT still required. Independent clean-machine signed deployment/update/restore/rollback and training rehearsal NOT RUN. Next fixed order: split, remaining LAN workflows, acceptance gates; spec not Done.
