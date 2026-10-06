# LAN — đã làm và việc tiếp theo

Owner: Development / Product QA. Cập nhật: 2026-10-03.
Phạm vi: Development, schema 1, LAN protocol 2. **Spec chưa hoàn tất; chưa đủ điều kiện triển khai khách hàng.**
Nguồn chi tiết/lịch sử: [WORK-TRACKER.md](WORK-TRACKER.md). Các checkpoint cũ ghi “chưa có” có thể đã được thay thế; dùng trạng thái tổng hợp dưới đây, không cộng số test giữa các lần chạy.

## P0 — Di trú E2E sang trang dùng chung (đang dở, 2026-10-06)

Trạng thái đo được (chạy thật, `POS_RUN_WEBVIEW_E2E=1`, binary LanServer/LanClient phát hành):

- `Category=LanSession` 12/12, `Category=LanMultiClient` 7/7, `Category=LanParity|LanRoleIsolation` 4/4 (đã xong trước đó).
- `Category=LanEnrollment` 6/6 (gồm 2 ca ghép 1 chạm mới).
- `Category=LanQrSettlement` **23/25**; `LanCheckoutPreparation|LanDraftBill|LanPendingSession|LanBillOps` **33/39** (cả hai nhóm trước di trú: 0). Fixture QR nay tạo bill qua trang bán hàng dùng chung rồi **khoá bill bằng lệnh LAN** (`LockBillAsync`) — không đi qua checkout session, vì `PrepareQrAsync` từ chối bill đã có `PaymentSession` (`SqliteOrderStore.LanQr` dòng 60-63).
- **Đã sửa nhóm “hạ tầng test”**: (a) fixture QR + fixture Draft seed có retry Busy/UNIQUE và bỏ qua hàng đã có (đúng mẫu `PairFixture.SeedWithFirstRunRetryAsync`); (b) `WebViewLanTwoDeviceTests` nay `[NonParallelizable]` như các fixture LAN khác (`WebViewLanClientRoleTests`) — trước đó chạy song song với fixture khác gây `SQLite database is locked`, `UNIQUE constraint failed: products.Id`, và cả triệu chứng “combobox `#sales-service-location` không click được” (đã chứng minh: khi chạy riêng, 2 ca lost-reply PASS ⇒ kỳ vọng test đúng, không phải lỗi sản phẩm). Helper `OpenSharedTableChoicesAsync` nay kèm chẩn đoán (rect/display/overlay/body) khi trigger không actionable.
- 6 ca từng lỗi nay đã xử lý hết, **cả 6 đều là kỳ vọng test cũ, không phải lỗi sản phẩm** — mỗi ca đều có bằng chứng:
  1. `unknown_cash_survives_logout...` (2 ca): đã di trú sang checkout dùng chung + bề mặt đối soát mới. `Category=LanPendingSession` **2/2 PASS**.
  2. `draft_and_receipt_recheck...("anonymous")`: tranh chấp seed (đã bổ sung retry).
  3. `..._require_fresh_authorization("permission")`: bút toán `cash_movements` thừa là **bút toán mở ca của nhân viên mới do chính test tạo** (`type=0 OpeningCash amount=0 actor=draft-denied shift=draft-denied-shift key=cash-opening:draft-denied-shift`), chụp `before` trước khi đổi actor. Đã sửa thứ tự chụp → **3/3 PASS** cả ba biến thể từ chối.
  4. `safe_capabilities_no_secrets_and_old_tender_cannot_settle`: đường `/api/v1/payments/checkout` cũ là đường **EDC độc lập**, hợp đồng yêu cầu `CardAmount > 0` **và** `ConfirmedIndependentEdc = true` (`SqliteOrderStore.NormalizeCheckoutCommand`); test gửi tender tiền mặt thuần nên bị trả **400 Invalid** — đúng hợp đồng. Đã sửa test gửi tender EDC hợp lệ (được từ chối bằng **Conflict**) và thêm ca biên tender sai → 400.
  5. `concurrent_same_or_competing_commands_commit_once(True)`: test ghim "lệnh gọi đầu tiên thắng" trong cuộc đua; chỉ ràng buộc ngữ nghĩa (đúng một `Applied`, còn lại `Conflict`/`Replayed`). **2/2 PASS**.
- Kết quả hiện tại: `Category=LanCheckoutPreparation` **12/12**, `Category=LanPendingSession` **2/2**. Việc còn lại để xoá `LanClientSales`: chạy trọn bộ LAN (Draft/Session/MultiClient/TwoDevice/QR/Enrollment/BillOps) và xử lý các ca còn lại nếu có.
- **Bắt buộc khi chạy bộ LAN**: phải đặt **đủ ba** biến `POS_E2E_APP_PATH` (binary **Local**), `POS_E2E_LAN_SERVER_APP_PATH`, `POS_E2E_LAN_CLIENT_APP_PATH`. Thiếu `POS_E2E_APP_PATH` làm `Local_build_ignores_lan_server_and_client_arguments_and_keeps_its_own_database` fail tức thì (23 ms); đã xác minh ngược lại: publish Local rồi đặt biến ⇒ ca này **PASS** (17 s).
- **Điểm chặn còn lại — `Windows_checkout_edc_and_split_commit_once_and_restart_recovers` (3 biến thể)**: test lái toàn bộ UI prototype (`#lan-client-table`, "Gửi đơn", "Khóa", `#lan-checkout-cash`/`-tendered`/`-reference`/`-confirmed`, "Ghi nhận thanh toán EDC/chia tiền", "Kiểm tra thanh toán EDC/chia tiền"). Trang dùng chung có tương đương cho nhánh **Thẻ (EDC độc lập)**: nút "Thẻ" → `#payment-reference` + `#payment-reference-confirmed` → "Xác nhận thanh toán". Nhưng nhánh **chia tiền** của trang dùng chung là **tiền mặt + QR PayOS** (`Checkout.razor`: "Nhập phần tiền mặt, tạo QR cho phần còn lại và chờ PayOS xác minh"), cần provider PayOS thật/synthetic mà harness E2E chưa có. Cần quyết định: (a) chỉ di trú 2 biến thể Thẻ và phủ nhánh chia tiền ở mức API, hay (b) bổ sung provider QR synthetic cho harness để lái được luồng chia tiền trên trang dùng chung.
- Còn phải triage (quan sát từ lần chạy trọn bộ; lần đó chưa ghi được TRX vì một `testhost` cũ giữ file, đã dọn sạch): `Windows_client_splits_bill_through_the_shared_bills_page_and_both_bills_commit_once`, `Windows_second_client_and_server_ui_see_create_lock_and_payment_from_first_client`, `Windows_server_local_sale_while_clients_are_connected_does_not_disturb_clients_or_lose_client_bills`.
  - **Đã xử lý 2/3**: hai ca sau **PASS** khi chạy có đủ ba biến (trước đó fail vì thiếu `POS_E2E_APP_PATH`).
  - `Windows_client_splits_bill_through_the_shared_bills_page_and_both_bills_commit_once`: cart seed gắn bàn id `"split-source"` không tồn tại ⇒ `SqliteOpenBillStore.SyncTable` ném "Không tìm thấy bàn." khi lưu bill. Đã dùng `TableId(1)` của fixture → **PASS** (commit `8aa08ad`).
- Lần chạy trọn bộ chính thức (`WebViewLanTwoDeviceTests` + `WebViewLanClientRoleTests`, đủ ba biến): **100 PASS / 4 FAIL / 104** (52 phút 35 giây). Bốn ca lỗi: `Windows_checkout_edc_and_split_commit_once_and_restart_recovers` ×3 và `Unenrolled_client_starts_at_login_and_creates_no_local_pos_database`.
  - `Unenrolled_client_...` **đã sửa**: fixture này là `Category("LanClient")` nhưng `WebViewApp.StartAsync()` không truyền binary nên chạy nhầm theo `POS_E2E_APP_PATH` (binary **Local** → trang setup), vì vậy không bao giờ thấy marker `[data-login-input='start']`. Nay truyền rõ `POS_E2E_LAN_CLIENT_APP_PATH` + reset enrolment, và khẳng định đúng hành vi hiện tại: client chưa ghép vào **màn ghép máy** (`#lan-pairing-code`), không có marker login, không tạo DB cục bộ → **PASS** (13 s). Tên ca đổi thành `..._starts_at_the_pairing_screen_...` cho khỏi sai nghĩa.
  - Ba ca EDC/chia tiền vẫn chờ quyết định (a)/(b) ở mục trên.
- Sau các sửa trong ngày, dự kiến **103/104** xanh; chỉ còn `Windows_checkout_edc_and_split_commit_once_and_restart_recovers` chờ quyết định.



## P0 — Ghép máy 1 chạm (đã triển khai và đo trên máy thật, 2026-10-06)

Chủ sản phẩm chốt: bỏ thao tác đọc–nhập mã 6 số. Giữ nguyên tính chất “máy chủ phải đồng ý” (không TOFU, theo [ADR-001](ADR-001-AUTHORITY-AND-CONTRACT.md)).

- Lý do kỹ thuật: mã 6 số hiện **là mật khẩu của SRP-6a** (`LanPairingServer.Issue` sinh OTP → verifier). Nếu truyền mật khẩu đó qua chính kênh đang thiết lập thì kẻ chèn giữa trong cùng Wi-Fi có thể ghim chính nó ⇒ tương đương TOFU (đúng thứ ADR-001 cấm). Vì vậy phần “con người xác nhận” phải giữ, chỉ đổi hình thức từ nhập mã sang 1 chạm.
- Thiết kế cuối (sau chỉnh trực tiếp của chủ sản phẩm: **không phải vào Cài đặt để mở gì cả**):
  1. Máy khách tìm máy chủ qua discovery (đã có) rồi `POST /api/v1/pairing/request` (chỉ tên thiết bị) → nhận `requestId` và chờ.
  2. Máy chủ **tự hiện hộp thoại** ở bất kỳ màn hình nào đang mở (đặt ở `Routes.razor`, không nằm trong layout): “Cho phép thiết bị kết nối? — Thiết bị <tên> xin kết nối” + **Cho phép** / **Từ chối**. Không cần mở cửa sổ, không cần vào Cài đặt.
  3. Máy khách hỏi lại `POST /api/v1/pairing/request/status`; khi được cho phép, máy chủ trả `hint` + secret dùng một lần (OTP sinh nội bộ, **không hiển thị, không nhập**).
  4. Máy khách hoàn tất chứng minh SRP như luồng hiện tại rồi lưu enrolment (endpoint + pin); lần mở app sau không ghép lại.
- Công tắc cấp quán (Cài đặt → Ghép máy Client → “Cho phép ghép thiết bị mới”, mặc định BẬT): tắt thì không nhận request và hộp thoại không hiện nữa.
- Chống lạm dụng: mỗi lúc chỉ một request sống (request mới thay request treo), giãn cách 3 giây, tối đa 6 request/phút, request hết hạn sau 2 phút, dùng một lần; phát mã 6 số sẽ xoá prompt đang chờ. Rủi ro còn lại (kẻ trong LAN đúng lúc được Cho phép) đã ghi ở ADR-001 kèm đề xuất SAS trước GA.
- Test bắt buộc: unit cho state machine (bật/tắt, hết hạn, từ chối, dùng lại, chống spam, tên thiết bị) + E2E native Server/Client (xin ghép → hộp thoại tự hiện → Cho phép → vào `/login`; công tắc TẮT → bị từ chối) + kiểm tra trên thiết bị Android thật.
- Trạng thái **2026-10-06: ĐÃ TRIỂN KHAI và đã đo trên máy thật** — `LanPairingTests` 41/41, `LanServerHostOneTapPairingTests` (host HTTPS ghim thật) 2/2, `Category=LanEnrollment` 6/6, và trên vivo V2134: bấm “Ghép máy 1 chạm” → máy chủ (đang ở `/open-shift`) tự hiện hộp thoại “Thiết bị V2134 xin kết nối” → Cho phép → điện thoại “Đã ghim máy chủ” và vào `/login`, **không nhập mã ở đâu**. Còn thiếu: audit ai cho phép thiết bị nào (hiện chỉ có tên thiết bị trên hộp thoại), và so sánh SAS.

## P0 — Direct user correction: shared UI/workflow, remote adapters only

Client phải **y hệt Server về trang/components, thao tác và luồng Order/cart/checkout**; khác duy nhất tầng query/write qua pinned remoteAPI thay vì SQLitelocal. Current riêngLanClientSales + client-onlyGửiđơn là prototype không đúng ý; không sửa bằng renamebutton, không thêm bước lưu/gửi/khóa thủ công nếu Server không có bước tương ứng. Ưu tiên commonOrderScreen/Checkout + role-specific services; Server luôn authority cho giá/tổng/quyền/CAS/receipt, Client không có SQLite nghiệp vụ. Không mở lại localroutes bằng đăng ký SQLite để giảparity. Thiếu remotecontract thì implement/refactor boundary cùngE2E, không âm thầm bỏtínhnăng hoặc dùng giáClient làm proof.

- [x] Audit allsharedOrder/Checkout dependencies: session, catalog/options/combo/settings, cart/reservations/bills, pricing/customer/promotion, payment/hardware service boundary. Documentation evidence: `artifacts/documentation-review/lan-shared-source-audit.md`; concrete AuthSession coupling in Order/Checkout is removed, while role-specific data/workflow adapters remain open.
- [x] **2026-10-06 shared remote service layer (user-chosen architecture):** every route/page/component is now the same on Server and Client; Client pages use pinned-HTTPS proxies of the same service contracts (`POST /api/v1/services`, `LanRemoteServiceCatalog`), the Server runs its own services for the bearer actor (`PosRequestActorScope`). `LanClientSales` substitution, Client route allowlist and Client navigation filter removed; Client opens its shift through the shared `/open-shift` page. Native `LanParity|LanRoleIsolation` **7/7 PASS** (`lan-shared-ui-parity-final3.trx`). Open: checkout capability gaps of `LanCheckoutGateway` (deposit/QR/integrated EDC/split/print/adjusted carts), Client cart crash-recovery and live events, migration/deletion of the legacy `LanClientSales` E2E suites, Server re-pricing of Client-saved bills. See [LAN-SHARED-UI-PARITY.md](../../../docs/testing/LAN-SHARED-UI-PARITY.md).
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
