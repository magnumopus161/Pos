# LAN — đã làm và việc tiếp theo

Owner: Development / Product QA. Cập nhật: 2026-10-03.
Phạm vi: Development, schema 1, LAN protocol 2. **Spec chưa hoàn tất; chưa đủ điều kiện triển khai khách hàng.**
Nguồn chi tiết/lịch sử: [WORK-TRACKER.md](WORK-TRACKER.md). Các checkpoint cũ ghi “chưa có” có thể đã được thay thế; dùng trạng thái tổng hợp dưới đây, không cộng số test giữa các lần chạy.

## P0 — Direct user correction: shared UI/workflow, remote adapters only

Client phải **y hệt Server về trang/components, thao tác và luồng Order/cart/checkout**; khác duy nhất tầng query/write qua pinned remoteAPI thay vì SQLitelocal. Current riêngLanClientSales + client-onlyGửiđơn là prototype không đúng ý; không sửa bằng renamebutton, không thêm bước lưu/gửi/khóa thủ công nếu Server không có bước tương ứng. Ưu tiên commonOrderScreen/Checkout + role-specific services; Server luôn authority cho giá/tổng/quyền/CAS/receipt, Client không có SQLite nghiệp vụ. Không mở lại localroutes bằng đăng ký SQLite để giảparity. Thiếu remotecontract thì implement/refactor boundary cùngE2E, không âm thầm bỏtínhnăng hoặc dùng giáClient làm proof.

- [x] Audit allsharedOrder/Checkout dependencies: session, catalog/options/combo/settings, cart/reservations/bills, pricing/customer/promotion, payment/hardware service boundary. Documentation evidence: `artifacts/documentation-review/lan-shared-source-audit.md`; concrete AuthSession coupling in Order/Checkout is removed, while role-specific data/workflow adapters remain open.
- [ ] Migrate sharedpages/components and role-specific authoritative adapters, removeClient-onlyworkflow/substitution afterparityverified. **Progress 2026-10-03:** (1) every `Pages/*.razor` now injects role-neutral `IPosSession` (no concrete `AuthSession`); App suite 336/340, 4 unresolved failures (MenuManagement validation plus 3 `LanApiTransportProbeTests`, including a private-note disclosure assertion); no same-source baseline proves these pre-existing or harmless; (2) `OrderScreen` reads licence through `ILicenseStatusSource`; (3) new authenticated `GET /api/v1/catalog` (`LanSalesCatalogSnapshot`: products, categories, option groups/assignments, combos, VAT, feature toggles, loyalty policy; SalesAccess + live shift/licence per request, redacted, route inventory updated) with Client read adapters (`IProductStore`, `ICategoryStore`, `IOptionGroupStore`, `IProductOptionAssignmentStore`, `IComboStore`, operational `ISettingsStore`) that reject every mutation and fail closed on transport errors; real pinned-HTTPS + adapter tests 2/2. **Still blocking the route switch:** OrderScreen/Checkout need server-authoritative `NextCodeAsync`/prepare/quote/lock/payment completion, draft-cart + takeaway bill create, customer/promotion/loyalty/kitchen/cup-label contracts and a remote `OpenBillWorkspace`; `LanClientSales` is still substituted for `/` until then. Real-app Server+Client parity E2E is NOT RUN for this increment.
- [ ] **2026-10-03 draft tranche done, shared UI NOT:** authoritative new-bill draft command/receipt + secure intent store + native Server/Client boundary scenarios (18/18, see [LAN-DRAFT-BILL.md](../../../docs/testing/LAN-DRAFT-BILL.md)); full App 389/389. Next: wire shared OrderScreen/`OpenBills` to role-neutral draft/hydrate workflow, checkout prepare/pay, customers/promotions/pricing/inventory policy, remaining pages.
- [ ] CompleteServer/ClientparityE2E: sameactions/visiblebusinessstates, noextraGửiđơnstep, samehappy/invalid/disabled/permission/shift/licence/persist/restart/unknown/retry/concurrency/downstream.
- [ ] Update spec/manual/operator/support/deploy acceptance; manualUS01/25/33 remainRETESTREQUIRED.

**Currenttransportboundaryevidence:** [same-artifact31/31PASS0failed0skipped](../../../tests/Pos.E2E.Tests/TestResults/lan-qr-25-current-artifacts-and-downstream.trx#L204) =25QR+cash2+EDC3+Clientcontrol1; HTTPS67/67, fastClient/asset104/104 separately. Currentprototypebehaviorproof ONLY, not userUIparity/fullLANDone. ProductionmerchantQRnextslice design deferred whilethisP0isaddressed; remainsfailclosed.

## Current authorized continuation — 2026-10-03

User yêu cầu hoàn tất và trực tiếp cho phép sửa riêng4EXEtest Low->Medium + ngoại lệ chạy script trong1process; lưu nhãn gốc/hash/restore, không đổi DACL/owner/group/folder/machinepolicy/TLS/pin. Chứng chỉ/HTTPS đã chạy thật: **67/67passed**, gồm QR contracts/restart/capability/diagnostic/titlebar sourceguard. Nativepublish tiếp tục lộ lỗi path titlebarJS; đã sửa import theo RCLassetnamespace, publish/restart matchingroles; actualServer+Client QRnofalsecommit smoke **1/1passed**. SourceE2E nay **25cases** compile0warnings/errors (6boundary/recoverycases thêm), full25 + affectedcash/auth/restart đang chạy, chưa đủ featureacceptance. FullproductionQRprovider/create/operatorUI/SecureStorage vẫn OPEN; US01/25/33 RETEST REQUIRED. [Evidence đang cập nhật](../../../docs/testing/LAN-QR-SETTLEMENT-E2E.md); [scope environment/rollback](../../../docs/testing/LAN-QR-CERTIFICATE-ENVIRONMENT.md).

## Mandatory E2E acceptance — direct user requirement (2026-10-03)

Mỗi tính năng mới phải có đầy đủ scenario E2E trong `tests/Pos.E2E.Tests`, chạy opt-in trên app thật và lưu evidence. Unit/component/API integration không đủ để hoàn tất. QR settlement/receipt đang bổ sung E2E; bootstrap DEBUG-only, không bật production/operator QR. [Scenario matrix và evidence](../../../docs/testing/LAN-QR-SETTLEMENT-E2E.md). Skipped/startup-blocked là chưa xác minh, không PASS/Done.

## 1. Đã triển khai ở mức development

| Phần | Đã làm | Giới hạn / bằng chứng |
|---|---|---|
| Server/Client | Vai trò bất biến lúc build; SQLite chỉ trên Server; Client không khởi tạo local authority | Windows role builds và focused pinned-HTTPS WebView đã chạy; không chứng minh Android/physical LAN/signed deployment |
| Bảo mật/session | HTTPS certificate pinning, staff login, actor theo request, permission/shift/licence guards, fail-closed route admission | Client không được mở các local workflow routes chưa có adapter; session không phải device pairing |
| Đồng bộ workspace | Atomic full snapshot, epoch/cursor, catch-up events dạng refetch hint; same-transaction writer journal và inventory guard | Push/multi-client visibility acceptance còn thiếu; không bật pruning |
| Bàn/đơn | Reservation ownership, plain create, payment lock/release, cleanup API; exact-intent receipts | Cleanup API không đồng nghĩa đã có Client operator action; không full policy parity |
| Sửa bill | Quantity, note, options, thêm/xóa line, final-line void; typed durable recovery, revision/fingerprint CAS | Restricted unsafe-line/pricing/payment guards; không full local cart parity |
| Transfer/merge/split | Restricted server transaction + receipts + Client recovery/editor | Split lifecycle Core 59/59; focused Windows split safe/lost-response restart 2/2 (`lan-split-lost-response5.trx`); độc lập/manual chưa nghiệm thu |
| Cash | Atomic order/session/bill/table/ledger/receipt; durable Client intent/recovery | Có historical Windows cash/restart evidence; tender pipeline đổi sau đó nên cash/restart cần rerun trên build hiện tại, không coi PASS cũ là hiện hành |
| Independent EDC/chia tiền | Server allocation, staff-confirmed Card, cash/change chỉ cho cash portion; durable checkout intent, editor, receipt-only recovery | Windows checkout safe/lost-response restart 3/3 (`lan-checkout-webview-final2.trx`); reference giả, **không xác minh terminal/provider thực tế** |
| QR server nền tảng | Transactional preparation/receipt, stable query reference; verified observation, session-version CAS; query-only recovery; atomic verified settlement; creation chỉ cho newly Prepared | Helpers/store đã test, **chưa đăng ký production QR lifecycle/API/UI**; Funded session không tự là paid order |
| QR Client nền tảng | Bounded endpoint/pin-bound codec, SecureStorage adapter; không overwrite pending/corrupt/wrong-server; clear đúng CommandId | In-memory storage tests không chứng minh device encryption; chưa có QR creation/recovery operator UI |
| QR startup safety | Đăng ký intent store chỉ để kiểm tra recovery; surviving/invalid/wrong-server/read-fault state khóa giao dịch cạnh tranh, giữ storage | App regression 110/110 (`lan-qr-startup-guard.trx`); dedicated interaction 3/3 (`lan-qr-startup-interaction.trx`) |
| QR settlement/receipt prototype | Optional `POST /api/v1/payments/qr/settle` + `/receipt`, exact actor/shift/command, committed-order-only DTO; pinned/configured adapters; provider signature/config faults giữ Unknown | Core QR/cash/tender/workspace/PayOS 132/132; non-HTTPS App 124/124. HTTPS QR recovery/settlement/host+guards67/67 currentPASS; nativeQR25case source compiled, fullrun22/25PASS then3failedQRfollowup3/3PASS, finalfull25confirmationrunning. No production DI/UI/clear/capability |
| QR recovery wire prototype | Optional `POST /api/v1/payments/qr/recover`, SalesCheckout/live shift/Sales+Tables guard; response chỉ outcome/order code/total/session status; pinned/configured recovery transport + inventory | Không production DI/UI/clear; Core 36/36, non-HTTPS App 116/116. dedicated29recoveryHTTPS +12settlementHTTPScases nằm trong currentgroup67/67PASS sau authorizedtestEXErepair; không live provider acceptance |

Chi tiết QR: [LAN-QR-PAYMENT.md](../../../docs/testing/LAN-QR-PAYMENT.md), [LAN-QR-INTENT-CODEC.md](../../../docs/testing/LAN-QR-INTENT-CODEC.md).
Commits checkpoint QR: `8458796` preparation; `ebca3fd` codec; `663789a` redacted response contract. Nhiều runtime changes/dependencies còn working tree; commit không chứng minh acceptance hay toàn bộ LAN đã commit.

## 2. Việc tiếp theo — thứ tự cố định

### P1 — hoàn tất QR/payment lifecycle trước

- [x] Test riêng recovery route qua pinned HTTPS (current67/67group, không suy ra fullQRDone): anonymous/revoked/missing permission, closed shift, licence/module denial, malformed/bounded body, actor/shift/exact-intent isolation.
- [x] Test mapping 404/409/503 (HTTPScurrent67/67, unknown/conflict assertions native; full25confirmationrunning): missing/unknown không cho xóa intent hoặc tạo QR mới; conflict yêu cầu đối soát rõ ràng.
- [x] Cập nhật executable API inventory cho optional QR route, phân loại recovery riêng (không create/settle, không phantom /receipt). Included in App 116/116 (`lan-qr-recovery-nonhttps-app.trx`); không chứng minh HTTPS route đã đạt.
- [x] Nối ILanBusinessClient/LanPinnedClient/ConfiguredLanClient QR recovery transport; normalize network/timeout/JSON faults và giữ original CommandId. 2026-10-03: Core 36/36, non-HTTPS App 116/116; không clear intent hoặc activate QR. HTTPS acceptance vẫn mở.
- [ ] Nối production Server QR dependencies/create/recover/verified settlement contracts; authorization mỗi request; không expose provider credentials/metadata. 2026-10-03: explicit optional settle/receipt contract + transport implemented; production wiring vẫn mở. Phải resolve provider theo fresh Server settings, tách disabled-new-create khỏi existing recovery, và bind merchant/config identity trước activation.
- [ ] QR editor + restart recovery UI: save trước POST, không cạnh tranh cash/EDC/release/edit, support-block corrupt/mismatch, chỉ clear khi authoritative outcome đủ mạnh.
- [ ] QR không confirm bằng staff attestation; không lấy notification làm settlement proof. Đối soát cancellation racing verified payment, provider unavailable, disabled/unconfigured settings.
- [ ] Focused Server+Client QR WebView: lost provider reply, lost server reply, restart hai phía, same-reference query, đúng một paid order/session/receipt/ledger/audit/table effect.
- [x] Rebuild/rerun cash + cash lost-response restart trên tender pipeline hiện tại:2/2PASS, EDC/chia3/3PASS + currentClientcontrol1/1PASS qua followup; broaden auth/shell/payment regressions khi tích hợp productionruntime sau này. [Run22QR+cash24/28](../../../tests/Pos.E2E.Tests/TestResults/lan-qr-25-and-payment-downstream.trx), [followup7/7](../../../tests/Pos.E2E.Tests/TestResults/lan-qr-report-recovery-and-edc-followup.trx), không cộng countersđể gọi fullrunPASS.
- [ ] Bổ sung deposits/refunds/cancellation/receipt/peripheral routing hoặc ghi rõ unsupported; không gọi toàn bộ payment parity Done khi các flow này chưa có.

### P2 — sales policy parity

- [ ] Pricing/discount/promotion/loyalty/customer context, prepared-line policies và các trường hợp transfer/merge/split đang bị restricted.
- [ ] Server tính giá/total, CAS, actor/shift receipts, event/audit atomic; UI không dùng local defaults làm authority.

### P3 — remote operational workflows

- [ ] Tables/cleanup UI, kitchen, orders/history/reports.
- [ ] Catalogue/customer/inventory, reservations/online/self-order.
- [ ] Workforce/open-close shift/admin/settings; tách server configuration khỏi client preferences.
- [ ] Mỗi route: server adapter + permission/module checks + durable command recovery khi cần + focused interaction evidence rồi mới admission. Không mở local routes để lách missing adapters.

### P4 — synchronization acceptance

- [ ] Multi-client visibility, concurrent writers, disconnect/reconnect, atomic snapshot/catch-up, push requirement.
- [ ] Mọi writer mới journal cùng transaction; mở rộng inventory guard; no pruning trước accepted resync.

### P5 — Android và physical LAN

- [ ] Android Server feasibility: HTTPS host, background/suspension, battery/lifetime, private-network binding.
- [ ] Android Client recovery/device SecureStorage; Windows + Android physical LAN, network loss và restart.

### P6 — deployment/support

- [ ] Signed immutable-role installer/update/rollback; clean-profile rehearsal, permissions/data paths/firewall scope.
- [ ] Certificate provisioning/pin ceremony/rotation/recovery; backup/restore/handover compatibility.
- [ ] Giữ pending intents khi update/rollback; tuyệt đối không dùng xóa profile làm cách xử lý unknown payment.
- [ ] Exactly-one-server là supervised operational policy, không distributed split-brain guarantee/automatic failover.

### P7 — nghiệm thu độc lập

- [ ] Independent code/security review; author self-review không thay thế.
- [ ] Người khác dry-run deployment/training/customer instructions trên clean machine/profile/database.
- [ ] Manual UAT, terminal/printer/drawer/hardware, report/audit reconciliation.
- [ ] Chỉ retire US-28 khi tương đương chức năng và có quyết định migration/retirement rõ ràng; US-13 là flow riêng.

## 3. Evidence và handoff rules

- Automated PASS chỉ áp dụng selection/build đã ghi; timeout, skipped E2E, no-matching-tests không là PASS.
- QR dedicated route, live provider, Android/physical LAN, signed/hardware/manual và independent review: **NOT RUN / OPEN**.
- US-01/02/25/33 và các case impacted khác giữ **RETEST REQUIRED** theo từng guide; không khôi phục manual PASS từ automated tests.
- Mỗi slice: code → targeted tests → review → docs/tracker → commit nếu dependency đủ → task tiếp. Không đánh dấu Done ở mức spec bằng prototype.
- Config/secret/installer mới phải ghi CONFIGURATION.md; QR hiện giữ credentials trên Server, không thêm customer env/secret input từ các increment gần nhất.
- QR SQLite preparation/settlement tables additive, thuộc server backup; Client SecureStorage không nằm trong server backup. Không downgrade/erase khi payment chưa đối soát.

**Task ngay tiếp theo (2026-10-03, settlement follow-up):** sửa/đối chiếu môi trường testhost parent-monitor + PFX import rồi rerun toàn bộ 41 recovery/settlement HTTPS cases và host/probe; latest attempted settlement case fail trước route (`lan-qr-settlement-https-attempt.trx`, 0/1). Synthetic import trực tiếp trong PowerShell thành công nhưng .NET testhost vẫn Access denied; không sửa certificate policy/Windows permissions để mask. Safe optional settlement/receipt + transport và provider-fault normalization đã test Core 132/132, non-HTTPS App 124/124. Tiếp theo production per-operation provider/settings/merchant binding rồi QR create/display/recovery UI. Không bật QR operator capability trước hoàn tất recovery/settlement safety. Chi tiết evidence/manual checklist: [LAN-QR-PAYMENT.md](../../../docs/testing/LAN-QR-PAYMENT.md).
