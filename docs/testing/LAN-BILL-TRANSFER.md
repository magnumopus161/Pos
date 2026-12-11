# LAN saved-bill transfer — acceptance and recovery

**Version:** Development/schema 1 · **Owner:** Development/Product QA · **Last automated verification:** 2026-10-01 · **Independent/manual verification:** NOT RUN.

## Implemented boundary

`LanTransferBillCommand` observes bill revision, source table/revision and target table/revision. Existing local TransferAsync is unchanged. Supported LAN flow moves a table-bound Open bill to a different active Available table. Reject stale bill/either table, wrong source ownership, archived area/table, table reservation ownership, attached reservation/deposit, committed order or any payment session. Takeaway and occupied-target merge are not implemented by this command.

Server uses captured cart state, not client prices or actor. Lines, options, notes, VAT, customer, money/adjustment/service-charge and preparation snapshots remain unchanged apart from table. One SQLite transaction transfers ownership, increments bill and both table revisions, writes bill/table audit, actor/shift/exact-payload receipt and workspace hints. Existing kitchen history/progress is not rewritten or resent; prepared orders receive routing notice only. Ordinary receipt replay runs before current-state guards and cannot release a subsequently reused source table.

Bounded authenticated POST `/api/v1/bills/transfer` and `/receipt` require live SalesAccess, open shift and Sales/Tables entitlement. 409 carries current safe bill/source/target summaries; no silent rebase. Payload reuse with another actor/shift or changed intent is Invalid; receipt is exact intent only.

Client uses shared Dialog, searchable PosCombobox and field-local target error. Selection freezes source/bill/target observations. Exact exclusive Transfer intent is saved before POST in existing endpoint/pin-bound `pos.lan.client.bill-edit-intent.v1` (appended kind 6). Unknown reply blocks new intent and retains original ID; recovery is available inside dialog and after restart, including absent bill. Conflict clears rejected intent and disables old dialog; operator must explicitly reopen/select refreshed state. Closing dialog does not cancel a persisted request. Invalid storage is support-blocked, not erased.

## Evidence

- Fresh Core **76/76**, `tests/Pos.Core.Tests/TestResults/lan-transfer-core-final.trx`: transfer snapshot/audits/events, both-table rollback, replay/reassigned-source safety, actor/shift/exact receipt, stale/ownership/archive/reservation/deposit/payment/order denial, two bills racing one observed target, prepared routing without original-ticket mutation or resend, plus preceding bill/final-void/workspace/intent regressions.
- Fresh App **115/115**, `tests/Pos.Uno.Tests/TestResults/lan-transfer-app-final.trx`: real pinned-host round-trip transfer/return/409/exact replay/receipt and Tables/revocation denial; actual ConfiguredLanClient serializer with injected in-memory ISecureStorage; page target validation, preserved observed revisions, save-before-POST/storage failure, same-ID retry, restored absent-bill receipt, modal recovery and explicit fresh selection after conflict; deployment/design contract regressions.
- Windows Local-role app build **0 warnings/errors**; final App test build 0 errors, existing CS0067 warning. Impeccable detector `[]`; diff whitespace clean. Initial test compile used TablesAsync snapshot incorrectly; fixed to `.Tables`, no tests ran on failed compile. Earlier Core 74/74 and App 114/114 are superseded by final artifacts.

Self-review performed; independent review NOT RUN. Full WebView suite deliberately not run: targeted suites cover changed command/storage/UI/atomic workspace boundaries. New role packages, focused WebView/two-device transfer/restart/routing visibility, desktop/narrow visual and keyboard behavior, Android, physical LAN, device SecureStorage encryption, signed deployment, actual printer/hardware and manual UAT NOT RUN. Run focused LAN transfer/recovery/concurrent-client E2E and independent manual cases below before acceptance. US-01/US-02/US-33 remain RETEST REQUIRED; automation does not restore manual PASS or full parity/spec completion.

## Vietnamese operator/trainer steps

Trong đơn đang mở, chọn **Chuyển bàn** → tìm **Bàn đích** trống → **Xác nhận chuyển bàn**. Món và tổng đơn giữ nguyên. Máy chủ đổi bàn nguồn/đích cùng lúc; món đã gửi bếp chỉ có thông báo điều phối, không gửi chế biến lại.

Mất phản hồi: chưa xác nhận. Chọn **Kiểm tra và thử lại chuyển bàn** trong hộp thoại, hoặc **Kiểm tra và thử lại sửa đơn** sau khi đóng/khởi động lại. Không chuyển lại bằng yêu cầu mới, xóa dữ liệu hoặc đổi máy chủ/pin. **Đóng** chỉ đóng hộp thoại, không hủy yêu cầu đang đối soát. Xung đột: đóng, kiểm trạng thái đã tải lại, chọn lại đơn/bàn và xác nhận quyết định mới. Bàn đang phục vụ cần gộp đơn; đơn có giao dịch/đặt bàn/tiền cọc phải dùng quy trình máy chủ phù hợp.

## Manual retest

Use matching roles, synthetic profiles; record app/schema/roles, independent tester/date and redacted evidence.

1. Transfer note/options/multi-line/priced/adjusted bill. Cancel before confirm: no mutation. Confirm: original source Available/no code, target Occupied/same code, same monetary snapshot, one revision increment per entity and bill/table audit; second client refreshes both tables and bill.
2. Prepared order: original ticket/progress/print counts unchanged, one routing notice at new table; no New preparation ticket or duplicate on replay. Verify real routing printer separately.
3. Target becomes occupied/reserved/archived or either revision changes after selection. No partial release; 409 safe summaries and fresh explicit selection required. Wrong source order, source archive, payment lock/session/order, reservation/deposit and same source/target denied.
4. Missing SalesAccess, closed shift, licence expired/missing Sales or Tables deny command and receipt. Network/timeout does not locally confirm or log staff out as success.
5. Two bills race target: one winner, loser source/bill untouched. Drop reply after commit, reuse original source for another order, restart client: exact receipt clears pending without moving either table again.
6. Invalid/mixed/wrong-server intent or failed storage blocks POST/new sales. Test modal keyboard, desktop/narrow, no available targets, disabled actions and receipt recovery from modal/absent bill.
7. Compare baseline cash/order/stock/loyalty/invoice/report totals, audit and workspace; only table/routing/bill audit changes. Reconcile pending state before supported cleanup. Never edit SQLite/SecureStorage to force PASS.

## Deployment, backup, rollback and support

No new env/config/provider/secret/installer setting, port or default. Update matching Server/Client and restart; old server may not support new endpoint, so do not mix versions. Existing client key appends Transfer kind 6; mixed payload rejection remains exclusive. Before role/profile/endpoint/pin changes or downgrade, reconcile every pending command.

Lazy server ledger `lan_bill_transfer_commands` belongs to normal SQLite backup; do not prune. Client intent remains device-bound SecureStorage, not server backup. Old client fails closed on unknown kind; never erase or downgrade unresolved intent. Support checks original actor/shift/command/payload/server/pin and exact receipt, not free-table/current-location inference; preserve reassigned tables. Restore matching session/profile under supervision or escalate.

Installation prerequisites, immutable role identity, data paths/permissions, unattended and uninstall retention: No impact reviewed. Payment-provider credentials/routing and backup format: No impact reviewed. Kitchen routing uses existing mechanism, but actual printer behavior requires hardware UAT. Signed update/rollback and clean-machine independent deployment/customer-instruction rehearsal remain NOT RUN.

Next fixed order: merge, split, other LAN workflows and acceptance gates. Transfer remains restricted, not full bill parity.
